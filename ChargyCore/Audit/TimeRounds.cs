using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using org.GraphDefined.Vanaheimr.Illias;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;
using org.GraphDefined.Vanaheimr.COSE;

namespace cloud.charging.open.chargy.Audit;

/// <summary>A claim on a reading, an event or a signature. It stays a claim until the path and digest match an independently replayed report.</summary>
/// <param name="Kind">reading, event or signature.</param>
public sealed record TimeTarget(String Kind, Int64 Session, String Path, String Sha256)
{
    internal String Key => new JArray(Kind, Session, Path, Sha256).ToString(Newtonsoft.Json.Formatting.None);
    internal JObject ToJSON() => new() { ["kind"] = Kind, ["session"] = Session, ["path"] = Path, ["sha256"] = Sha256 };
}

/// <summary>A time round binds the base archive, every earlier round and the listed targets.</summary>
public sealed record TimeRoundRequest(String Hash, String BaseDigest, IReadOnlyList<String> PreviousDigests, IReadOnlyList<TimeTarget> Targets)
{
    internal JObject ToJSON() => new() {
        ["hash"] = Hash, ["baseDigest"] = BaseDigest, ["previousDigests"] = new JArray(PreviousDigests),
        ["targets"] = new JArray(Targets.Select(t => t.ToJSON()))
    };
}

/// <summary>One vote of a time authority.</summary>
/// <param name="Format">cose or rfc3161.</param>
public sealed record TimeToken(String Format, String KeyId, Byte[] Bytes);

