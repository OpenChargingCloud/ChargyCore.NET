using System.Security.Cryptography;
using System.Text;
using cloud.charging.open.chargy.Crypto;

namespace cloud.charging.open.chargy.Formats.OCMF;

/// <summary>Canonical identity and the verifier's representation for one OCMF algorithm.</summary>
public sealed record OCMFProfileKey(String Spki, String VerificationHex, String SignatureAlgorithm);

/// <summary>Independent component status. An unavailable algorithm or process error never counts as success.</summary>
public enum ComponentStatus
{
    /// <summary>Component verified.</summary>
    Valid,
    /// <summary>Component or signature encoding rejected.</summary>
    Invalid,
    /// <summary>No implementation of this algorithm.</summary>
    Unsupported,
    /// <summary>Unexpected verification failure.</summary>
    Error,
    /// <summary>No usable key or framing.</summary>
    NotEvaluated
}

/// <summary>Composite verification trace, with all byte fields encoded as hex.</summary>
public sealed record CompositeResult(String Algorithm, String Context, String Prehash, String Representative,
                                     ComponentStatus PostQuantum, ComponentStatus Classical)
{
    /// <summary>Both components must independently verify.</summary>
    public Boolean Valid => PostQuantum == ComponentStatus.Valid && Classical == ComponentStatus.Valid;
}

/// <summary>Strict OCMF algorithm and SPKI profiles. Composite signatures bind the same representative twice.</summary>
public static class OCMFKeyProfiles
{
    private sealed record Composite(String PQ, Int32 KeyBytes, Int32 SignatureBytes, String Traditional, Byte Oid);
    private static readonly Dictionary<String, Composite> Profiles = new(StringComparer.Ordinal)
    {
        ["MLDSA44-Ed25519-SHA512"] = new("ML-DSA-44", 1312, 2420, "Ed25519", 39),
        ["MLDSA65-Ed25519-SHA512"] = new("ML-DSA-65", 1952, 3309, "Ed25519", 48),
        ["MLDSA87-Ed448-SHAKE256"] = new("ML-DSA-87", 2592, 4627, "Ed448", 51),
        ["MLDSA65-ECDSA-P384-SHA512"] = new("ML-DSA-65", 1952, 3309, "ECDSA-P384", 46),
        ["MLDSA87-ECDSA-P384-SHA512"] = new("ML-DSA-87", 2592, 4627, "ECDSA-P384", 49)
    };

    internal static IEnumerable<String> Names => Profiles.Keys;

    private static (String Prefix, Int32 Size, String SA)? Profile(String name)
    {
        if (Profiles.TryGetValue(name, out var p))
        {
            var n = p.KeyBytes + (p.Traditional switch { "Ed25519" => 32, "Ed448" => 57, _ => 97 });
            return ($"3082{n + 17:X4}300A06082B060105050706{p.Oid:X2}0382{n + 1:X4}00", n, name);
        }
        return name switch {
            // Older meters. A session signed with them gets a warning.
            "ECDSA-secp192k1" => ("3046301006072A8648CE3D020106052B8104001F033200", 49, name + "-SHA256"),
            "ECDSA-secp192r1" => ("3049301306072A8648CE3D020106082A8648CE3D030101033200", 49, name + "-SHA256"),
            "ECDSA-secp256k1" => ("3056301006072A8648CE3D020106052B8104000A034200", 65, name + "-SHA256"),
            "ECDSA-secp256r1" => ("3059301306072A8648CE3D020106082A8648CE3D030107034200", 65, name + "-SHA256"),
            "ECDSA-secp384r1" => ("3076301006072A8648CE3D020106052B81040022036200", 97, name + "-SHA384"),
            "ECDSA-secp521r1" => ("30819B301006072A8648CE3D020106052B8104002303818600", 133, name + "-SHA512"),
            "EdDSA-Ed25519" => ("302A300506032B6570032100", 32, name),
            "EdDSA-Ed448" => ("3043300506032B6571033A00", 57, name),
            "ML-DSA-44" => ("30820532300B06096086480165030403110382052100", 1312, name),
            "ML-DSA-65" => ("308207B2300B0609608648016503040312038207A100", 1952, name),
            "ML-DSA-87" => ("30820A32300B060960864801650304031303820A2100", 2592, name),
            _ => null
        };
    }

