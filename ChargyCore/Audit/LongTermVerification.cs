using cloud.charging.open.chargy.Crypto;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using org.GraphDefined.Vanaheimr.Illias;
using org.GraphDefined.Vanaheimr.COSE;
using cloud.charging.open.chargy.EV;
using static cloud.charging.open.chargy.Audit.AuditEncoding;

namespace cloud.charging.open.chargy.Audit;

/// <summary>Offline long-term verification of a (timestamped) verification evidence package.</summary>
/// <param name="ManifestKey">The trusted public COSE key of the manifest signer, as from <see cref="EvidenceCose.PublicKey"/>.
/// Null only for an unsigned package with <see cref="LongTermVerificationOptions.AllowUnsigned"/>.</param>
/// <param name="EvaluatedAt">UTC Unix milliseconds of the evaluation.</param>
/// <param name="Policy">The caller-selected historical algorithm and key policy.</param>
/// <param name="TimeAuthorities">Independently trusted public COSE keys of time authorities.</param>
public sealed record LongTermVerificationOptions(Byte[]? ManifestKey, Int64 EvaluatedAt, LongTermPolicy Policy, IReadOnlyList<COSEKey> TimeAuthorities)
{
    /// <summary>The trusted report signer. Without one the package must not carry a report signature.</summary>
    public Byte[]? ReportKey { get; init; }
    /// <summary>Local validation rules for the replay, ValidationRules.Default when omitted.</summary>
    public ValidationRules? Rules { get; init; }
    /// <summary>Local energy balance policy for the replay.</summary>
    public BalancePolicy? Balance { get; init; }
    /// <summary>Caller-selected EV and station pins for the replay, as ChargyCore.TS verification.evPublicKeys.</summary>
    public IReadOnlyList<DocumentPublicKey>? EVPublicKeys { get; init; }
    /// <summary>Local meter key trust for the replay.</summary>
    public MeterTrustPolicy? MeterTrust { get; init; }
    /// <summary>What to trust about Digital Calibration Certificates for the replay.</summary>
    public DCCTrustPolicy? DCCTrust { get; init; }
    /// <summary>Pin a previously recorded head to detect a rollback to a valid shorter chain.</summary>
    public String? ExpectedArchiveSha512 { get; init; }
    /// <summary>Historical signer roles. Selects a v2 report.</summary>
    public SignatureHistoryOptions? History { get; init; }
    /// <summary>Independent time quorum. Selects a v3 report and requires History.</summary>
    public TimeQuorumPolicy? TimeQuorum { get; init; }
    /// <summary>
    /// Assess an unsigned package, such as one a web application created. Requires History and TimeQuorum and selects
    /// a v4 report with <c>manifest: null</c>. Only a time quorum can give such a package time evidence.
    /// </summary>
    public Boolean AllowUnsigned { get; init; }
}

/// <summary>An immutable long-term report. Integrity continuity only, never a verdict on a measurement, issuer or billing.</summary>
public sealed class LongTermVerificationReport
{
    private readonly JObject value;

    internal LongTermVerificationReport(JObject json, Boolean fresh)
    {
        var context = (String?)json["@context"];
        Version = context == LongTermVerification.Context ? 1 : context == LongTermVerification.ContextV2 ? 2 :
                  context == LongTermVerification.ContextV3 ? 3 : context == LongTermVerification.ContextV4 ? 4 : throw new InvalidDataException("Unknown long-term report context");
        value = ChargyLib.ParseJSONWithoutDuplicateKeys(json.ToString(Newtonsoft.Json.Formatting.None));
        LongTermSchemas.Validate(Version, value);
        IsFresh = fresh;
    }

    /// <summary>Read an archived report. It can be compared, but never signed.</summary>
    public static LongTermVerificationReport FromJSON(JObject json) => new(json, false);

    /// <summary>1, 2, 3 or 4.</summary>
    public Int32 Version { get; }
    /// <summary>True only for a local assessment computed in this process.</summary>
    public Boolean IsFresh { get; }
    /// <summary>unproven, preserved, renewalRequired or broken.</summary>
    public String Preservation => (String)value["preservation"]!;
    /// <summary>The earliest instant independently proven, or null.</summary>
    public Int64? FirstProvenAt => (Int64?)value["firstProvenAt"];
    /// <summary>SHA-512 of the complete archive, for a later rollback pin.</summary>
    public String ArchiveSha512 => (String)value["archiveSha512"]!;
    /// <summary>Owned JSON copy.</summary>
    public JObject ToJSON() => (JObject)value.DeepClone();
    /// <summary>Canonical JSON.</summary>
    public String Serialize() => CanonicalJSON.Serialize(value);
    internal Byte[] ToMcbor() => Mcbor(value);
}