/// <summary>Independent time rounds around a timestamped evidence package.</summary>
public static class TimeRounds
{
    private const String Context = "https://open.charging.cloud/contexts/evqi/timeRound/v1";
    private const String MediaType = "application/vnd.openchargingcloud.evqi-time-round+cbor";
    private const Int32 MaxRounds = 64;
    private const String BasePath = "base.vepl";
    private static readonly Regex Hex64 = new(@"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant);

    internal sealed record Round(TimeRoundRequest Request, IReadOnlyList<TimeToken> Tokens, Byte[] Raw);
    internal sealed class Archive(Byte[] @base)
    {
        internal Byte[] Base { get; } = @base;
        internal List<Round> Rounds { get; } = [];
    }

    internal static String Digest(String hash, Byte[] data)
    {
        if (hash is not ("SHA-384" or "SHA-512")) throw new InvalidDataException("Unsupported time round digest");
        return Convert.ToHexStringLower(EvidenceTimestamps.HashFunction(hash)(data));
    }

    /// <summary>Every target a replayed v2 or v3 report can confirm: OCMF documents and historical signatures.</summary>
    public static IReadOnlyList<TimeTarget> TargetsOf(LongTermVerificationReport report) => TargetsOf(report.ToJSON());

    internal static List<TimeTarget> TargetsOf(JObject report)
    {
        var targets = new List<TimeTarget>();
        foreach (var row in report["measurements"]!)
        {
            var match = Regex.Match((String)row["pointer"]!, @"\A/sessions/(\d+)(/.*)\z");
            if (!match.Success) throw new InvalidDataException("Invalid OCMF target path");
            foreach (var kind in new[] { "reading", "signature" })
                targets.Add(new(kind, Int64.Parse(match.Groups[1].Value), match.Groups[2].Value, (String)row["documentSha256"]!));
        }
        foreach (var row in report["signatures"] ?? new JArray())
        {
            if ((String?)row["signature"] != "validSignature" || (String?)row["payloadSha256"] is not { } sha) continue;
            var session = (Int64)row["session"]!;
            var path = (String)row["path"]!;
            targets.Add(new("signature", session, path, sha));
            targets.Add(new((String?)row["role"] == "meter" || (String?)row["profile"] == "measurement" ? "reading" : "event", session, path, sha));
        }
        return targets;
    }

    private static TimeTarget[] CheckedTargets(IReadOnlyList<TimeTarget>? input)
    {
        if (input is null || input.Count > 4096) throw new InvalidDataException("Invalid time target list");
        var seen = new HashSet<String>(StringComparer.Ordinal);
        return input.Select(item => {
            if (item is null || item.Kind is not ("reading" or "event" or "signature") || item.Session is < 0 or > 9007199254740991 ||
                item.Path is null || !item.Path.StartsWith('/') || item.Path.Length > 256 ||
                item.Sha256 is null || !Hex64.IsMatch(item.Sha256) || !seen.Add(item.Key))
                throw new InvalidDataException("Invalid or duplicate time target");
            return item with { };
        }).ToArray();
    }

    private static TimeRoundRequest Request(Archive archive, IReadOnlyList<TimeTarget>? targets, String hash, ChainDigestCache cache)
    {
        if (archive.Rounds.Count >= MaxRounds) throw new InvalidDataException("Too many time rounds");
        var digests = EvidenceTimestamps.CachedChainDigests(cache, hash, archive.Base, archive.Rounds.Select(r => r.Raw).ToArray(),
                                                            data => Digest(hash, data));
        return new(hash, digests.Original, digests.Entries, CheckedTargets(targets));
    }

    /// <summary>RFC 3161 messageImprint covers these bytes. COSE signs their digest and the time interval.</summary>
    public static Byte[] RequestBytes(TimeRoundRequest request)
    {
        var json = request.ToJSON();
        json["@context"] = Context;
        return CanonicalJSON.ToUTF8Bytes(json);
    }

    private static Byte[] TimePayload(TimeRoundRequest request, Int64 issuedAt, Int64 uncertaintyMs)
    {
        if (!PolicyTimeline.Instant(issuedAt) || !PolicyTimeline.Instant(uncertaintyMs) ||
            !PolicyTimeline.Instant(issuedAt - uncertaintyMs) || !PolicyTimeline.Instant(issuedAt + uncertaintyMs))
            throw new InvalidDataException("Invalid time interval");
        return CBORValue.FromMap([
            new(CBORValue.FromText("@context"), CBORValue.FromText(Context)),
            new(CBORValue.FromText("hash"), CBORValue.FromText(request.Hash)),
            new(CBORValue.FromText("digest"), CBORValue.FromText(Digest(request.Hash, RequestBytes(request)))),
            new(CBORValue.FromText("issuedAt"), CBORValue.FromInt64(issuedAt)),
            new(CBORValue.FromText("uncertaintyMs"), CBORValue.FromInt64(uncertaintyMs))
        ]).ToByteArray(CBORWriterOptions.Canonical);
    }

    /// <summary>Authority-side operation: sign the round digest together with a time interval.</summary>
    public static TimeToken Sign(TimeRoundRequest request, Int64 issuedAt, Int64 uncertaintyMs, COSEKey key)
        => new("cose", EvidenceCose.KeyId(key), EvidenceCose.SignPayload(TimePayload(request, issuedAt, uncertaintyMs), key, MediaType));

    internal static (Int64 IssuedAt, Int64 UncertaintyMs, String Algorithm) VerifyCOSE(TimeRoundRequest request, TimeToken token, COSEKey key)
    {
        var signed = EvidenceCose.VerifyPayload(token.Bytes, key, MediaType);
        if (!signed.Verified) throw new InvalidDataException("Invalid time round signature");
        var map = EvidenceTimestamps.Map(signed.Payload!);
        var issuedAt = EvidenceTimestamps.Integer(map, "issuedAt");
        var uncertainty = EvidenceTimestamps.Integer(map, "uncertaintyMs");
        if (!signed.Payload!.AsSpan().SequenceEqual(TimePayload(request, issuedAt, uncertainty)))
            throw new InvalidDataException("Wrong time round commitment");
        return (issuedAt, uncertainty, signed.Algorithm!);
    }

    private static String Path(Int32 index) => "rounds/" + (index + 1).ToString("D4") + ".json";

    private static Byte[] Encode(TimeRoundRequest request, IReadOnlyList<TimeToken> tokens)
    {
        if (tokens is null || tokens.Count is 0 or > 32) throw new InvalidDataException("Invalid time token count");
        var seen = new HashSet<String>(StringComparer.Ordinal);
        var list = new JArray();
        foreach (var token in tokens)
        {
            if (token?.KeyId is null || !Hex64.IsMatch(token.KeyId) || !seen.Add(token.KeyId) || token.Format is not ("rfc3161" or "cose") ||
                token.Bytes is null || token.Bytes.Length is 0 or > 65536)
                throw new InvalidDataException("Invalid or repeated time token");
            list.Add(new JObject { ["format"] = token.Format, ["keyId"] = token.KeyId, ["hex"] = Convert.ToHexStringLower(token.Bytes) });
        }
        return CanonicalJSON.ToUTF8Bytes(new JObject { ["request"] = request.ToJSON(), ["tokens"] = list });
    }

    internal static Archive Read(Byte[] bytes)
    {
        var entries = EvidenceArchive.Read(bytes);
        if (!entries.TryGetValue(BasePath, out var @base)) return new(bytes.ToArray());
        if (entries.Count < 2 || entries.Count > MaxRounds + 1) throw new InvalidDataException("Invalid time round count");
        var archive = new Archive(@base);
        var cache = new ChainDigestCache();
        for (var i = 0; i < entries.Count - 1; i++)
        {
            if (!entries.TryGetValue(Path(i), out var raw) || raw.Length > 8 * 1024 * 1024)
                throw new InvalidDataException("Invalid time round inventory");
            var parsed = ChargyLib.ParseJSON(new UTF8Encoding(false, true).GetString(raw));
            var targets = (parsed["request"]?["targets"] as JArray ?? throw new InvalidDataException("Invalid time round"))
                .Select(t => new TimeTarget((String)t["kind"]!, (Int64)t["session"]!, (String)t["path"]!, (String)t["sha256"]!)).ToArray();
            var request = Request(archive, targets, (String?)parsed["request"]!["hash"] ?? "", cache);
            if (parsed["tokens"] is not JArray { Count: <= 32 } list) throw new InvalidDataException("Invalid time tokens");
            var tokens = list.Select(t => {
                if (t["hex"]?.Type != JTokenType.String || ((String)t["hex"]!).Length > 131072) throw new InvalidDataException("Invalid timestamp length");
                return new TimeToken((String)t["format"]!, (String)t["keyId"]!, Convert.FromHexString((String)t["hex"]!));
            }).ToArray();
            if (!raw.AsSpan().SequenceEqual(Encode(request, tokens))) throw new InvalidDataException("Time round does not bind the full archive");
            archive.Rounds.Add(new(request, tokens, raw));
        }
        return archive;
    }

    /// <summary>The request a time authority signs next. It binds the base, all earlier rounds and the targets.</summary>
    public static TimeRoundRequest CreateRequest(Byte[] bytes, IReadOnlyList<TimeTarget>? targets = null, String hash = "SHA-384")
    {
        var archive = Read(bytes);
        EvidenceTimestamps.ReadEvidenceChain(archive.Base);
        return Request(archive, targets ?? [], hash, new ChainDigestCache());
    }

    /// <summary>Assembly performs structural checks. Only the long-term verification authenticates the result.</summary>
    public static Byte[] Append(Byte[] bytes, TimeRoundRequest request, IReadOnlyList<TimeToken> tokens)
    {
        var archive = Read(bytes);
        EvidenceTimestamps.ReadEvidenceChain(archive.Base);
        var expected = Request(archive, request.Targets, request.Hash, new ChainDigestCache());
        if (!RequestBytes(request).AsSpan().SequenceEqual(RequestBytes(expected))) throw new InvalidDataException("Time round request mismatch");
        var entries = new Dictionary<String, Byte[]> { [BasePath] = archive.Base };
        for (var i = 0; i < archive.Rounds.Count; i++) entries[Path(i)] = archive.Rounds[i].Raw;
        var raw = Encode(expected, tokens);
        if (raw.Length > 8 * 1024 * 1024) throw new InvalidDataException("Time round too large");
        entries[Path(archive.Rounds.Count)] = raw;
        return EvidenceArchive.Write(entries);
    }

    /// <summary>The unchanged original evidence package inside timestamps and time rounds.</summary>
    public static Byte[] ExtractOriginalEvidencePackage(Byte[] bytes)
        => EvidenceTimestamps.ReadEvidenceChain(Read(bytes).Base).Original.ToArray();
}
