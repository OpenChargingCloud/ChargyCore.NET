using cloud.charging.open.chargy.Crypto;
using cloud.charging.open.chargy.EV;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using static cloud.charging.open.chargy.Audit.AuditEncoding;

namespace cloud.charging.open.chargy.Audit;

/// <summary>External public COSE keys and approved canonical policy digest.</summary>
public sealed record EvidenceTrust(Byte[] ManifestKey, Byte[] ReportKey, String ApprovedPolicySha256);

/// <summary>Accepted means reproducible, including when a meter signature was invalid.</summary>
public sealed record EvidenceReplay(Boolean Accepted, String? Failure, VerificationReport? Report, String? Detail = null);

/// <summary>Canonical STORE archives with two independent attached COSE signatures.</summary>
public static class VerificationEvidencePackage
{
    private const String Policy = "policies/verification.json";
    private const String Report = "reports/verification.json";
    private const String Payload = "reports/verification.mcbor";
    private const String Signature = "reports/verification.cose";
    private const String Log = "reports/decisions.json";

    private static String Role(String path) => path switch {
        Policy => "policy", Report => "reportJSON", Payload => "report", Signature => "reportSignature", Log => "decisionLog",
        "software/build.json" => "buildManifest", "software/sbom.cdx.json" => "cyclonedxSBOM", "software/sbom.spdx.json" => "spdxSBOM",
        _ when path.StartsWith("inputs/",StringComparison.Ordinal) => "input",
        _ => throw new InvalidDataException("Unknown artifact")
    };

    /// <summary>Run offline, sign the report and its inventory separately, and return a canonical archive.</summary>
    public static Task<Byte[]> Create(IEnumerable<FileInfo> inputs, ValidationRules rules, DateTimeOffset createdAt,
                                       ECDsa manifestKey, ECDsa reportKey, BalancePolicy? balance = null, MeterTrustPolicy? meterTrust = null)
        => CreateCore(inputs, rules, createdAt, manifestKey, reportKey ?? throw new ArgumentNullException(nameof(reportKey)), balance, meterTrust);

    /// <summary>Without a report key the package carries the manifest signature only, as ChargyCore.TS permits.</summary>
    internal static async Task<Byte[]> CreateCore(IEnumerable<FileInfo> inputs, ValidationRules rules, DateTimeOffset? createdAt,
                                                  ECDsa manifestKey, ECDsa? reportKey, BalancePolicy? balance = null, MeterTrustPolicy? meterTrust = null,
                                                  IReadOnlyList<DocumentPublicKey>? evPublicKeys = null)
    {
        meterTrust = meterTrust?.Snapshot();
        var files = inputs.Select(f => new FileInfo(f.Name,f.Data.ToArray(),f.Type)).ToArray();
        var report = await VerificationReport.CreateCore(files, rules, createdAt,balance,meterTrust,null,evPublicKeys).ConfigureAwait(false);
        var doc = report.ToJSON();
        var entries = new Dictionary<String,Byte[]>();
        for (var i = 0; i < files.Length; i++) entries.Add($"inputs/{i+1:D4}.bin", files[i].Data.ToArray());
        var validation = rules.ToJSON();
        if (balance is not null)
        {
            validation["chargingSession"] ??= new JObject();
            validation["chargingSession"]!["energyBalance"] = doc["policy"]!["energyBalance"];
        }
        entries.Add(Policy,Json(new JObject { ["validationRules"] = validation,
            ["evPublicKeys"] = evPublicKeys is null ? null : VerificationReport.EVPinsJSON(evPublicKeys), ["meterKeyTrust"] = meterTrust?.Policy() }));
        entries.Add(Payload,report.ToMcbor());
        entries.Add(Report,report.Serialize());
        entries.Add(Log,VerificationDecisionLog.Create(report));
        if (reportKey is not null) entries.Add(Signature,EvidenceCose.SignReport(report,reportKey));
        var manifest = new JObject {
            ["@context"] = "https://open.charging.cloud/contexts/evqi/verificationEvidencePackage/v1",
            ["profile"] = "evidence", ["createdAt"] = doc["createdAt"], ["software"] = doc["software"],
            ["policySha256"] = Digest(entries[Policy]),
            ["artifacts"] = new JArray(entries.Select(f => new JObject {
                ["path"] = f.Key, ["role"] = Role(f.Key), ["length"] = f.Value.Length,
                ["sha384"] = Convert.ToHexStringLower(SHA384.HashData(f.Value))
            }))
        };
        entries.Add("manifest.json",Json(manifest));
        entries.Add("manifest.mcbor",Mcbor(manifest));
        entries.Add("manifest.cose",EvidenceCose.Sign(entries["manifest.mcbor"],manifestKey,EvidenceCose.ManifestType));
        return EvidenceArchive.Write(entries);
    }