    /// <summary>Check DER, OID, byte count and declared structure before comparing identities.</summary>
    public static OCMFProfileKey? Resolve(String algorithm, String value, IReadOnlyList<String> encodings)
    {
        if (Profile(algorithm) is not { } profile) return null;
        var pipeline = encodings.ToArray();
        if (pipeline is ["COSE_Key", _] or ["COSE_Key", "CBOR", _] or ["ECPoint", _])
        {
            var converted = LiveLinkPublicKey.Read(value, pipeline, algorithm);
            return converted.KeyHEX is { } bytes ? Resolve(algorithm, bytes, []) : null;
        }
        var structure = pipeline switch {
            [] or [_] => "auto",
            ["raw", _] => "raw",
            ["SubjectPublicKeyInfo", "DER", _] or ["SubjectPublicKeyInfo", "DER", "base64", "PEM"] => "spki",
            _ => null
        };
        if (structure is null) return null;
        var decoded = LiveLinkPublicKey.Read(value, pipeline.Length == 0 ? ["hex"] : [pipeline[^1]], algorithm);
        if (decoded.KeyHEX is not { } hex || !hex.All(Char.IsAsciiHexDigit)) return null;
        var wrapped = hex.Length == profile.Prefix.Length + 2 * profile.Size &&
                      hex.StartsWith(profile.Prefix, StringComparison.OrdinalIgnoreCase);
        var ec = algorithm.StartsWith("ECDSA-", StringComparison.Ordinal);
        if (wrapped ? structure == "raw" : ec || structure == "spki" || hex.Length != 2 * profile.Size) return null;
        var raw = (wrapped ? hex[profile.Prefix.Length..] : hex).ToUpperInvariant();
        if (ec && !raw.StartsWith("04", StringComparison.Ordinal)) return null;
        var spki = profile.Prefix + raw;
        return new(spki, ec ? spki : raw, profile.SA);
    }

    /// <summary>Whether both halves of a raw composite key are keys of their algorithms.</summary>
    internal static Boolean IsValidPublicKey(String name, Byte[] raw)
    {
        var p = Profiles[name];
        return raw.Length == Profile(name)!.Value.Size &&
               (p.Traditional != "ECDSA-P384" || raw[p.KeyBytes] == 4) &&
               IsKeyOf(SignatureSuites.TryGet(p.PQ),          raw.AsSpan(0, p.KeyBytes)) &&
               IsKeyOf(SignatureSuites.TryGet(p.Traditional), raw.AsSpan(p.KeyBytes));
    }

    /// <summary>Whether raw bytes are a key of the algorithm. Without a suite nothing is known to be wrong with them.</summary>
    internal static Boolean IsKeyOf(ISignatureSuite? suite, ReadOnlySpan<Byte> key)
        => suite switch {
               null                       => true,
               EdDSASignatureSuite eddsa  => eddsa.IsPoint(key),
               _                          => suite.IsValidPublicKey(key)
           };

    /// <summary>How many bytes a raw signature has, or null when the algorithm has no fixed length.</summary>
    internal static Int32? SignatureLength(String name) => name switch {
        "EdDSA-Ed25519" => 64,
        "EdDSA-Ed448"   => 114,
        "ML-DSA-44"     => 2420,
        "ML-DSA-65"     => 3309,
        "ML-DSA-87"     => 4627,
        _               => null
    };

    internal static CompositeResult Verify(String name, Byte[] message, Byte[] signature, Byte[] raw)
    {
        var p = Profiles[name];
        var label = Encoding.ASCII.GetBytes("COMPSIG-" + name);
        var digest = p.Traditional == "Ed448" ? Shake256.HashData(message, 64) : SHA512.HashData(message);
        Byte[] representative = [.. "CompositeAlgorithmSignatures2025"u8, ..label, 0, ..digest];
        ComponentStatus Check(String algorithm, Byte[] key, Byte[] sig, SignatureOptions options)
        {
            try
            {
                if (SignatureSuites.TryGet(algorithm) is not { } suite) return ComponentStatus.Unsupported;
                if (!suite.IsValidPublicKey(key)) return ComponentStatus.Invalid;
                return suite.Verify(representative, sig, key, options) ? ComponentStatus.Valid : ComponentStatus.Invalid;
            }
            catch (NotSupportedException) { return ComponentStatus.Unsupported; }
            catch (ArgumentException) { return ComponentStatus.Invalid; }
            catch (Exception) { return ComponentStatus.Error; }
        }

        var pq = ComponentStatus.NotEvaluated;
        var traditional = ComponentStatus.NotEvaluated;
        if (signature.Length > p.SignatureBytes && raw.Length == Profile(name)!.Value.Size)
        {
            pq = Check(p.PQ, raw[..p.KeyBytes], signature[..p.SignatureBytes], new(Context: label));
            var sig = signature[p.SignatureBytes..];
            var key = raw[p.KeyBytes..];
            traditional = p.Traditional switch {
                "Ed25519" when sig.Length != 64 => ComponentStatus.Invalid,
                "Ed448" when sig.Length != 114 => ComponentStatus.Invalid,
                "ECDSA-P384" when key[0] != 4 || ECCurveVerifier.TryDecodeDERSignature(sig) is null => ComponentStatus.Invalid,
                "ECDSA-P384" => Check(p.Traditional, key, sig, new(Encoding: SignatureEncoding.DER)),
                _ => Check(p.Traditional, key, sig, new())
            };
        }
        return new(name, Convert.ToHexString(label), Convert.ToHexString(digest), Convert.ToHexString(representative), pq, traditional);
    }
}
