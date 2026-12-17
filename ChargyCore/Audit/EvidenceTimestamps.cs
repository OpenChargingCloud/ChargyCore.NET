using System.Security.Cryptography;
using System.Text.RegularExpressions;
using org.GraphDefined.Vanaheimr.Illias;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;
using org.GraphDefined.Vanaheimr.COSE;

namespace cloud.charging.open.chargy.Audit;

/// <summary>Only digests travel to a time authority.</summary>
/// <param name="Hash">SHA-384 or SHA-512.</param>
public sealed record EvidenceTimeRequest(String Hash, String PackageDigest, IReadOnlyList<String> PreviousDigests);

/// <summary>Digests of one append-only chain: the original once and each entry once per algorithm.</summary>
internal sealed class ChainDigestCache
{
    internal readonly Dictionary<String, String> Original = new(StringComparer.Ordinal);
    internal readonly Dictionary<String, List<String>> Entries = new(StringComparer.Ordinal);
}

/// <summary>Append-only COSE timestamp chains around an unchanged evidence package.</summary>
public static class EvidenceTimestamps
{
    /// <summary>JSON-LD context of a signed evidence timestamp.</summary>
    public const String Context = "https://open.charging.cloud/contexts/evqi/evidenceTimestamp/v1";
    /// <summary>Protected COSE content type of a signed evidence timestamp.</summary>
    public const String ContentType = "application/vnd.openchargingcloud.evqi-evidence-timestamp+cbor";

    internal sealed record Stamp(String Hash, String PackageDigest, IReadOnlyList<String> PreviousDigests, Int64 IssuedAt);
    internal sealed record Token(Byte[] Bytes, Stamp Stamp, String KeyId);
    internal sealed class Chain(Byte[] original)
    {
        internal Byte[] Original { get; } = original;
        internal List<Token> Tokens { get; } = [];
    }

    private const Int32 MaxTokens = 64;
    private const String OriginalPath = "evidence.vep";
    private static String Path(Int32 i) => "timestamps/" + (i + 1).ToString("D4") + ".cose";

    internal static Boolean Instant(Int64 time) => PolicyTimeline.Instant(time);

    /// <summary>External pins use the public COSE key thumbprint, never a self-asserted issuer ID.</summary>
    public static String LongTermKeyId(COSEKey key) => EvidenceCose.KeyId(key);

    /// <summary>Test probe: observes every archive digest computed in the current async flow.</summary>
    internal static readonly AsyncLocal<Action?> HashObserver = new();

    internal static Func<Byte[], Byte[]> HashFunction(String hash) => hash switch {
        "SHA-384" => data => { HashObserver.Value?.Invoke(); return SHA384.HashData(data); },
        "SHA-512" => data => { HashObserver.Value?.Invoke(); return SHA512.HashData(data); },
        _ => throw new InvalidDataException("Unsupported timestamp digest")
    };

    /// <summary>Keeps a renewal linear in the archive size. Each new entry hashes only itself,
    /// never all earlier entries again. Returns a copy that later appends never change.</summary>
    internal static (String Original, String[] Entries) CachedChainDigests(ChainDigestCache cache, String hash, Byte[] original,
                                                                           IReadOnlyList<Byte[]> entries, Func<Byte[], String> digest)
    {
        if (!cache.Original.TryGetValue(hash, out var originalDigest))
            cache.Original[hash] = originalDigest = digest(original);
        if (!cache.Entries.TryGetValue(hash, out var done))
            cache.Entries[hash] = done = [];
        if (done.Count > entries.Count) throw new InvalidOperationException("Digest cache belongs to another chain");
        for (var i = done.Count; i < entries.Count; i++) done.Add(digest(entries[i]));
        return (originalDigest, done.ToArray());
    }

    private static EvidenceTimeRequest Request(Chain chain, String hash, ChainDigestCache cache)
    {
        var function = HashFunction(hash);
        var digests = CachedChainDigests(cache, hash, chain.Original, chain.Tokens.Select(t => t.Bytes).ToArray(),
                                         data => Convert.ToHexStringLower(function(data)));
        return new(hash, digests.Original, digests.Entries);
    }

    private static Byte[] Encode(EvidenceTimeRequest req, Int64 issuedAt)
    {
        var pattern = req.Hash == "SHA-384" ? @"\A[0-9a-f]{96}\z" : @"\A[0-9a-f]{128}\z";
        Boolean Valid(String? d) => d is not null && Regex.IsMatch(d, pattern);
        if (!Instant(issuedAt) || req.Hash is not ("SHA-384" or "SHA-512") || req.PreviousDigests is null ||
            req.PreviousDigests.Count >= MaxTokens || !Valid(req.PackageDigest) || !req.PreviousDigests.All(Valid))
            throw new InvalidDataException("Invalid evidence timestamp request");
        return CBORValue.FromMap([
            new(CBORValue.FromText("@context"), CBORValue.FromText(Context)),
            new(CBORValue.FromText("hash"), CBORValue.FromText(req.Hash)),
            new(CBORValue.FromText("packageDigest"), CBORValue.FromText(req.PackageDigest)),
            new(CBORValue.FromText("previousDigests"), CBORValue.FromArray(req.PreviousDigests.Select(CBORValue.FromText).ToList())),
            new(CBORValue.FromText("issuedAt"), CBORValue.FromInt64(issuedAt))
        ]).ToByteArray(CBORWriterOptions.Canonical);
    }

