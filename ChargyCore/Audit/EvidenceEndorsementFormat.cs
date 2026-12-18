using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using org.GraphDefined.Vanaheimr.COSE;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;
using cloud.charging.open.chargy.EV;
using static cloud.charging.open.chargy.Audit.AuditEncoding;

namespace cloud.charging.open.chargy.Audit;

/// <summary>A parsed endorsement envelope: the checked claim, the unauthenticated key ID and the signed bytes.</summary>
public sealed record EndorsementEnvelope(JObject Endorsement, String KeyId, Byte[] Bytes);

/// <summary>
/// The endorsement format v1 of ChargyCore.TS <c>EvidenceEndorsementFormat.ts</c>: a COSE_Sign1 over the
/// canonical Metrological CBOR of a claim about one unchanged Verification Evidence Package.
/// </summary>
public static class EvidenceEndorsementFormat
{
    /// <summary>The JSON-LD context of an endorsement.</summary>
    public const String Context = "https://open.charging.cloud/contexts/evqi/evidenceEndorsement/v1";
    /// <summary>The COSE content type of an endorsement.</summary>
    public const String ContentType = "application/vnd.openchargingcloud.evqi-evidence-endorsement+cbor";
    /// <summary>application, service, officer.</summary>
    public static readonly IReadOnlyList<String> Roles = ["application", "service", "officer"];
    /// <summary>replayed: the signer reproduced the package locally. acknowledged: no local replay took place. A service signs only replayed: a service that does not replay has nothing to sign.</summary>
    public static readonly IReadOnlyList<String> Statements = ["replayed", "acknowledged"];
    /// <summary>Hash algorithms a digest in an endorsement may name.</summary>
    public static readonly IReadOnlyList<String> DigestAlgorithms = ["SHA-256", "SHA-384", "SHA-512"];
    /// <summary>knownRelease, unknownRelease.</summary>
    public static readonly IReadOnlyList<String> ApplicationCheckResults = ["knownRelease", "unknownRelease"];
    /// <summary>Size limit of a signed endorsement, the same as for every entry of the timestamp chain.</summary>
    public const Int32 MaxBytes = 65536;

    private const Int32 MaxText = 256;
    private const Int32 MaxUri = 2048;
    internal const String ApplicationIdentityPath = "software/application.json";

    internal static Exception Fail(String message) => new InvalidDataException("Invalid evidence endorsement: " + message);

    /// <summary><c>ALGORITHM:hex</c> of <paramref name="data"/>.</summary>
    public static String Digest(String algorithm, Byte[] data)
        => algorithm + ":" + Convert.ToHexStringLower(ApplicationIdentity.HashData(algorithm, data));

    /// <summary>The algorithm a checked digest names.</summary>
    public static String DigestAlgorithm(String value) => value[..value.IndexOf(':')];

    private static Int32 DigestLength(String algorithm) => algorithm switch { "SHA-256" => 64, "SHA-384" => 96, "SHA-512" => 128, _ => 0 };

    private static void ExactKeys(JObject value, String[] keys, String where)
    {
        if (value.Count != keys.Length || !keys.All(value.ContainsKey)) throw Fail(where + " must contain exactly " + String.Join(", ", keys));
    }

    private static String Text(JToken? value, String where)
        => ApplicationIdentity.IsText(value, MaxText, out var text) ? text
           : throw Fail(where + " must be a non-empty trimmed string of at most " + MaxText + " characters without control characters");

    private static JToken OptionalText(JToken? value, String where) => value?.Type == JTokenType.Null ? JValue.CreateNull() : new JValue(Text(value, where));

    private static String DigestField(JToken? value, String where)
    {
        var text = value?.Type == JTokenType.String ? (String)value! : null;
        var colon = text?.IndexOf(':') ?? -1;
        var algorithm = text is null ? "" : text[..Math.Max(0, colon)];
        var length = DigestAlgorithms.Contains(algorithm) ? DigestLength(algorithm) : 0;
        if (text is null || length == 0 || text.Length != algorithm.Length + 1 + length || !Regex.IsMatch(text[(algorithm.Length + 1)..], @"\A[0-9a-f]+\z"))
            throw Fail(where + " must be one of " + String.Join(", ", DigestAlgorithms) + ", a colon and the lowercase hexadecimal digest");
        return text;
    }

    private static Boolean Flag(JToken? value, String where)
        => value?.Type == JTokenType.Boolean ? (Boolean)value : throw Fail(where + " must be a boolean");