/// <summary>Verify and replay the original evidence package, then evaluate it under a caller-selected historical policy.</summary>
public static class LongTermVerification
{
    /// <summary>JSON-LD context of a v1 report.</summary>
    public const String Context = "https://open.charging.cloud/contexts/evqi/longTermVerification/v1";
    /// <summary>JSON-LD context of a v2 report with historical signer roles.</summary>
    public const String ContextV2 = "https://open.charging.cloud/contexts/evqi/longTermVerification/v2";
    /// <summary>JSON-LD context of a v3 report with independent time quorums.</summary>
    public const String ContextV3 = "https://open.charging.cloud/contexts/evqi/longTermVerification/v3";
    /// <summary>JSON-LD context of a v4 report of an unsigned package, assessed over a time quorum.</summary>
    public const String ContextV4 = "https://open.charging.cloud/contexts/evqi/longTermVerification/v4";
    /// <summary>Protected COSE content type of a signed long-term report.</summary>
    public const String ContentType = "application/vnd.openchargingcloud.evqi-long-term-verification+cbor";

    private const Int32 MaxArchive = 50 * 1024 * 1024;

    private sealed record Stamp(JObject JSON, CryptoAssessment Issued, String Status);

    private static String Sha256Json(JToken value) => Digest(Json(value));

    private static String AssessTimestamp(CryptoAssessment issued, CryptoAssessment end, String hashAtIssue, String hashAtEnd)
    {
        String[] algorithms = [issued.Algorithm, end.Algorithm, hashAtIssue, hashAtEnd];
        if (issued.Invalid || end.Invalid || algorithms.Contains("forbidden")) return "broken";
        if (issued.Key != "valid" || end.Key != "valid" || algorithms.Contains("unknown")) return "unproven";
        return algorithms.Contains("deprecated") ? "renewalRequired" : "preserved";
    }

    private static List<Stamp> CheckTimestamps(EvidenceTimestamps.Chain chain, PolicyTimeline timeline, LongTermVerificationOptions options,
                                               HashSet<String> producers, Int64? handover)
    {
        var authorities = new Dictionary<String, COSEKey>(StringComparer.Ordinal);
        foreach (var key in options.TimeAuthorities)
        {
            var id = EvidenceCose.KeyId(key);
            if (producers.Contains(id) || !authorities.TryAdd(id, key)) throw new ArgumentException("Ambiguous or non-independent time authority");
        }
        var result = new List<Stamp>();
        for (var i = 0; i < chain.Tokens.Count; i++)
        {
            var (bytes, stamp, keyId, _) = chain.Tokens[i];
            if (!authorities.TryGetValue(keyId, out var authority)) throw new InvalidDataException("Unknown time authority");
            var verified = EvidenceCose.VerifyPayload(bytes, authority, EvidenceTimestamps.ContentType);
            if (!verified.Verified) throw new InvalidDataException("Invalid timestamp signature");
            if (stamp.IssuedAt > options.EvaluatedAt) throw new InvalidDataException("Timestamp after evaluation time");
            var at = i + 1 < chain.Tokens.Count ? chain.Tokens[i + 1].Stamp.IssuedAt : handover ?? options.EvaluatedAt;
            var issued = timeline.Assess(verified.Algorithm!, keyId, stamp.IssuedAt);
            var protectedUntil = timeline.Assess(verified.Algorithm!, keyId, at);
            var hashAtIssue = timeline.AlgorithmAt(stamp.Hash, stamp.IssuedAt);
            var hashAtHandover = timeline.AlgorithmAt(stamp.Hash, at);
            var status = AssessTimestamp(issued, protectedUntil, hashAtIssue, hashAtHandover);
            result.Add(new(new JObject {
                ["keyId"] = keyId, ["signature"] = "valid", ["algorithm"] = verified.Algorithm, ["hash"] = stamp.Hash,
                ["tokenSha512"] = Convert.ToHexStringLower(SHA512.HashData(bytes)), ["issued"] = issued.ToJSON(),
                ["protectedUntil"] = protectedUntil.ToJSON(), ["hashAtIssue"] = hashAtIssue, ["hashAtHandover"] = hashAtHandover,
                ["status"] = status
            }, issued, status));
        }
        return result;
    }