    /// <summary>The text and integer fields of a decoded CBOR map, for re-encoding and exact comparison.</summary>
    internal static Dictionary<String, CBORValue> Map(Byte[] payload)
    {
        var value = CBORValue.Parse(payload);
        if (value.Kind != CBORValueKind.Map) throw new InvalidDataException("Invalid timestamp envelope");
        var map = new Dictionary<String, CBORValue>(StringComparer.Ordinal);
        foreach (var pair in value.AsMap())
        {
            if (pair.Key.Kind != CBORValueKind.TextString || !map.TryAdd(pair.Key.AsText(), pair.Value))
                throw new InvalidDataException("Invalid timestamp envelope");
        }
        return map;
    }

    internal static String? Text(Dictionary<String, CBORValue> map, String name)
        => map.TryGetValue(name, out var v) && v.Kind == CBORValueKind.TextString ? v.AsText() : null;

    internal static Int64 Integer(Dictionary<String, CBORValue> map, String name)
        => map.TryGetValue(name, out var v) && v.Kind is CBORValueKind.UnsignedInteger or CBORValueKind.NegativeInteger
            ? v.AsInt64() : throw new InvalidDataException("Invalid integer field " + name);

    private static void Collect(Chain chain, Byte[] bytes, ChainDigestCache cache)
    {
        if (bytes.Length == 0 || bytes.Length > 65536 || chain.Tokens.Count >= MaxTokens)
            throw new InvalidDataException("Timestamp chain limit exceeded");
        var envelope = COSESign1.Parse(bytes);
        var keyId = envelope.ProtectedHeader.KeyIdentifier;
        var type = envelope.ProtectedHeader.ContentType;
        if (keyId is null || envelope.Payload is null || !envelope.IsTagged || !envelope.UnprotectedHeader.IsEmpty ||
            type is not { Kind: CBORValueKind.TextString } || type.Value.AsText() != ContentType)
            throw new InvalidDataException("Invalid timestamp envelope");
        var map = Map(envelope.Payload);
        var hash = Text(map, "hash") ?? throw new InvalidDataException("Invalid timestamp envelope");
        var issuedAt = Integer(map, "issuedAt");
        var expected = Request(chain, hash, cache);
        if (!envelope.Payload.AsSpan().SequenceEqual(Encode(expected, issuedAt)))
            throw new InvalidDataException("Timestamp does not bind this VEP and its complete history");
        if (issuedAt <= (chain.Tokens.Count > 0 ? chain.Tokens[^1].Stamp.IssuedAt : -1))
            throw new InvalidDataException("Timestamp times must strictly increase");
        chain.Tokens.Add(new(bytes, new(hash, expected.PackageDigest, expected.PreviousDigests, issuedAt), Convert.ToHexStringLower(keyId)));
    }

    /// <summary>Structural checks only. Authentication is always performed by the long-term verification.</summary>
    internal static Chain ReadEvidenceChain(Byte[] bytes)
    {
        var entries = EvidenceArchive.Read(bytes);
        if (!entries.TryGetValue(OriginalPath, out var original))
        {
            if (!entries.ContainsKey("manifest.mcbor") || !entries.ContainsKey("reports/verification.mcbor"))
                throw new InvalidDataException("Expected an evidence package");
            return new(bytes.ToArray());
        }
        if (entries.Count < 2 || entries.Count > MaxTokens + 1) throw new InvalidDataException("Invalid timestamp count");
        var chain = new Chain(original);
        var cache = new ChainDigestCache();
        for (var i = 0; i < entries.Count - 1; i++)
        {
            if (!entries.TryGetValue(Path(i), out var token)) throw new InvalidDataException("Unexpected entry or missing timestamp");
            Collect(chain, token, cache);
        }
        return chain;
    }

    /// <summary>Only digests travel to the time authority. A renewal rehashes the original and every previous COSE token.</summary>
    public static EvidenceTimeRequest CreateRequest(Byte[] bytes, String hash = "SHA-384")
    {
        var chain = ReadEvidenceChain(bytes);
        if (chain.Tokens.Count >= MaxTokens) throw new InvalidDataException("Timestamp chain limit exceeded");
        return Request(chain, hash, new ChainDigestCache());
    }

    /// <summary>Authority-side operation. The authority supplies its own trusted UTC millisecond instant.</summary>
    public static Byte[] SignRequest(EvidenceTimeRequest request, Int64 issuedAt, COSEKey authority)
        => EvidenceCose.SignPayload(Encode(request, issuedAt), authority, ContentType);

    /// <summary>Assemble an untrusted archive. Run the long-term verification before relying on it.</summary>
    public static Byte[] Append(Byte[] bytes, Byte[] token)
    {
        var chain = ReadEvidenceChain(bytes);
        Collect(chain, token, new ChainDigestCache());
        var entries = new Dictionary<String, Byte[]> { [OriginalPath] = chain.Original };
        for (var i = 0; i < chain.Tokens.Count; i++) entries[Path(i)] = chain.Tokens[i].Bytes;
        return EvidenceArchive.Write(entries);
    }
}
