using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

using Newtonsoft.Json.Linq;

using org.GraphDefined.Vanaheimr.DCC;

namespace cloud.charging.open.chargy.EV;

/// <summary>
/// A pinned public key of a calibration laboratory. Exactly one of the three
/// encodings is read, in this order: SPKI, PEM, raw.
/// </summary>
/// <param name="Algorithm">The signature algorithm the key is trusted for, e.g. "p256" or "mldsa44-ecdsa-p256-sha256".</param>
/// <param name="SpkiHex">The hex-encoded DER SubjectPublicKeyInfo.</param>
/// <param name="PublicKeyPem">A PEM "PUBLIC KEY" or "CERTIFICATE".</param>
/// <param name="RawPublicKeyHex">The hex-encoded raw public key.</param>
/// <param name="KeyId">An optional identification for messages.</param>
/// <param name="LaboratoryCode">
/// The laboratory the key is pinned for. A certificate that names another one is
/// not trusted. ChargyCore.TS 0.27.0 records this code, but does not check it.
/// </param>
public sealed record DCCTrustedKey(String   Algorithm,
                                   String?  SpkiHex           = null,
                                   String?  PublicKeyPem      = null,
                                   String?  RawPublicKeyHex   = null,
                                   String?  KeyId             = null,
                                   String?  LaboratoryCode    = null)
{

    /// <summary>The snapshot upstream archives and hashes.</summary>
    public JObject ToJSON()
    {
        var json = new JObject();
        if (KeyId           is not null) json["keyId"]           = KeyId;
        if (LaboratoryCode  is not null) json["laboratoryCode"]  = LaboratoryCode;
        json["algorithm"] = Algorithm;
        if (SpkiHex         is not null) json["spkiHex"]         = SpkiHex.Trim().ToLowerInvariant();
        if (PublicKeyPem    is not null) json["publicKeyPem"]    = PublicKeyPem;
        if (RawPublicKeyHex is not null) json["rawPublicKeyHex"] = RawPublicKeyHex.Trim().ToLowerInvariant();
        return json;
    }

    internal static DCCTrustedKey Parse(JObject json)
        => new(EVJSON.Str(json["algorithm"]) ?? throw new InvalidDataException("A trusted DCC key needs an algorithm."),
               EVJSON.Str(json["spkiHex"]), EVJSON.Str(json["publicKeyPem"]), EVJSON.Str(json["rawPublicKeyHex"]),
               EVJSON.Str(json["keyId"]),   EVJSON.Str(json["laboratoryCode"]));

}

/// <summary>A PTB Digital Calibration Certificate, as XML or as binary mCBOR-DCC.</summary>
/// <param name="Data">The bytes as received; dccHash is computed over exactly these.</param>
/// <param name="Name">An optional file name.</param>
public sealed record DCCDocument(Byte[] Data, String? Name = null)
{

    private const String McborHexPrefix = "mcbor-hex:";

    /// <summary>A certificate from text: XML, or "mcbor-hex:" followed by the hex-encoded mCBOR-DCC.</summary>
    public static DCCDocument FromText(String Text, String? Name = null)
    {
        if (Text.StartsWith(McborHexPrefix, StringComparison.Ordinal))
        {
            var hex = Text[McborHexPrefix.Length..].Trim();
            if (hex.Length >= 4 && hex.Length % 2 == 0 && hex.All(Char.IsAsciiHexDigit))
                return new(Convert.FromHexString(hex), Name);
        }
        return new(Encoding.UTF8.GetBytes(Text), Name);
    }

    /// <summary>The lowercase hex SHA-256 of the bytes as received.</summary>
    public String SHA256Hex => Convert.ToHexStringLower(SHA256.HashData(Data));

    /// <summary>Whether the bytes start like an mCBOR-DCC: CBOR tag 98 (COSE_Sign) or 55799 (self-described CBOR).</summary>
    internal Boolean HasMcborPrefix => Data is [0xd8, 0x62, ..] or [0xd9, 0xd9, 0xf7, ..];

