using System.Text;
using cloud.charging.open.chargy.Crypto;
using cloud.charging.open.chargy.EV;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using static cloud.charging.open.chargy.Audit.AuditEncoding;

namespace cloud.charging.open.chargy.Audit;

/// <summary>External public COSE keys and approved canonical policy digest.</summary>
public sealed record EvidenceTrust(Byte[] ManifestKey, Byte[] ReportKey, String ApprovedPolicySha256);

/// <summary>
/// External trust for opening a package, as ChargyCore.TS <c>IEvidencePackageTrust</c>: the ES384 COSE keys of the
/// manifest and report signers, and whether an unsigned package, as a web application creates it, may open.
/// </summary>
public sealed record EvidencePackageTrust(Byte[]? ManifestKey = null, Byte[]? ReportKey = null, Boolean AllowUnsigned = false);

/// <summary>What to put into a new evidence package.</summary>
public sealed record EvidencePackageOptions
{
    /// <summary>Local validation rules, ValidationRules.Default when omitted.</summary>
    public ValidationRules? Rules { get; init; }
    /// <summary>The report creation time.</summary>
    public DateTimeOffset? CreatedAt { get; init; }
    /// <summary>Signs the manifest. Without it the package is unsigned.</summary>
    public ECDsa? ManifestKey { get; init; }
    /// <summary>Signs the report.</summary>
    public ECDsa? ReportKey { get; init; }
    /// <summary>Local energy balance policy.</summary>
    public BalancePolicy? Balance { get; init; }
    /// <summary>Local meter key trust.</summary>
    public MeterTrustPolicy? MeterTrust { get; init; }
    /// <summary>Caller-selected EV and station pins.</summary>
    public IReadOnlyList<DocumentPublicKey>? EVPublicKeys { get; init; }
    /// <summary>What to trust about Digital Calibration Certificates. Archived only when given.</summary>
    public DCCTrustPolicy? DCCTrust { get; init; }
    /// <summary>Self-description of the checking application (an identity input). Selects manifest v2.</summary>
    public JObject? Application { get; init; }
    /// <summary>7 for a report with the audit profile, see <see cref="VerificationReport.Create"/>. Otherwise selected automatically.</summary>
    public Int32? ReportVersion { get; init; }
}

/// <summary>An authenticated package. Producer claims for inspection, never passed to a verifier automatically.</summary>
public sealed record OpenedEvidencePackage(JObject Manifest, String ManifestSignature, String ReportSignature, VerificationReport Report,
                                           IReadOnlyList<FileInfo> Files, String PolicyJSON, IReadOnlyDictionary<String, Byte[]> SoftwareEvidence,
                                           JObject? Application);

/// <summary>Local verification options of a replay, or an independently approved digest of the archived policy.</summary>
public sealed record EvidenceReplayOptions
{
    /// <summary>Local validation rules, ValidationRules.Default when omitted.</summary>
    public ValidationRules? Rules { get; init; }
    /// <summary>Local energy balance policy.</summary>
    public BalancePolicy? Balance { get; init; }
    /// <summary>Local meter key trust.</summary>
    public MeterTrustPolicy? MeterTrust { get; init; }
    /// <summary>Caller-selected EV and station pins.</summary>
    public IReadOnlyList<DocumentPublicKey>? EVPublicKeys { get; init; }
    /// <summary>What to trust about Digital Calibration Certificates.</summary>
    public DCCTrustPolicy? DCCTrust { get; init; }
    /// <summary>Restore the options from the archived policy whose SHA-256 this is. Excludes every other option.</summary>
    public String? ApprovedPolicySha256 { get; init; }
}