    private static String PreservationOf(IReadOnlyList<String> stamps)
    {
        if (stamps.Contains("broken")) return "broken";
        if (stamps.Contains("unproven")) return "unproven";
        // A timely successor supersedes the earlier renewal warning.
        return stamps.Count > 0 ? stamps[^1] : "unproven";
    }

    private static Int64? Time(JToken? timestamp)
        => timestamp?.Type == JTokenType.String && DateTimeOffset.TryParse((String)timestamp!, CultureInfo.InvariantCulture,
               DateTimeStyles.AssumeUniversal, out var t) ? t.ToUnixTimeMilliseconds() : null;

    private static (JArray Measurements, Int32 Unassessed) MeasurementsOf(JObject report, PolicyTimeline timeline, Int64 evaluatedAt,
                                                                          Int64? proof, SignatureHistory? history)
    {
        var measurements = new JArray();
        var unassessed = 0;
        var sessions = (JArray)report["sessions"]!;
        for (var s = 0; s < sessions.Count; s++)
        {
            var session = sessions[s];
            var dimensions = session["dimensions"]!;
            var evidence = dimensions["keyEvidence"] as JObject;
            var documents = new Dictionary<String, JToken>(StringComparer.Ordinal);
            foreach (var d in evidence?["documents"] ?? new JArray()) documents[(String)d["documentSha256"]!] = d;
            var series = (JArray)session["measurements"]!;
            for (var m = 0; m < series.Count; m++)
            {
                var readings = (JArray)series[m]["readings"]!;
                for (var r = 0; r < readings.Count; r++)
                {
                    var reading = readings[r];
                    if (reading["ocmf"] is not JObject ocmf) { unassessed++; continue; }
                    var documentSha256 = (String)ocmf["documentSha256"]!;
                    var algorithm = (String)ocmf["signatureAlgorithm"]!;
                    documents.TryGetValue(documentSha256, out var doc);
                    var time = Time(reading["timestamp"]);
                    var valid = time is { } t0 && PolicyTimeline.Instant(t0);
                    var historical = (String?)evidence?["association"] == "historical-attestation";
                    var covered = historical && valid && doc?["measurementTimes"]?.Values<Int64>().Contains(time!.Value) == true;
                    var sources = doc?["sources"] as JArray ?? [];
                    var ids = sources.Select(source => (String?)source["spkiSha256"]).Distinct().ToArray();
                    var keyId = ids.Length == 1 ? (String?)sources[0]["spkiSha256"] : null;
                    Int64? revokedFrom = null;
                    foreach (var source in sources)
                        if ((Int64?)source["revokedFrom"] is { } revoked && (revokedFrom is null || revoked < revokedFrom)) revokedFrom = revoked;
                    var atMeasurement = valid ? timeline.Assess(algorithm, keyId, time!.Value, revokedFrom) : null;
                    var atProof = proof is null ? null : timeline.Assess(algorithm, keyId, proof.Value, revokedFrom);
                    var status = "unproven";
                    if (atMeasurement is not null && (time > evaluatedAt || (atProof is not null && time > atProof.At)))
                        status = "chronologyConflict";
                    else if ((atMeasurement?.Invalid ?? false) || (history is not null && atProof is not null && atProof.Invalid))
                        status = "rejected";
                    else if (covered && (String?)dimensions["keyTrust"] == "verified" && (String?)doc!["status"] == "verified" &&
                             atMeasurement?.Key == "valid" && atProof?.Key == "valid" &&
                             atMeasurement.Algorithm == "acceptable" && atProof.Algorithm == "acceptable")
                        status = "supported";
                    if (history is not null && status == "supported" && (dimensions["proofChecks"] as JArray)?.Count > 0)
                    {
                        foreach (var source in sources)
                        {
                            var links = history.Publications.Where(p => (Int32)p["session"]! == s &&
                                                                        (String?)p["commitId"] == (String?)source["commitId"]).ToArray();
                            if (links.Any(p => (String?)p["historicalStatus"] == "rejected")) { status = "rejected"; break; }
                            if (links.Length == 0 || links.Any(p => (String?)p["historicalStatus"] != "supported")) status = "unproven";
                        }
                    }
                    measurements.Add(new JObject {
                        ["pointer"] = $"/sessions/{s}/measurements/{m}/readings/{r}", ["documentSha256"] = documentSha256,
                        ["signature"] = "valid", ["algorithm"] = algorithm, ["keyId"] = keyId, ["authorization"] = dimensions["keyTrust"]?.DeepClone(),
                        ["atMeasurement"] = atMeasurement?.ToJSON(), ["atProof"] = atProof?.ToJSON(),
                        ["atEvaluation"] = timeline.Assess(algorithm, keyId, evaluatedAt, revokedFrom).ToJSON(),
                        ["historicalStatus"] = status, ["evidenceRevokedFrom"] = revokedFrom
                    });
                }
            }
        }
        return (measurements, unassessed - (history?.AssessedReadings ?? 0));
    }