    private static String OneOf(JToken? value, IReadOnlyList<String> allowed, String where)
        => value?.Type == JTokenType.String && allowed.Contains((String)value!) ? (String)value!
           : throw Fail(where + " must be one of " + String.Join(", ", allowed));

    private static JObject Software(JToken? value)
    {
        if (value is not JObject obj) throw Fail("replay.implementation must be an object");
        ExactKeys(obj, ["name", "version"], "replay.implementation");
        return new JObject { ["name"] = Text(obj["name"], "replay.implementation.name"), ["version"] = Text(obj["version"], "replay.implementation.version") };
    }

    private static JToken Identity(JToken? value, JObject implementation)
    {
        if (value?.Type == JTokenType.Null) return JValue.CreateNull();
        try
        {
            // The canonical encoding check of ParseEnvelope rejects any input that normalization would change.
            if (value is not JObject obj) throw new InvalidDataException("Invalid application identity: must be an object");
            return ApplicationIdentity.NormalizeFor(obj, (String)implementation["name"]!, (String)implementation["version"]!);
        }
        catch (InvalidDataException error) { throw Fail("replay.application: " + error.Message); }
    }

    private static JObject Replay(JToken? value)
    {
        if (value is not JObject obj) throw Fail("replay must be an object");
        ExactKeys(obj, ["reproduced", "reportMatches", "policyMatches", "findingsMatch", "originalReportDigest",
            "actualReportDigest", "archivedPolicyDigest", "manifestSignature", "implementation", "application"], "replay");
        var implementation = Software(obj["implementation"]);
        var reproduced = Flag(obj["reproduced"], "replay.reproduced");
        var reportMatches = Flag(obj["reportMatches"], "replay.reportMatches");
        var policyMatches = Flag(obj["policyMatches"], "replay.policyMatches");
        var findingsMatch = Flag(obj["findingsMatch"], "replay.findingsMatch");
        var originalReportDigest = DigestField(obj["originalReportDigest"], "replay.originalReportDigest");
        var actualReportDigest = DigestField(obj["actualReportDigest"], "replay.actualReportDigest");
        var archivedPolicyDigest = DigestField(obj["archivedPolicyDigest"], "replay.archivedPolicyDigest");
        var manifestSignature = OneOf(obj["manifestSignature"], ["verified", "unsigned"], "replay.manifestSignature");
        var application = Identity(obj["application"], implementation);
        if (reproduced != (reportMatches && policyMatches)) throw Fail("replay.reproduced must equal reportMatches and policyMatches");
        if (DigestAlgorithm(originalReportDigest) != DigestAlgorithm(actualReportDigest))
            throw Fail("replay.originalReportDigest and replay.actualReportDigest must use the same algorithm");
        if (reportMatches != (originalReportDigest == actualReportDigest)) throw Fail("replay.reportMatches contradicts the report digests");
        if (reportMatches && !findingsMatch) throw Fail("replay.findingsMatch must hold when the reports match");
        return new JObject {
            ["reproduced"] = reproduced, ["reportMatches"] = reportMatches, ["policyMatches"] = policyMatches, ["findingsMatch"] = findingsMatch,
            ["originalReportDigest"] = originalReportDigest, ["actualReportDigest"] = actualReportDigest,
            ["archivedPolicyDigest"] = archivedPolicyDigest, ["manifestSignature"] = manifestSignature,
            ["implementation"] = implementation, ["application"] = application
        };
    }

    private static JObject Release(JToken? value)
    {
        if (value is not JObject obj) throw Fail("applicationCheck.release must be an object or null");
        // All fields explicit; the canonical encoding check of ParseEnvelope rejects unsorted artifacts.
        ExactKeys(obj, ["name", "version", "commit", "artifacts"], "applicationCheck.release");
        try { return ApplicationIdentity.NormalizeRelease(obj); }
        catch (InvalidDataException error) { throw Fail("applicationCheck.release: " + error.Message); }
    }

    #region https URIs in WHATWG-normalized form

    // WHATWG `new URL(x).href === x` for the https scheme, decided on a conservative grammar: every URL
    // accepted here is unchanged by the WHATWG URL parser. Hosts are lowercase ASCII labels or a canonical
    // IPv4 address; IDNA labels, IPv6, the default port, dot segments and characters any percent-encode set
    // of the parser would touch are rejected. See PORTING_PLAN.md §7b.
    private static readonly Regex UriShape = new(
        @"\Ahttps://(?<host>[a-z0-9\-]+(?:\.[a-z0-9\-]+)*)(?::(?<port>[1-9][0-9]{0,4}))?" +
        @"(?<path>/[A-Za-z0-9\-._~!$&'()*+,;=:@/%]*)(?:\?[A-Za-z0-9\-._~!$&()*+,;=:@/?%]*)?(?:#[A-Za-z0-9\-._~!$&'()*+,;=:@/?%#]*)?\z",
        RegexOptions.CultureInvariant);