/// <summary>The outcome of a local replay. A reference type: only the object a replay returned can be endorsed.</summary>
public sealed class EvidenceReproduction(Boolean Reproduced, Boolean ReportMatches, Boolean PolicyMatches, Boolean FindingsMatch,
                                         VerificationReport OriginalReport, VerificationReport ActualReport,
                                         IReadOnlyList<String> Differences, Boolean Truncated)
{
    /// <summary>Both the report, byte for byte, and the archived policy match.</summary>
    public Boolean Reproduced { get; } = Reproduced;
    /// <summary>The replayed report equals the packaged one byte for byte.</summary>
    public Boolean ReportMatches { get; } = ReportMatches;
    /// <summary>The local options archive to the packaged policy.</summary>
    public Boolean PolicyMatches { get; } = PolicyMatches;
    /// <summary>The reports are equal apart from software, so another implementation can match here only.</summary>
    public Boolean FindingsMatch { get; } = FindingsMatch;
    /// <summary>The packaged report.</summary>
    public VerificationReport OriginalReport { get; } = OriginalReport;
    /// <summary>The replayed report.</summary>
    public VerificationReport ActualReport { get; } = ActualReport;
    /// <summary>First 100 differing report paths in JSON Pointer notation.</summary>
    public IReadOnlyList<String> Differences { get; } = Differences;
    /// <summary>More than 100 paths differ.</summary>
    public Boolean Truncated { get; } = Truncated;
}