    /// <summary>Verify and replay the original evidence package. Authentication failures throw.</summary>
    public static async Task<LongTermVerificationReport> Verify(Byte[] bytes, LongTermVerificationOptions options)
    {
        var evaluatedAt = options.EvaluatedAt;
        if (!PolicyTimeline.Instant(evaluatedAt) || bytes.Length > MaxArchive) throw new ArgumentException("Invalid evaluation time or archive size");
        var archiveSha512 = Convert.ToHexStringLower(SHA512.HashData(bytes));
        if (options.ExpectedArchiveSha512 is not null && options.ExpectedArchiveSha512 != archiveSha512)
            throw new InvalidDataException("Unexpected evidence archive head");
        // Without a manifest signer, time evidence is all a package can have, and serial timestamps give
        // no quorum proof. The replay below rejects a signed manifest when no signer is configured.
        if (options.ManifestKey is null && !options.AllowUnsigned)
            throw new ArgumentException("Long-term verification requires a trusted manifest signer, or allowUnsigned for an unsigned package");
        if (options.ManifestKey is null && (options.TimeQuorum is null || options.History is null))
            throw new ArgumentException("Long-term verification of an unsigned package requires a time quorum and a history configuration");
        var manifestKey = options.ManifestKey is null ? null : COSEKey.Parse(options.ManifestKey);
        var reportKey = options.ReportKey is null ? null : COSEKey.Parse(options.ReportKey);
        var timeline = new PolicyTimeline(options.Policy);
        var archive = options.TimeQuorum is null ? null : TimeRounds.Read(bytes);
        var chain = archive?.Chain ?? EvidenceTimestamps.ReadEvidenceChain(bytes);
        EvidenceTimestamps.Endorsement[] endorsements = [.. chain.Endorsements, .. archive?.Endorsements ?? []];
        COSEKey[] signers = [..new[] { manifestKey, reportKey }.OfType<COSEKey>()];
        var producers = signers.Select(EvidenceCose.KeyId).ToHashSet(StringComparer.Ordinal);
        // A time authority that signed an endorsement can never be the clock for it, neither serial nor in a
        // round, and neither with a COSE key nor as a pinned RFC 3161 TSA. The key ID in an endorsement is
        // unauthenticated: only a signature by that key counts, so an appended forgery naming the authority
        // cannot block the assessment. A TSA key has no COSE algorithm; the endorsement's own one is tried.
        Boolean SignedEndorsement(COSEKey key)
        {
            var keyId = EvidenceCose.KeyId(key);
            return endorsements.Any(e => {
                if (e.Envelope.KeyId != keyId) return false;
                try
                {
                    var algorithm = COSESign1.Parse(e.Envelope.Bytes).Algorithm;
                    var signer = key.Algorithm is not null ? key : algorithm is null ? null : EvidenceCose.WithAlgorithm(key, algorithm.Value);
                    return signer is not null && EvidenceCose.VerifyPayload(e.Envelope.Bytes, signer, EvidenceEndorsementFormat.ContentType).Verified;
                }
                catch (Exception ex) when (ex is not OutOfMemoryException) { return false; }
            });
        }
        var tsaKeys = (options.TimeQuorum?.Authorities ?? []).Where(pin => pin.Certificate is not null).Select(pin => RFC3161.TSACoseKey(pin.Certificate!));
        if (options.TimeAuthorities.Concat(tsaKeys).Any(SignedEndorsement))
            throw new InvalidDataException("Ambiguous or non-independent time authority");
        if (archive is not null && options.History is null) throw new ArgumentException("Time quorum requires a history configuration");
        var extended = archive is null ? null : TimeQuorum.VerifyRounds(archive, timeline, options.TimeQuorum!, options.TimeAuthorities, evaluatedAt, signers);
        var first = extended?.TimeRounds.FirstOrDefault();
        var timestamps = CheckTimestamps(chain, timeline, options, producers, first?.Upper);
        var preservation = PreservationOf(timestamps.Select(t => t.Status).ToArray());
        if (extended is not null)
        {
            var lastLegacy = timestamps.LastOrDefault();
            preservation = first is not null ? PreservationOf([..timestamps.Select(t => t.Status), ..extended.TimeRounds.Select(r => r.Status)]) : "unproven";
            if (first is not null && lastLegacy is not null && first.Lower <= lastLegacy.Issued.At) preservation = "broken";
        }
        Int64? firstProvenAt = preservation is "preserved" or "renewalRequired"
            ? first?.Upper ?? (timestamps.Count > 0 ? timestamps[0].Issued.At : null) : null;
        JObject SignerHistory(COSEKey key)
        {
            var algorithm = key.Algorithm?.Name ?? throw new ArgumentException("An explicit COSE signature algorithm is required");
            var keyId = EvidenceCose.KeyId(key);
            return new JObject { ["signature"] = "valid", ["algorithm"] = algorithm, ["keyId"] = keyId,
                ["atProof"] = firstProvenAt is null ? null : timeline.Assess(algorithm, keyId, firstProvenAt.Value).ToJSON(),
                ["atEvaluation"] = timeline.Assess(algorithm, keyId, evaluatedAt).ToJSON() };
        }
        var manifest = manifestKey is null ? null : SignerHistory(manifestKey);
        var reportSignature = reportKey is null ? null : SignerHistory(reportKey);
        var history = options.History is null ? null : new SignatureHistory(options.History, timeline, evaluatedAt, firstProvenAt);
        var replay = await VerificationEvidencePackage.ReplayWithSessions(chain.Original,
            new EvidencePackageTrust(options.ManifestKey, options.ReportKey, options.AllowUnsigned),
            new EvidenceReplayOptions { Rules = options.Rules, Balance = options.Balance, MeterTrust = options.MeterTrust, EVPublicKeys = options.EVPublicKeys,
                                        DCCTrust = options.DCCTrust },
            history is null ? null : history.Collect).ConfigureAwait(false);
        var actual = replay.ActualReport.ToJSON();
        var (measurements, unassessed) = MeasurementsOf(actual, timeline, evaluatedAt, firstProvenAt, history);
        var policy = timeline.Policy.ToJSON();
        var result = new JObject {
            ["@context"] = history is null ? Context : extended is null ? ContextV2 : manifest is null ? ContextV4 : ContextV3,
            ["evaluatedAt"] = evaluatedAt, ["archiveSha512"] = archiveSha512,
            ["packageSha512"] = Convert.ToHexStringLower(SHA512.HashData(chain.Original)),
            ["policy"] = policy, ["policySha256"] = Sha256Json(policy),
            ["originalReportSha256"] = replay.OriginalReport.Sha256, ["replayReportSha256"] = replay.ActualReport.Sha256,
            ["reproduced"] = replay.Reproduced, ["reportMatches"] = replay.ReportMatches,
            ["policyMatches"] = replay.PolicyMatches,
            ["timestamps"] = new JArray(timestamps.Select(t => t.JSON)), ["firstProvenAt"] = firstProvenAt, ["preservation"] = preservation,
            ["manifest"] = manifest, ["reportSignature"] = reportSignature,
            ["measurements"] = measurements, ["unassessedReadings"] = unassessed
        };
        if (history is not null)
        {
            var historyJSON = history.Options.ToJSON();
            result["history"] = historyJSON;
            result["historySha256"] = Sha256Json(historyJSON);
            result["signatures"] = history.Signatures;
            result["publications"] = history.Publications;
            if (extended is not null)
            {
                result["timePolicy"] = extended.TimePolicy;
                result["timePolicySha256"] = extended.TimePolicySha256;
                result["timeRounds"] = new JArray(extended.TimeRounds.Select(r => r.ToJSON()));
                result["timeDecisions"] = TimeQuorum.Decisions(extended.TimeRounds, preservation, result);
            }
        }
        return new LongTermVerificationReport(result, true);
    }