    /// <summary>Whether the mCBOR-DCC is a COSE_Sign envelope, with or without the self-described CBOR tag.</summary>
    internal Boolean IsCoseSign     => Data is [0xd8, 0x62, ..] or [0xd9, 0xd9, 0xf7, 0xd8, 0x62, ..];

    /// <summary>The XML text without a byte order mark.</summary>
    internal String XmlText => Encoding.UTF8.GetString(Data).TrimStart('\uFEFF');

    internal JObject ToJSON()
    {
        var json = new JObject();
        if (Name is not null) json["name"] = Name;
        json["xml"] = HasMcborPrefix ? McborHexPrefix + Convert.ToHexStringLower(Data) : XmlText;
        return json;
    }

}

/// <summary>
/// What the caller trusts about Digital Calibration Certificates. Without
/// pinned keys nothing is ever trusted: a certificate can still be read and its
/// own signature checked, but its content stays unauthenticated (no TOFU).
/// </summary>
/// <param name="TrustedKeys">The pinned laboratory keys.</param>
/// <param name="Certificates">Certificates supplied with the record, beside inline "dccXml".</param>
/// <param name="SignaturePolicy">Which signatures a certificate needs.</param>
/// <param name="AllowFinalReleaseVersion">Whether the final schema version "3.4.0" is accepted beside its release candidate; true when null.</param>
/// <param name="MaxCalibrationAgeDays">An additional limit on the age of a calibration.</param>
/// <param name="RequireFirmwareMatch">Whether a certificate that names no firmware version is rejected.</param>
public sealed record DCCTrustPolicy(IReadOnlyList<DCCTrustedKey>  TrustedKeys,
                                    IReadOnlyList<DCCDocument>?   Certificates              = null,
                                    DCCSignaturePolicy?           SignaturePolicy           = null,
                                    Boolean?                      AllowFinalReleaseVersion  = null,
                                    Double?                       MaxCalibrationAgeDays     = null,
                                    Boolean?                      RequireFirmwareMatch      = null)
{

    /// <summary>No pinned keys: certificates are read, but never trusted. This is what applies when no policy is given.</summary>
    public static DCCTrustPolicy Empty     { get; } = new ([]);

    /// <summary>Do not look at Digital Calibration Certificates at all.</summary>
    public static DCCTrustPolicy Disabled  { get; } = new ([]);

    internal Boolean IsDisabled => ReferenceEquals(this, Disabled);

    /// <summary>This policy with the certificates found beside the record appended.</summary>
    internal DCCTrustPolicy With(IReadOnlyList<DCCDocument> companions)
        => companions.Count == 0 || IsDisabled ? this : this with { Certificates = [ .. Certificates ?? [], .. companions ] };

    /// <summary>The deterministic snapshot reports hash and evidence packages archive.</summary>
    public JObject ToJSON()
    {
        var json = new JObject { ["trustedKeys"] = new JArray(TrustedKeys.Select(key => key.ToJSON())) };
        if (SignaturePolicy          is { } policy)   json["signaturePolicy"]          = policy.ToString();
        if (AllowFinalReleaseVersion is { } final)    json["allowFinalReleaseVersion"] = final;
        if (MaxCalibrationAgeDays    is { } days)     json["maxCalibrationAgeDays"]    = days % 1 == 0 && Math.Abs(days) < 1e15 ? new JValue((Int64) days) : new JValue(days);
        if (RequireFirmwareMatch     is { } firmware) json["requireFirmwareMatch"]     = firmware;
        if (Certificates is { Count: > 0 })           json["certificates"]             = new JArray(Certificates.Select(item => item.ToJSON()));
        return json;
    }

    /// <summary>Read a snapshot. A policy with a member that is not known here is rejected, never applied in part.</summary>
    public static DCCTrustPolicy Parse(JObject json)
    {
        static Boolean Known(JProperty property) => property.Name switch {
            "trustedKeys"                                      => property.Value is JArray keys && keys.All(key => key is JObject),
            "certificates"                                     => property.Value is JArray items && items.All(item => item is JObject),
            "signaturePolicy"                                  => property.Value.Type == JTokenType.String,
            "allowFinalReleaseVersion" or "requireFirmwareMatch" => property.Value.Type == JTokenType.Boolean,
            "maxCalibrationAgeDays"                            => EVJSON.IsNumber(property.Value),
            _                                                  => false
        };
        if (json["trustedKeys"] is null || json.Properties().FirstOrDefault(property => !Known(property)) is not null)
            throw new InvalidDataException("Unsupported DCC trust policy.");
        return new(EVJSON.Objects(json["trustedKeys"]).Select(DCCTrustedKey.Parse).ToArray(),
               json["certificates"] is JArray certificates
                   ? certificates.OfType<JObject>().Select(item => DCCDocument.FromText(
                         EVJSON.Str(item["xml"]) ?? throw new InvalidDataException("A DCC needs its document."), EVJSON.Str(item["name"]))).ToArray()
                   : null,
               EVJSON.Str(json["signaturePolicy"]) is { } policy
                   ? Enum.TryParse<DCCSignaturePolicy>(policy, out var parsed) && parsed.ToString() == policy
                         ? parsed : throw new InvalidDataException("Unknown DCC signature policy.")
                   : null,
               EVJSON.Bool(json["allowFinalReleaseVersion"]),
               EVJSON.IsNumber(json["maxCalibrationAgeDays"]) ? json["maxCalibrationAgeDays"]!.Value<Double>() : null,
               EVJSON.Bool(json["requireFirmwareMatch"]));
    }

}