/// <summary>Facts of a replay captured when it ran.</summary>
internal sealed record ReplayRecord(String PackageSha512, Boolean Reproduced, Boolean ReportMatches, Boolean PolicyMatches, Boolean FindingsMatch,
                                    String OriginalReportSha256, String ActualReportSha256, String PolicySha256, String ManifestSignature);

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
    private const String Application = EvidenceEndorsementFormat.ApplicationIdentityPath;
    private static readonly String[] SoftwarePaths = ["software/build.json", "software/sbom.cdx.json", "software/sbom.spdx.json"];

    /// <summary>The manifest context of a package without an application identity.</summary>
    public const String Context = "https://open.charging.cloud/contexts/evqi/verificationEvidencePackage/v1";
    /// <summary>The manifest context of a package with an application identity. Earlier decoders reject it.</summary>
    public const String ContextV2 = "https://open.charging.cloud/contexts/evqi/verificationEvidencePackage/v2";

    private static String Role(String path) => path switch {
        Policy => "policy", Report => "reportJSON", Payload => "report", Signature => "reportSignature", Log => "decisionLog",
        "software/build.json" => "buildManifest", "software/sbom.cdx.json" => "cyclonedxSBOM", "software/sbom.spdx.json" => "spdxSBOM",
        Application => "applicationIdentity",
        _ when path.StartsWith("inputs/",StringComparison.Ordinal) => "input",
        _ => throw new InvalidDataException("Unknown artifact")
    };

    /// <summary>Run offline, sign the report and its inventory separately, and return a canonical archive.</summary>
    public static Task<Byte[]> Create(IEnumerable<FileInfo> inputs, ValidationRules rules, DateTimeOffset createdAt,
                                       ECDsa manifestKey, ECDsa reportKey, BalancePolicy? balance = null, MeterTrustPolicy? meterTrust = null)
        => CreateCore(inputs, rules, createdAt, manifestKey, reportKey ?? throw new ArgumentNullException(nameof(reportKey)), balance, meterTrust);

    /// <summary>
    /// Run offline and package the result. Without a manifest key the package is unsigned, as a web application
    /// creates it; without a report key it carries no report signature. An application identity selects manifest v2.
    /// </summary>
    public static Task<Byte[]> Create(IEnumerable<FileInfo> inputs, EvidencePackageOptions options)
        => CreateCore(inputs, options.Rules ?? ValidationRules.Default, options.CreatedAt, options.ManifestKey, options.ReportKey,
                      options.Balance, options.MeterTrust, options.EVPublicKeys, options.Application, options.DCCTrust, options.ReportVersion);

    /// <summary>Without a report key the package carries the manifest signature only, as ChargyCore.TS permits.</summary>
    internal static async Task<Byte[]> CreateCore(IEnumerable<FileInfo> inputs, ValidationRules rules, DateTimeOffset? createdAt,
                                                  ECDsa? manifestKey, ECDsa? reportKey, BalancePolicy? balance = null, MeterTrustPolicy? meterTrust = null,
                                                  IReadOnlyList<DocumentPublicKey>? evPublicKeys = null, JObject? application = null,
                                                  DCCTrustPolicy? dccTrust = null, Int32? reportVersion = null)
    {
        var identity = application is null ? null : ApplicationIdentity.Normalize(application, VerificationReport.SoftwareVersion);
        meterTrust = meterTrust?.Snapshot();
        var files = inputs.Select(f => new FileInfo(f.Name,f.Data.ToArray(),f.Type)).ToArray();
        var policy = PolicyBytes(rules,balance,meterTrust,evPublicKeys,dccTrust);
        var report = await VerificationReport.CreateCore(files, rules, createdAt,balance,meterTrust,null,evPublicKeys,dccTrust,
                                                         VerificationReport.AuditProfile(reportVersion),configuration: policy).ConfigureAwait(false);
        var doc = report.ToJSON();
        var entries = new Dictionary<String,Byte[]>();
        for (var i = 0; i < files.Length; i++) entries.Add($"inputs/{i+1:D4}.bin", files[i].Data.ToArray());
        entries.Add(Policy,policy);
        entries.Add(Payload,report.ToMcbor());
        entries.Add(Report,report.Serialize());
        entries.Add(Log,VerificationDecisionLog.Create(report));
        if (reportKey is not null) entries.Add(Signature,EvidenceCose.SignReport(report,reportKey));
        if (identity is not null) entries.Add(Application,ApplicationIdentity.Serialize(identity));
        var manifest = new JObject {
            ["@context"] = identity is null ? Context : ContextV2,
            ["profile"] = "evidence", ["createdAt"] = doc["createdAt"], ["software"] = Producer(doc),
            ["policySha256"] = Digest(entries[Policy]),
            ["artifacts"] = new JArray(entries.Select(f => new JObject {
                ["path"] = f.Key, ["role"] = Role(f.Key), ["length"] = f.Value.Length,
                ["sha384"] = Convert.ToHexStringLower(SHA384.HashData(f.Value))
            }))
        };
        entries.Add("manifest.json",Json(manifest));
        entries.Add("manifest.mcbor",Mcbor(manifest));
        if (manifestKey is not null) entries.Add("manifest.cose",EvidenceCose.Sign(entries["manifest.mcbor"],manifestKey,EvidenceCose.ManifestType));
        return EvidenceArchive.Write(entries);
    }

    // A manifest names the implementation only. The inventory of a v7 report stays in the report.
    private static JObject Producer(JObject report)
        => new() { ["name"] = report["software"]!["name"], ["version"] = report["software"]!["version"] };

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
            if (!expected.SetEquals(entries.Keys) || !JToken.DeepEquals(Producer(doc),manifest["software"]) ||
                !JToken.DeepEquals(doc["createdAt"],manifest["createdAt"])) return new(false,stage,null);
            stage = "policy";
            if (Digest(entries[Policy]) != trust.ApprovedPolicySha256 || (String?)manifest["policySha256"] != trust.ApprovedPolicySha256)
                return new(false,stage,null);
            var policy = Parse(entries[Policy]);
            if (policy["evPublicKeys"]?.Type != JTokenType.Null || !JToken.DeepEquals(policy["meterKeyTrust"],(JToken?)meterTrust?.ArchiveJSON() ?? JValue.CreateNull()) ||
                policy["validationRules"] is not JObject validation)
                return new(false,stage,null,"Unsupported policy");
            if (!StatesPolicy(doc,entries[Policy])) return new(false,stage,null);
            var balance = validation["chargingSession"]?["energyBalance"];
            if (!JToken.DeepEquals(balance?.ToObject<BalancePolicy>()?.ToJSON(),doc["policy"]!["energyBalance"])) return new(false,stage,null);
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
            // The caller approved the digest of this policy, so the laboratories it names are the caller's.
            var dccTrust = policy["dccTrust"] is JObject calibration ? DCCTrustPolicy.Parse(calibration) : null;
            if (!await report.Reproduce(inputs,rules,balance?.ToObject<BalancePolicy>(),meterTrust,dccTrust,null,entries[Policy]).ConfigureAwait(false)) return new(false,stage,null);
            return new(true,null,report);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return new(false,stage,null,ex.Message);
        }
    }

    /// <summary>The archived policy entry the given local verification options would produce.</summary>
    internal static Byte[] PolicyBytes(ValidationRules rules, BalancePolicy? balance, MeterTrustPolicy? meterTrust,
                                       IReadOnlyList<DocumentPublicKey>? evPublicKeys, DCCTrustPolicy? dccTrust = null)
    {
        balance ??= rules.EnergyBalance;
        var validation = rules.ToJSON();
        if (balance is not null)
        {
            validation["chargingSession"] ??= new JObject();
            validation["chargingSession"]!["energyBalance"] = balance.ToArchiveJSON();
        }
        var json = new JObject { ["validationRules"] = validation,
            ["evPublicKeys"] = evPublicKeys is null ? null : VerificationReport.EVPinsJSON(evPublicKeys), ["meterKeyTrust"] = meterTrust?.ArchiveJSON() };
        if (dccTrust is { IsDisabled: false }) json["dccTrust"] = dccTrust.ToJSON();
        return Json(json);
    }

    // The same options in one form: a stated default, such as an empty list of correlations, equals an omitted one.
    private static Boolean SamePolicy(JObject a, JObject b)
    {
        static Byte[] Normalized(JObject policy)
        {
            policy = (JObject) policy.DeepClone();
            if (policy["validationRules"]?["chargingSession"] is JObject limits)
            {
                if (limits["energyBalance"] is JObject balance)
                {
                    balance["correlations"] ??= new JArray();
                    balance["quantization"] ??= new JArray();
                    if (balance["alignmentUncertainty"]?.Type == JTokenType.Null) balance.Remove("alignmentUncertainty");
                }
                if (!limits.HasValues) limits.Parent!.Remove();
            }
            return Json(policy);
        }
        return Normalized(a).AsSpan().SequenceEqual(Normalized(b));
    }

    // A v7 report states the digest of the policy it was computed with.
    private static Boolean StatesPolicy(JObject report, Byte[] policy)
        => report["policy"]!["trust"] is not JObject trust || (String?)trust["configurationSha256"] == Digest(policy);

    private static Byte[] Required(IReadOnlyDictionary<String, Byte[]> entries, String path)
        => entries.TryGetValue(path, out var bytes) ? bytes : throw new InvalidDataException("Missing VEP artifact: " + path);

    private static String InputPath(Int32 index) => $"inputs/{index + 1:D4}.bin";

    // A single run and a closed role-to-path mapping. Reconstruct the manifest from
    // the report and the actual bytes instead of trusting paths from the archive.
    private static JObject ManifestFor(IReadOnlyDictionary<String, Byte[]> entries, JObject report)
    {
        var artifacts = new JArray();
        void Add(String role, String path)
        {
            var bytes = Required(entries, path);
            artifacts.Add(new JObject { ["path"] = path, ["role"] = role, ["length"] = bytes.Length,
                                        ["sha384"] = Convert.ToHexStringLower(SHA384.HashData(bytes)) });
        }
        var inputs = report["inputs"] as JArray ?? [];
        if (inputs.Count is 0 or > 1000) throw new InvalidDataException("Invalid VEP input count");
        for (var i = 0; i < inputs.Count; i++)
        {
            var path = InputPath(i);
            var bytes = Required(entries, path);
            var input = inputs[i];
            if (!JToken.DeepEquals(input["bytes"], new JValue((Int64)bytes.Length)) || (String?)input["sha256"] != Digest(bytes) ||
                ((String?)input["name"] ?? "").IndexOfAny(['\\', '/']) >= 0)
                throw new InvalidDataException("VEP input differs from report: " + path);
            Add("input", path);
        }
        Add("policy", Policy);
        Add("report", Payload);
        Add("reportJSON", Report);
        Add("decisionLog", Log);
        if (entries.ContainsKey(Signature)) Add("reportSignature", Signature);
        foreach (var path in SoftwarePaths) if (entries.ContainsKey(path)) Add(Role(path), path);
        var hasApplication = entries.ContainsKey(Application);
        if (hasApplication) Add("applicationIdentity", Application);
        return new JObject {
            ["@context"] = hasApplication ? ContextV2 : Context, ["profile"] = "evidence",
            ["createdAt"] = report["createdAt"], ["software"] = Producer(report),
            ["policySha256"] = Digest(Required(entries, Policy)), ["artifacts"] = artifacts
        };
    }

    private static String CheckEnvelope(Byte[]? signature, Func<Byte[], Boolean> verify, Boolean hasKey, String contentType, Boolean optional)
    {
        if (signature is null)
        {
            if (optional && !hasKey) return "unsigned";
            throw new InvalidDataException("Missing VEP signature for " + contentType);
        }
        if (!hasKey) throw new InvalidDataException("No trusted signer for " + contentType);
        if (!verify(signature)) throw new InvalidDataException("Invalid VEP signature for " + contentType);
        return "verified";
    }

    /// <summary>
    /// Authenticate with externally selected keys, as ChargyCore.TS <c>decodeVerificationEvidencePackage</c>. An unsigned
    /// package opens only with <see cref="EvidencePackageTrust.AllowUnsigned"/>. The manifest is reconstructed from the
    /// report and the actual bytes. No network access and no execution of archive contents.
    /// </summary>
    public static OpenedEvidencePackage Open(Byte[] bytes, EvidencePackageTrust? trust = null)
    {
        trust ??= new EvidencePackageTrust();
        var entries = EvidenceArchive.Read(bytes);
        var payload = Required(entries, "manifest.mcbor");
        var manifestSignature = CheckEnvelope(entries.GetValueOrDefault("manifest.cose"),
            signature => EvidenceCose.Verify(signature, payload, trust.ManifestKey!, EvidenceCose.ManifestType),
            trust.ManifestKey is not null, EvidenceCose.ManifestType, trust.AllowUnsigned);
        var raw = Required(entries, Payload);
        // Read the report from its canonical JSON once both encodings are known to agree (below), so that its keys come
        // in canonical order, as ChargyCore.TS decodes them, and differences are listed in the same order.
        var report = VerificationReport.FromMcbor(raw);
        var reportSignature = CheckEnvelope(entries.GetValueOrDefault(Signature),
            signature => EvidenceCose.VerifyReport(report, signature, trust.ReportKey!),
            trust.ReportKey is not null, EvidenceCose.ReportType, true);
        var doc = report.ToJSON();
        var manifest = ManifestFor(entries, doc);
        if (entries.Count != ((JArray)manifest["artifacts"]!).Count + (manifestSignature == "verified" ? 3 : 2) ||
            !payload.AsSpan().SequenceEqual(Mcbor(manifest)) ||
            !Required(entries, "manifest.json").AsSpan().SequenceEqual(Json(manifest)) ||
            !Required(entries, Report).AsSpan().SequenceEqual(report.Serialize()))
            throw new InvalidDataException("Unexpected VEP artifacts or inconsistent manifest and report");
        report = VerificationReport.Read(Required(entries, Report));
        if (!VerificationDecisionLog.Verify(report, Required(entries, Log))) throw new InvalidDataException("VEP decision log differs from report");
        var policy = Required(entries, Policy);
        try { Parse(policy); }
        catch (Exception e) when (e is not OutOfMemoryException) { throw new InvalidDataException("Non-canonical VEP policy"); }
        if (!StatesPolicy(doc, policy)) throw new InvalidDataException("VEP trust configuration differs from report");
        var application = entries.TryGetValue(Application, out var identity)
            ? ApplicationIdentity.Parse(identity, (String)doc["software"]!["name"]!, (String)doc["software"]!["version"]!) : null;
        var files = ((JArray)doc["inputs"]!).Select((input, i) =>
            new FileInfo((String)input["name"]!, Required(entries, InputPath(i)).ToArray(), (String?)input["mediaType"])).ToArray();
        var software = SoftwarePaths.Where(entries.ContainsKey).ToDictionary(p => Role(p), p => entries[p].ToArray(), StringComparer.Ordinal);
        return new(manifest, manifestSignature, reportSignature, report, files, new UTF8Encoding(false, true).GetString(policy),
                   software, application);
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<EvidenceReproduction, ReplayRecord> Replays = new();

    /// <summary>Only a result returned by a local replay in this process has a record.</summary>
    internal static ReplayRecord? ReplayRecordOf(EvidenceReproduction reproduction)
        => Replays.TryGetValue(reproduction, out var record) ? record : null;

    // An approved policy restores the verification options from the archived policy. What cannot be restored
    // exactly is refused: the options have to give the archived policy again.
    private static EvidenceReplayOptions RestoreApprovedPolicy(String json, String pin)
    {
        if (Digest(Encoding.UTF8.GetBytes(json)) != pin) throw new InvalidDataException("VEP policy does not match the independently approved SHA-256");
        var archived = ChargyLib.ParseJSONWithoutDuplicateKeys(json);
        if (archived["validationRules"] is not JObject validation) throw new InvalidDataException("Invalid archived VEP policy");
        if (archived["evPublicKeys"] is not { } pins) throw new InvalidDataException("Invalid archived VEP policy");
        var balance = validation["chargingSession"]?["energyBalance"]?.ToObject<BalancePolicy>();
        var options = new EvidenceReplayOptions {
            Rules = ValidationRules.Parse(validation), Balance = balance,
            MeterTrust = archived["meterKeyTrust"] is JObject trust ? MeterTrustPolicy.FromJSON(trust) : null,
            EVPublicKeys = pins.Type == JTokenType.Null ? null : VerificationReport.EVPinsFromJSON(pins),
            DCCTrust = archived["dccTrust"] is JObject calibration ? DCCTrustPolicy.Parse(calibration) : null
        };
        if (!SamePolicy(Parse(PolicyBytes(options.Rules, balance, options.MeterTrust, options.EVPublicKeys, options.DCCTrust)), archived))
            throw new InvalidDataException("Invalid archived VEP policy");
        return options;
    }

    /// <summary>
    /// Replay with local options, or with an independently approved digest of the archived policy. Never trusts a pin
    /// from the package itself. Authentication failures throw; policy and report differences are reported.
    /// </summary>
    public static Task<EvidenceReproduction> Reproduce(Byte[] bytes, EvidencePackageTrust trust, EvidenceReplayOptions? options = null)
        => ReplayWithSessions(bytes, trust, options ?? new EvidenceReplayOptions(), null);

    internal static async Task<EvidenceReproduction> ReplayWithSessions(Byte[] bytes, EvidencePackageTrust trust, EvidenceReplayOptions options,
                                                                        Action<IReadOnlyList<SignatureHistory.Source>>? observe)
    {
        // Hash before anything else, so the record names exactly the decoded bytes.
        var packageSha512 = Convert.ToHexStringLower(SHA512.HashData(bytes));
        bytes = bytes.ToArray();
        var opened = Open(bytes, trust);
        if (options.ApprovedPolicySha256 is not null &&
            (options.Rules is not null || options.Balance is not null || options.MeterTrust is not null || options.EVPublicKeys is not null ||
             options.DCCTrust is not null))
            throw new ArgumentException("Choose either local verification or an approved archived policy");
        var verification = options.ApprovedPolicySha256 is null ? options : RestoreApprovedPolicy(opened.PolicyJSON, options.ApprovedPolicySha256);
        var rules = verification.Rules ?? ValidationRules.Default;
        var meterTrust = verification.MeterTrust?.Snapshot();
        var replayPolicy = PolicyBytes(rules, verification.Balance, meterTrust, verification.EVPublicKeys, verification.DCCTrust);
        var policyMatches = SamePolicy(Parse(replayPolicy), ChargyLib.ParseJSONWithoutDuplicateKeys(opened.PolicyJSON));
        if (policyMatches) replayPolicy = Encoding.UTF8.GetBytes(opened.PolicyJSON);
        var original = opened.Report;
        var doc = original.ToJSON();
        var createdAt = (String?)doc["createdAt"] is { } t ? DateTimeOffset.Parse(t, System.Globalization.CultureInfo.InvariantCulture) : (DateTimeOffset?)null;
        var actual = await VerificationReport.CreateCore(opened.Files, rules, createdAt, verification.Balance, meterTrust, observe,
                                                         verification.EVPublicKeys, verification.DCCTrust, original.Version,
                                                         configuration: replayPolicy).ConfigureAwait(false);
        var originalBytes = original.Serialize();
        var actualBytes = actual.Serialize();
        var reportMatches = originalBytes.AsSpan().SequenceEqual(actualBytes);
        var findingsMatch = reportMatches || original.EquivalentTo(actual);
        var (differences, truncated) = reportMatches ? ([], false) : Differences(original, actual);
        var result = new EvidenceReproduction(policyMatches && reportMatches, reportMatches, policyMatches, findingsMatch,
                                              original, actual, differences, truncated);
        Replays.Add(result, new ReplayRecord(packageSha512, result.Reproduced, reportMatches, policyMatches, findingsMatch,
            Digest(originalBytes), Digest(actualBytes), Digest(replayPolicy), opened.ManifestSignature));
        return result;
    }

    private static void Compare(JToken? expected, JToken? actual, String path, List<String> result)
    {
        if (result.Count > 100) return;
        var expectedObject = expected is JObject or JArray;
        var actualObject = actual is JObject or JArray;
        if (!expectedObject && !actualObject && expected is not null && actual is not null && JToken.DeepEquals(expected, actual)) return;
        if (!expectedObject || !actualObject || (expected is JArray) != (actual is JArray))
        {
            result.Add(path);
            return;
        }
        static IEnumerable<String> Keys(JToken value) => value is JArray array
            ? Enumerable.Range(0, array.Count).Select(i => i.ToString(System.Globalization.CultureInfo.InvariantCulture))
            : ((JObject)value).Properties().Select(p => p.Name);
        static JToken? Child(JToken value, String key) => value is JArray array
            ? (Int32.Parse(key, System.Globalization.CultureInfo.InvariantCulture) is var i && i < array.Count ? array[i] : null)
            : ((JObject)value).TryGetValue(key, out var child) ? child : null;
        foreach (var key in Keys(expected!).Concat(Keys(actual!)).Distinct(StringComparer.Ordinal))
        {
            Compare(Child(expected!, key), Child(actual!, key), path + "/" + key.Replace("~", "~0").Replace("/", "~1"), result);
            if (result.Count > 100) return;
        }
    }

    /// <summary>
    /// Where two verification reports differ: the first 100 paths in JSON Pointer notation, in the key order of
    /// <paramref name="expected"/> and then of <paramref name="actual"/>, as ChargyCore.TS lists them.
    /// </summary>
    public static (IReadOnlyList<String> Differences, Boolean Truncated) Differences(VerificationReport expected, VerificationReport actual)
    {
        var differences = new List<String>();
        Compare(expected.ToJSON(), actual.ToJSON(), "", differences);
        return (differences.Take(100).ToArray(), differences.Count > 100);
    }
}