    /// <summary>Authenticate both signatures, enforce policy approval, reconstruct decisions and reverify the original bytes.</summary>
    public static async Task<EvidenceReplay> Replay(Byte[] archive, EvidenceTrust trust, MeterTrustPolicy? meterTrust = null)
    {
        var stage = "archive";
        try
        {
            meterTrust = meterTrust?.Snapshot();
            var entries = EvidenceArchive.Read(archive);
            stage = "manifest-signature";
            var manifest = Parse(entries["manifest.json"]);
            Validate("verification-evidence-package-v1",manifest);
            var payload = Mcbor(manifest);
            if (!entries["manifest.mcbor"].SequenceEqual(payload) ||
                !EvidenceCose.Verify(entries["manifest.cose"],payload,trust.ManifestKey,EvidenceCose.ManifestType))
                return new(false,stage,null);
            stage = "report-signature";
            var report = VerificationReport.Read(entries[Report]);
            if (!entries[Payload].SequenceEqual(report.ToMcbor()) || !EvidenceCose.VerifyReport(report,entries[Signature],trust.ReportKey))
                return new(false,stage,null);
            var doc = report.ToJSON();
            stage = "inventory";
            var expected = new HashSet<String> { "manifest.json", "manifest.mcbor", "manifest.cose" };
            foreach (var item in manifest["artifacts"]!)
            {
                var path = (String)item["path"]!;
                if (!expected.Add(path) || Role(path) != (String?)item["role"]) return new(false,stage,null);
                var bytes = entries[path];
                if (bytes.Length != (Int32)item["length"]! || Convert.ToHexStringLower(SHA384.HashData(bytes)) != (String?)item["sha384"])
                    return new(false,Role(path) == "input" ? "input-binding" : stage,null);
            }
            if (!expected.SetEquals(entries.Keys) || !JToken.DeepEquals(doc["software"],manifest["software"]) ||
                !JToken.DeepEquals(doc["createdAt"],manifest["createdAt"])) return new(false,stage,null);
            stage = "policy";
            if (Digest(entries[Policy]) != trust.ApprovedPolicySha256 || (String?)manifest["policySha256"] != trust.ApprovedPolicySha256)
                return new(false,stage,null);
            var policy = Parse(entries[Policy]);
            if (policy["evPublicKeys"]?.Type != JTokenType.Null || !JToken.DeepEquals(policy["meterKeyTrust"],(JToken?)meterTrust?.Policy() ?? JValue.CreateNull()) ||
                policy["validationRules"] is not JObject validation)
                return new(false,stage,null,"Unsupported policy");
            var balance = validation["chargingSession"]?["energyBalance"];
            if (!JToken.DeepEquals(balance,doc["policy"]!["energyBalance"])) return new(false,stage,null);
            var rules = ValidationRules.Parse(validation);
            stage = "input-binding";
            var inputs = new List<FileInfo>();
            foreach (var input in doc["inputs"]!)
            {
                var bytes = entries[$"inputs/{inputs.Count+1:D4}.bin"];
                if (Digest(bytes) != (String?)input["sha256"] || bytes.Length != (Int32)input["bytes"]!)
                    return new(false,stage,null);
                inputs.Add(new FileInfo((String)input["name"]!,bytes,(String?)input["mediaType"]));
            }
            if (entries.Keys.Count(k => k.StartsWith("inputs/",StringComparison.Ordinal)) != inputs.Count)
                return new(false,stage,null);
            stage = "decision-log";
            if (!VerificationDecisionLog.Verify(report,entries[Log])) return new(false,stage,null);
            stage = "reproduction";
            if (!await report.Reproduce(inputs,rules,balance?.ToObject<BalancePolicy>(),meterTrust).ConfigureAwait(false)) return new(false,stage,null);
            return new(true,null,report);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return new(false,stage,null,ex.Message);
        }
    }

    internal sealed record Reproduction(VerificationReport Original, VerificationReport Actual, Boolean PolicyMatches, Boolean ReportMatches);