    internal static Boolean IsNormalizedHttpsUri(String value)
    {
        if (value.Length > MaxUri) return false;
        var match = UriShape.Match(value);
        if (!match.Success) return false;
        var labels = match.Groups["host"].Value.Split('.');
        if (labels.Any(l => l.StartsWith("xn--", StringComparison.Ordinal)) || Regex.IsMatch(labels[^1], @"\A0x[0-9a-f]*\z")) return false;
        if (labels[^1].All(Char.IsAsciiDigit) &&
            (labels.Length != 4 || labels.Any(l => l.Length == 0 || !l.All(Char.IsAsciiDigit) || (l.Length > 1 && l[0] == '0') ||
                                                   l.Length > 3 || Int32.Parse(l, System.Globalization.CultureInfo.InvariantCulture) > 255)))
            return false;
        if (match.Groups["port"].Success && (Int32.Parse(match.Groups["port"].Value, System.Globalization.CultureInfo.InvariantCulture) is > 65535 or 443))
            return false;
        foreach (var segment in match.Groups["path"].Value[1..].Split('/'))
        {
            var dots = Regex.Replace(segment, "%2e", ".", RegexOptions.IgnoreCase);
            if (dots is "." or "..") return false;
        }
        return true;
    }

    #endregion

    private static String HttpsUri(JToken? value, String where)
    {
        var message = where + " must be an https URL in normalized form, without credentials, of at most " + MaxUri + " characters";
        if (value?.Type != JTokenType.String || ApplicationIdentity.HasForbiddenCharacters((String)value!) || !IsNormalizedHttpsUri((String)value!))
            throw Fail(message);
        return (String)value!;
    }

    private static JToken ApplicationCheck(JToken? value)
    {
        if (value?.Type == JTokenType.Null) return JValue.CreateNull();
        if (value is not JObject obj) throw Fail("applicationCheck must be an object or null");
        ExactKeys(obj, ["result", "release", "reference"], "applicationCheck");
        var result = OneOf(obj["result"], ApplicationCheckResults, "applicationCheck.result");
        if ((result == "knownRelease") != (obj["release"]!.Type != JTokenType.Null))
            throw Fail("applicationCheck.release must name the release exactly for knownRelease");
        if (obj["reference"] is not JObject reference) throw Fail("applicationCheck.reference must be an object");
        ExactKeys(reference, ["uri", "digest"], "applicationCheck.reference");
        return new JObject {
            ["result"] = result,
            ["release"] = obj["release"]!.Type == JTokenType.Null ? JValue.CreateNull() : Release(obj["release"]),
            ["reference"] = new JObject { ["uri"] = HttpsUri(reference["uri"], "applicationCheck.reference.uri"),
                                          ["digest"] = DigestField(reference["digest"], "applicationCheck.reference.digest") }
        };
    }

    /// <summary>Validate every field. All fields are required, optional values are explicit nulls. Returns a normalized copy.</summary>
    public static JObject Check(JToken value)
    {
        if (value is not JObject obj) throw Fail("must be an object");
        ExactKeys(obj, ["@context", "packageDigest", "role", "statement", "replay", "applicationCheck", "authority", "reference", "claimedAt"],
                  "endorsement");
        if (!(obj["@context"]!.Type == JTokenType.String && (String)obj["@context"]! == Context)) throw Fail("unknown @context");
        var statement = OneOf(obj["statement"], Statements, "statement");
        if ((statement == "replayed") != (obj["replay"]!.Type != JTokenType.Null))
            throw Fail("replay must be present exactly for the statement replayed");
        var role = OneOf(obj["role"], Roles, "role");
        if (role == "service" && statement != "replayed")
            throw Fail("a service signs only the statement replayed");
        var claimedAt = obj["claimedAt"]!;
        if (claimedAt.Type != JTokenType.Null &&
            (claimedAt.Type != JTokenType.Integer || !Int64.TryParse(claimedAt.ToString(Newtonsoft.Json.Formatting.None), out var at) ||
             at < 0 || at > 8640000000000000))
            throw Fail("claimedAt must be UTC Unix milliseconds or null");
        var packageDigest = DigestField(obj["packageDigest"], "packageDigest");
        return new JObject {
            ["@context"] = Context, ["packageDigest"] = packageDigest, ["role"] = role, ["statement"] = statement,
            ["replay"] = statement == "replayed" ? Replay(obj["replay"]) : JValue.CreateNull(),
            ["applicationCheck"] = ApplicationCheck(obj["applicationCheck"]),
            ["authority"] = OptionalText(obj["authority"], "authority"),
            ["reference"] = OptionalText(obj["reference"], "reference"),
            ["claimedAt"] = claimedAt.Type == JTokenType.Null ? JValue.CreateNull() : new JValue((Int64)claimedAt)
        };
    }