/// <summary>A pinned key, ready to verify with. Its algorithm is enforced by the caller.</summary>
internal sealed class ImportedDCCKey(DCCVerificationKey key, String algorithm, Byte[] spki, IDisposable owner) : IDisposable
{
    internal DCCVerificationKey Key { get; } = key;
    internal String Algorithm { get; } = algorithm;
    internal Byte[] SPKI { get; } = spki;
    /// <summary>The only laboratory this key is pinned for; null for any.</summary>
    internal String? LaboratoryCode { get; set; }
    public void Dispose() { Key.Dispose(); owner.Dispose(); }
}

/// <summary>
/// The signature algorithms by the names ChargyCore.TS uses, and the import of
/// public keys for them. A key never works for another algorithm than its own.
/// </summary>
internal static class DCCAlgorithms
{

    private const String ECPublicKey = "1.2.840.10045.2.1", RSAEncryption = "1.2.840.113549.1.1.1", NIST = "2.16.840.1.101.3.4.3.";

    private static readonly Dictionary<String, String> curves = new(StringComparer.Ordinal) {
        ["p256"] = "1.2.840.10045.3.1.7", ["p384"] = "1.3.132.0.34", ["p521"] = "1.3.132.0.35"
    };

    private static readonly String[] rsa = [ "rsa-sha256", "rsa-sha384", "rsa-sha512", "sha256-rsa-MGF1", "sha384-rsa-MGF1", "sha512-rsa-MGF1" ];

    private static readonly Dictionary<String, String> oids = OIDs();