    /// <summary>The archived policy entry the given local verification options would produce.</summary>
    internal static Byte[] PolicyBytes(ValidationRules rules, BalancePolicy? balance, MeterTrustPolicy? meterTrust,
                                       IReadOnlyList<DocumentPublicKey>? evPublicKeys)
    {
        var validation = rules.ToJSON();
        if (balance is not null)
        {
            validation["chargingSession"] ??= new JObject();
            validation["chargingSession"]!["energyBalance"] = balance.ToJSON().ToObject<BalancePolicy>()!.ToJSON();
        }
        return Json(new JObject { ["validationRules"] = validation,
            ["evPublicKeys"] = evPublicKeys is null ? null : VerificationReport.EVPinsJSON(evPublicKeys), ["meterKeyTrust"] = meterTrust?.Policy() });
    }

    /// <summary>
    /// Authenticate with externally selected keys and rerun with local verification options. A report signature
    /// must be present exactly when a report key is given. Authentication failures throw; a policy or report
    /// difference is reported, not thrown. The observer receives the live sessions of the fresh replay.
    /// </summary>
    internal static async Task<Reproduction> ReplayWithSessions(Byte[] archive, Byte[] manifestKey, Byte[]? reportKey, ValidationRules rules,
                                                                BalancePolicy? balance, MeterTrustPolicy? meterTrust,
                                                                Action<IReadOnlyList<SignatureHistory.Source>>? observe,
                                                                IReadOnlyList<DocumentPublicKey>? evPublicKeys)
    {
        meterTrust = meterTrust?.Snapshot();
        var entries = EvidenceArchive.Read(archive);
        Byte[] Required(String path) => entries.TryGetValue(path, out var bytes) ? bytes : throw new InvalidDataException("Missing VEP entry " + path);
        var manifest = Parse(Required("manifest.json"));
        Validate("verification-evidence-package-v1",manifest);
        var payload = Mcbor(manifest);
        if (!Required("manifest.mcbor").SequenceEqual(payload) ||
            !EvidenceCose.Verify(Required("manifest.cose"),payload,manifestKey,EvidenceCose.ManifestType))
            throw new InvalidDataException("Invalid VEP signature for " + EvidenceCose.ManifestType);
        var original = VerificationReport.Read(Required(Report));
        if (!Required(Payload).SequenceEqual(original.ToMcbor())) throw new InvalidDataException("Inconsistent report encodings");
        var signed = entries.TryGetValue(Signature, out var signature);
        if (signed != (reportKey is not null)) throw new InvalidDataException("Missing VEP signature or trusted signer for " + EvidenceCose.ReportType);
        if (signed && !EvidenceCose.VerifyReport(original,signature!,reportKey!))
            throw new InvalidDataException("Invalid VEP signature for " + EvidenceCose.ReportType);
        var doc = original.ToJSON();
        var expected = new HashSet<String> { "manifest.json", "manifest.mcbor", "manifest.cose" };
        foreach (var item in manifest["artifacts"]!)
        {
            var path = (String)item["path"]!;
            if (!expected.Add(path) || Role(path) != (String?)item["role"]) throw new InvalidDataException("Unexpected VEP artifacts");
            var bytes = Required(path);
            if (bytes.Length != (Int32)item["length"]! || Convert.ToHexStringLower(SHA384.HashData(bytes)) != (String?)item["sha384"])
                throw new InvalidDataException("Inconsistent manifest and artifact " + path);
        }
        if (!expected.SetEquals(entries.Keys) || !JToken.DeepEquals(doc["software"],manifest["software"]) ||
            !JToken.DeepEquals(doc["createdAt"],manifest["createdAt"]) || Digest(Required(Policy)) != (String?)manifest["policySha256"])
            throw new InvalidDataException("Unexpected VEP artifacts or inconsistent manifest and report");
        if (!VerificationDecisionLog.Verify(original,Required(Log))) throw new InvalidDataException("VEP decision log differs from report");
        Parse(Required(Policy));
        var inputs = new List<FileInfo>();
        foreach (var input in doc["inputs"]!)
        {
            var bytes = Required($"inputs/{inputs.Count+1:D4}.bin");
            if (Digest(bytes) != (String?)input["sha256"] || bytes.Length != (Int32)input["bytes"]!)
                throw new InvalidDataException("Input binding mismatch");
            inputs.Add(new FileInfo((String)input["name"]!,bytes,(String?)input["mediaType"]));
        }
        var policyMatches = Required(Policy).SequenceEqual(PolicyBytes(rules,balance,meterTrust,evPublicKeys));
        var createdAt = (String?)doc["createdAt"] is { } t ? DateTimeOffset.Parse(t, System.Globalization.CultureInfo.InvariantCulture) : (DateTimeOffset?)null;
        var actual = await VerificationReport.CreateCore(inputs,rules,createdAt,balance,meterTrust,observe,evPublicKeys).ConfigureAwait(false);
        return new(original,actual,policyMatches,original.EquivalentTo(actual));
    }
}