    /// <summary>Digests of one original package, computed once per algorithm.</summary>
    internal sealed class PackageBinding(Byte[] original)
    {
        internal Byte[] Original { get; } = original;
        internal Dictionary<String, String> Digests { get; } = new(StringComparer.Ordinal);
        internal Boolean IdentityRead { get; set; }
        internal JObject? Identity { get; set; }
    }

    // The package's own claim. Its format is checked when the package is opened; here only as far
    // as the comparison needs it, and an identity that cannot be read is rejected.
    private static JObject? ClaimedIdentity(Byte[] original)
    {
        if (!EvidenceArchive.Read(original).TryGetValue(ApplicationIdentityPath, out var bytes)) return null;
        try
        {
            var parsed = ChargyLib.ParseJSON(new UTF8Encoding(false, true).GetString(bytes));
            if (parsed["application"] is JObject && parsed["artifacts"] is JArray artifacts && artifacts.All(a => a is JObject))
                return parsed;
        }
        catch (Exception e) when (e is not OutOfMemoryException) { }
        throw Fail("applicationCheck: the package's application identity cannot be read");
    }

    /// <summary>The endorsement names this package, and checks an application identity only if the package has one.</summary>
    internal static void CheckBinding(JObject endorsement, PackageBinding binding)
    {
        var packageDigest = (String)endorsement["packageDigest"]!;
        var algorithm = DigestAlgorithm(packageDigest);
        if (!binding.Digests.TryGetValue(algorithm, out var expected)) binding.Digests[algorithm] = expected = Digest(algorithm, binding.Original);
        if (packageDigest != expected) throw new InvalidDataException("Endorsement does not bind this evidence package");
        if (endorsement["applicationCheck"] is not JObject check) return;
        if (!binding.IdentityRead)
        {
            binding.Identity = ClaimedIdentity(binding.Original);
            binding.IdentityRead = true;
        }
        if (binding.Identity is null) throw Fail("applicationCheck requires a package with an application identity");
        if (check["release"] is JObject release && !ApplicationIdentity.MatchesRelease(binding.Identity, release))
            throw Fail("applicationCheck.release is not the release the package's application identity claims");
    }

    /// <summary>Deterministic Metrological CBOR of a checked endorsement.</summary>
    public static Byte[] Encode(JObject endorsement) => Mcbor(Check(endorsement));

    /// <summary>Structural checks only. The signature is checked against a locally selected key by <see cref="EvidenceEndorsements.Verify"/>.</summary>
    public static EndorsementEnvelope ParseEnvelope(Byte[] bytes)
    {
        if (bytes.Length == 0 || bytes.Length > MaxBytes) throw Fail("envelope size");
        COSESign1 envelope;
        try { envelope = COSESign1.Parse(bytes); }
        catch (Exception e) when (e is not OutOfMemoryException) { throw Fail("not a COSE_Sign1 envelope"); }
        var keyId = envelope.ProtectedHeader.KeyIdentifier;
        var type = envelope.ProtectedHeader.ContentType;
        if (keyId is null || envelope.Payload is null || !envelope.IsTagged || !envelope.UnprotectedHeader.IsEmpty ||
            type is not { Kind: CBORValueKind.TextString } || type.Value.AsText() != ContentType)
            throw Fail("unexpected COSE envelope or content type");
        JToken decoded;
        try { decoded = Decode(CBORValue.Parse(envelope.Payload)); }
        catch (Exception e) when (e is not OutOfMemoryException) { throw Fail("payload is not Metrological CBOR"); }
        var endorsement = Check(decoded);
        if (!envelope.Payload.AsSpan().SequenceEqual(Mcbor(endorsement))) throw Fail("payload is not in canonical form");
        return new(endorsement, Convert.ToHexStringLower(keyId), bytes.ToArray());
    }
}