    private static Dictionary<String, String> OIDs()
    {
        var map = new Dictionary<String, String>(StringComparer.Ordinal) {
            ["ed25519"] = "1.3.101.112", ["ed448"] = "1.3.101.113",
            ["ml-dsa-44"] = NIST+"17", ["ml-dsa-65"] = NIST+"18", ["ml-dsa-87"] = NIST+"19",
            ["hash-ml-dsa-44-with-sha512"] = NIST+"32", ["hash-ml-dsa-65-with-sha512"] = NIST+"33", ["hash-ml-dsa-87-with-sha512"] = NIST+"34"
        };
        String[] slh = [ "sha2-128s", "sha2-128f", "sha2-192s", "sha2-192f", "sha2-256s", "sha2-256f",
                         "shake-128s", "shake-128f", "shake-192s", "shake-192f", "shake-256s", "shake-256f" ];
        for (var i = 0; i < slh.Length; i++)
        {
            var hash = slh[i].StartsWith("shake", StringComparison.Ordinal) ? slh[i].Contains("128") ? "shake128" : "shake256"
                                                                            : slh[i].Contains("128") ? "sha256"   : "sha512";
            map["slh-dsa-"+slh[i]]                     = NIST+(20+i);
            map["hash-slh-dsa-"+slh[i]+"-with-"+hash]  = NIST+(35+i);
        }
        // draft-ietf-lamps-pq-composite-sigs, id-pkix arcs 37 to 54
        String[] composites = [
            "mldsa44-rsa2048-pss-sha256", "mldsa44-rsa2048-pkcs15-sha256", "mldsa44-ed25519-sha512", "mldsa44-ecdsa-p256-sha256",
            "mldsa65-rsa3072-pss-sha512", "mldsa65-rsa3072-pkcs15-sha512", "mldsa65-rsa4096-pss-sha512", "mldsa65-rsa4096-pkcs15-sha512",
            "mldsa65-ecdsa-p256-sha512", "mldsa65-ecdsa-p384-sha512", "mldsa65-ecdsa-brainpoolp256r1-sha512", "mldsa65-ed25519-sha512",
            "mldsa87-ecdsa-p384-sha512", "mldsa87-ecdsa-brainpoolp384r1-sha512", "mldsa87-ed448-shake256", "mldsa87-rsa3072-pss-sha512",
            "mldsa87-rsa4096-pss-sha512", "mldsa87-ecdsa-p521-sha512" ];
        for (var i = 0; i < composites.Length; i++) map[composites[i]] = "1.3.6.1.5.5.7.6."+(37+i);
        return map;
    }

    #region Names

    /// <summary>The name of an XMLDSig signature method.</summary>
    internal static String OfXml(String uri)
    {
        // Prehash algorithms have no signature method of their own in XMLDSig.
        if (uri.StartsWith("urn:oid:", StringComparison.Ordinal))
            return oids.FirstOrDefault(item => item.Value == uri[8..]).Key ?? uri;
        var name = uri[(uri.LastIndexOf('#')+1)..];
        return name switch {
            "ecdsa-sha256" => "p256", "ecdsa-sha384" => "p384", "ecdsa-sha512" => "p521",
            "eddsa-ed25519" => "ed25519", "eddsa-ed448" => "ed448", _ => name
        };
    }

    /// <summary>The name of a COSE algorithm. EdDSA does not say its curve; the length of the signature does.</summary>
    internal static String OfCose(String id, Int32 signatureLength)
        => id switch {
            "-7" => "p256", "-35" => "p384", "-36" => "p521", "-8" => signatureLength == 114 ? "ed448" : "ed25519",
            "-257" => "rsa-sha256", "-258" => "rsa-sha384", "-259" => "rsa-sha512",
            "-37" => "sha256-rsa-MGF1", "-38" => "sha384-rsa-MGF1", "-39" => "sha512-rsa-MGF1",
            "-48" => "ml-dsa-44", "-49" => "ml-dsa-65", "-50" => "ml-dsa-87", _ => id
        };

    #endregion

    #region Import

    internal static ImportedDCCKey Import(DCCTrustedKey key)
    {
        if (!curves.ContainsKey(key.Algorithm) && !rsa.Contains(key.Algorithm) && !oids.ContainsKey(key.Algorithm))
            throw new NotSupportedException($"Unsupported DCC signature algorithm '{key.Algorithm}'.");
        if (key.SpkiHex is { } spki)
            return ImportSPKI(key.Algorithm, Convert.FromHexString(spki.Trim()));
        if (key.PublicKeyPem is { } pem)
        {
            if (pem.TrimStart().StartsWith("-----BEGIN CERTIFICATE-----", StringComparison.Ordinal))
            {
                if (key.Algorithm.StartsWith("hash-ml-dsa-", StringComparison.Ordinal))
                    throw new CryptographicException("HashML-DSA requires a standalone public key (RFC 9881, section 8.3).");
                using var certificate = X509Certificate2.CreateFromPem(pem);
                return ImportSPKI(key.Algorithm, certificate.PublicKey.ExportSubjectPublicKeyInfo());
            }
            var field = PemEncoding.Find(pem);
            if (!pem.AsSpan()[field.Label].SequenceEqual("PUBLIC KEY"))
                throw new CryptographicException("Expected a PEM public key or certificate.");
            return ImportSPKI(key.Algorithm, Convert.FromBase64String(pem[field.Base64Data]));
        }
        if (key.RawPublicKeyHex is { } raw)
            return ImportSPKI(key.Algorithm, Encode(key.Algorithm, Convert.FromHexString(raw.Trim())));
        throw new ArgumentException($"Trusted key descriptor '{key.KeyId ?? key.Algorithm}' specifies neither spkiHex, publicKeyPem, nor rawPublicKeyHex.");
    }