    /// <summary>Every target a replayed v2 or v3 report can confirm.</summary>
    public static IReadOnlyList<TimeTarget> TimeTargetsOf(LongTermVerificationReport report) => TimeRounds.TargetsOf(report);

    /// <summary>Only a fresh local assessment can be signed.</summary>
    public static Byte[] SignReport(LongTermVerificationReport report, COSEKey signer)
        => report.IsFresh ? EvidenceCose.SignPayload(report.ToMcbor(), signer, ContentType)
                          : throw new InvalidOperationException("Run long-term verification locally before signing");

    /// <summary>Check the signature against the exact expected assessment, normally regenerated offline.</summary>
    public static Boolean VerifyReport(Byte[] bytes, LongTermVerificationReport expected, COSEKey signer)
    {
        var result = EvidenceCose.VerifyPayload(bytes, signer, ContentType);
        return result.Verified && result.Payload!.AsSpan().SequenceEqual(expected.ToMcbor());
    }
}

/// <summary>The draft-07 vocabulary of the bundled long-term schemas. No remote references.</summary>
internal static class LongTermSchemas
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Int32, JObject> Schemas = new();

    internal static JObject Schema(Int32 version) => Schemas.GetOrAdd(version, v => {
        var assembly = typeof(LongTermSchemas).Assembly;
        var path = assembly.GetManifestResourceNames().Single(p => p.EndsWith(".long-term-verification-v" + v + ".schema.json", StringComparison.Ordinal));
        using var reader = new StreamReader(assembly.GetManifestResourceStream(path)!);
        return ChargyLib.ParseJSON(reader.ReadToEnd());
    });

    internal static void Validate(Int32 version, JObject value)
    {
        var schema = Schema(version);
        if (!Matches(value, schema, schema)) throw new InvalidDataException("Schema mismatch: long-term-verification-v" + version);
    }

    internal static Boolean Matches(JToken value, JToken schema, JObject root)
    {
        if (schema["$ref"] is JValue reference)
        {
            var target = (String)reference!;
            if (!target.StartsWith("#/definitions/", StringComparison.Ordinal)) return false;
            return Matches(value, root["definitions"]![target["#/definitions/".Length..]]!, root);
        }
        if (schema["const"] is { } constant && !JToken.DeepEquals(value, constant)) return false;
        if (schema["enum"] is JArray options && !options.Any(v => JToken.DeepEquals(v, value))) return false;
        if (schema["anyOf"] is JArray any && !any.Any(choice => Matches(value, choice, root))) return false;
        if (schema["oneOf"] is JArray one && one.Count(choice => Matches(value, choice, root)) != 1) return false;
        if (schema["allOf"] is JArray all && !all.All(choice => Matches(value, choice, root))) return false;
        if (schema["not"] is JObject not && Matches(value, not, root)) return false;
        if (schema["type"] is { } type)
        {
            var types = type is JArray list ? list.Select(t => (String)t!).ToArray() : [(String)type!];
            if (!types.Any(t => t switch {
                    "object" => value.Type == JTokenType.Object, "array" => value.Type == JTokenType.Array,
                    "string" => value.Type == JTokenType.String, "integer" => value.Type == JTokenType.Integer,
                    "number" => value.Type is JTokenType.Integer or JTokenType.Float, "null" => value.Type == JTokenType.Null,
                    "boolean" => value.Type == JTokenType.Boolean, _ => false }))
                return false;
        }
        if (value is JObject obj)
        {
            var properties = schema["properties"] as JObject;
            if (schema["required"] is JArray required && !required.All(k => obj.Property((String)k!) is not null)) return false;
            foreach (var property in obj.Properties())
            {
                if (properties?[property.Name] is { } child) { if (!Matches(property.Value, child, root)) return false; }
                else if (schema["additionalProperties"] is JValue { Type: JTokenType.Boolean } extra && !(Boolean)extra) return false;
                else if (schema["additionalProperties"] is JObject extraSchema && !Matches(property.Value, extraSchema, root)) return false;
            }
        }
        if (value is JArray array)
        {
            if (schema["items"] is JObject items && !array.All(item => Matches(item, items, root))) return false;
            if ((Int32?)schema["minItems"] is { } min && array.Count < min) return false;
            if ((Int32?)schema["maxItems"] is { } max && array.Count > max) return false;
            if ((Boolean?)schema["uniqueItems"] == true && array.Distinct(JToken.EqualityComparer).Count() != array.Count) return false;
        }
        if (value.Type == JTokenType.String)
        {
            var text = (String)value!;
            if ((Int32?)schema["minLength"] is { } min && text.Length < min) return false;
            if ((Int32?)schema["maxLength"] is { } max && text.Length > max) return false;
            if (schema["pattern"] is JValue pattern && !Regex.IsMatch(text, ((String)pattern!).Replace("$", @"\z"), RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
                return false;
        }
        if (value.Type is JTokenType.Integer or JTokenType.Float)
        {
            var number = (Decimal)value;
            if (schema["minimum"] is JValue minimum && number < (Decimal)minimum) return false;
            if (schema["maximum"] is JValue maximum && number > (Decimal)maximum) return false;
        }
        return true;
    }
}