    private static Byte[] Encode(String algorithm, Byte[] raw)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            using (writer.PushSequence())
            {
                if (curves.TryGetValue(algorithm, out var curve)) { writer.WriteObjectIdentifier(ECPublicKey); writer.WriteObjectIdentifier(curve); }
                else if (rsa.Contains(algorithm))                 { writer.WriteObjectIdentifier(RSAEncryption); writer.WriteNull(); }
                else                                                writer.WriteObjectIdentifier(oids[algorithm]);
            }
            writer.WriteBitString(raw);
        }
        return writer.Encode();
    }

    private static ImportedDCCKey ImportSPKI(String algorithm, Byte[] spki)
    {
        var info = new AsnReader(spki, AsnEncodingRules.DER).ReadSequence().ReadSequence();
        var oid  = info.ReadObjectIdentifier();
        var expected = curves.ContainsKey(algorithm) ? ECPublicKey : rsa.Contains(algorithm) ? RSAEncryption : oids[algorithm];
        if (oid != expected || (curves.TryGetValue(algorithm, out var curve) && info.ReadObjectIdentifier() != curve))
            throw new CryptographicException($"The public key is not a key for '{algorithm}'.");

        if (oid == ECPublicKey)
        {
            var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(spki, out _);
            return new(DCCVerificationKey.FromECDsa(key), algorithm, spki, key);
        }
        if (oid == RSAEncryption)
        {
            var key = RSA.Create();
            key.ImportSubjectPublicKeyInfo(spki, out _);
            return new(DCCVerificationKey.FromRSA(key), algorithm, spki, key);
        }
        if (algorithm.StartsWith("ed", StringComparison.Ordinal))
        {
            var key = DCCPortableEdDsa.ImportSubjectPublicKeyInfo(spki);
            return new(DCCVerificationKey.FromEdDsa(key), algorithm, spki, key);
        }
        if (algorithm.StartsWith("hash-ml-dsa-", StringComparison.Ordinal))
        {
            var key = DCCMLDsaKey.ImportHashSubjectPublicKeyInfo(spki);
            return new(DCCVerificationKey.FromHashMLDsa(key), algorithm, spki, key);
        }
        if (algorithm.StartsWith("hash-slh-dsa-", StringComparison.Ordinal))
        {
            var key = DCCSlhDsaKey.ImportHashSubjectPublicKeyInfo(spki);
            return new(DCCVerificationKey.FromHashSlhDsa(key), algorithm, spki, key);
        }
        if (algorithm.StartsWith("slh-dsa-", StringComparison.Ordinal))
        {
            var key = DCCSlhDsaKey.ImportSubjectPublicKeyInfo(spki);
            return new(DCCVerificationKey.FromSlhDsa(key), algorithm, spki, key);
        }
        if (algorithm.StartsWith("ml-dsa-", StringComparison.Ordinal))
        {
            var key = MLDsa.ImportSubjectPublicKeyInfo(spki);
            return new(DCCVerificationKey.FromMLDsa(key), algorithm, spki, key);
        }
        {
            var key = DCCCompositeKey.ImportSubjectPublicKeyInfo(spki);
            return new(DCCVerificationKey.FromCompositeMLDsa(key), algorithm, spki, key);
        }
    }

    #endregion

}
