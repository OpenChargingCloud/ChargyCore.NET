using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Digests;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;
using Org.BouncyCastle.Asn1.X9;
using cloud.charging.open.chargy.Crypto;
using org.GraphDefined.Vanaheimr.COSE;

namespace cloud.charging.open.chargy.Audit;

/// <summary>A verified RFC 3161 time-stamp token.</summary>
/// <param name="IssuedAt">The token's genTime, in UTC Unix milliseconds.</param>
/// <param name="UncertaintyMs">Signed accuracy, rounded outward to whole milliseconds.</param>
/// <param name="Hash">The messageImprint digest: SHA-384 or SHA-512.</param>
/// <param name="Algorithm">The CMS signature: RSASSA-PKCS1-v1_5-SHA256 or ECDSA-secp256r1-SHA256.</param>
/// <param name="Serial">Hexadecimal serial number of the token.</param>
/// <param name="PolicyOid">The TSA policy OID the token names, as the caller required it.</param>
public sealed record RFC3161Timestamp(Int64 IssuedAt, Int64 UncertaintyMs, String Hash, String Algorithm, String Serial, String PolicyOid);

/// <summary>
/// Closed DER profile. The application authenticates an exact TSA leaf out of band.
/// Never choose a key from the untrusted certificates carried inside SignedData.
/// </summary>
public static class RFC3161
{
    private const String TST = "1.2.840.113549.1.9.16.1.4";
    private const String SHA2 = "2.16.840.1.101.3.4.2.";
    private const String RSA = "1.2.840.113549.1.1.";
    private const Int32 MaxToken = 65536;

    private static void Require(Boolean ok)
    {
        if (!ok) throw new InvalidDataException("Invalid or unsupported RFC 3161 evidence");
    }

    private static String Hex(ReadOnlySpan<Byte> bytes) => Convert.ToHexStringLower(bytes);

    private sealed class Reader(Byte[] data)
    {
        private Int32 offset;
        internal Int32? Tag => offset < data.Length ? data[offset] : null;
        internal void Done() => Require(offset == data.Length);
        internal Byte[] Take(Int32 tag, Boolean full = false)
        {
            var start = offset;
            Byte element;
            Int32 valueStart, valueLength, next;
            try { (element, valueStart, valueLength, next) = ASN1DER.ReadElement(data, start); }
            catch (FormatException) { throw new InvalidDataException("Invalid or unsupported RFC 3161 evidence"); }
            Require(element == tag);
            offset = next;
            return full ? data[start..next] : data[valueStart..(valueStart + valueLength)];
        }
        internal Reader Group(Int32 tag = 48) => new(Take(tag));
        internal Reader Only(Int32 tag = 48)
        {
            var inner = Group(tag);
            Done();
            return inner;
        }
        internal String OID()
        {
            try { return ASN1DER.DecodeOID(Take(6)); }
            catch (FormatException) { throw new InvalidDataException("Invalid or unsupported RFC 3161 evidence"); }
        }
        internal Int64 Integer(Int32 tag = 2)
        {
            var bytes = Take(tag);
            var first = bytes.Length > 0 ? bytes[0] : 255;
            Require(bytes.Length <= 6 && first < 128 && (bytes.Length == 1 || first > 0 || bytes[1] >= 128));
            return bytes.Aggregate(0L, (n, b) => 256 * n + b);
        }
        internal String Algorithm()
        {
            var seq = Group();
            var oid = seq.OID();
            if (seq.Tag == 5) Require(seq.Take(5).Length == 0);
            seq.Done();
            return oid;
        }
    }

    private static (Int64 Ms, Int64 Extra) Timestamp(Reader r, Boolean utc = false)
    {
        String text;
        try { text = new UTF8Encoding(false, true).GetString(r.Take(utc ? 23 : 24)); }
        catch (DecoderFallbackException) { throw new InvalidDataException("Invalid TSA time"); }
        if (utc) text = (Int32.TryParse(text.AsSpan(0, Math.Min(2, text.Length)), NumberStyles.None, CultureInfo.InvariantCulture, out var yy) && yy >= 50 ? "19" : "20") + text;
        var match = Regex.Match(text, @"\A(\d{4})(\d\d)(\d\d)(\d\d)(\d\d)(\d\d)(?:\.(\d{0,8}[1-9]))?Z\z", RegexOptions.CultureInvariant);
        if (!match.Success || (utc && match.Groups[7].Success)) throw new InvalidDataException("Invalid TSA time");
        var fraction = (match.Groups[7].Success ? match.Groups[7].Value : "").PadRight(9, '0');
        var formatted = $"{match.Groups[1].Value}-{match.Groups[2].Value}-{match.Groups[3].Value}T{match.Groups[4].Value}:{match.Groups[5].Value}:{match.Groups[6].Value}.{fraction[..3]}Z";
        Require(DateTimeOffset.TryParseExact(formatted, "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture,
                                             DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed));
        return (parsed.ToUnixTimeMilliseconds(), Int64.Parse(fraction[3..], CultureInfo.InvariantCulture));
    }

    private sealed record Leaf(Byte[] Issuer, Byte[] Serial, Byte[] Subject, Byte[] Spki, Int64 From, Int64 Until);

    private static Leaf ParseLeaf(Byte[] der)
    {
        Require(der is not null && der.Length <= MaxToken);
        var cert = new Reader(der!).Only();
        var tbs = cert.Group();
        cert.Take(48);
        cert.Take(3);
        cert.Done();
        var version = tbs.Group(160);
        Require(version.Integer() == 2);
        version.Done();
        var serial = tbs.Take(2);
        tbs.Take(48);
        var issuer = tbs.Take(48);
        var validity = tbs.Group();
        var from = Timestamp(validity, validity.Tag == 23).Ms;
        var until = Timestamp(validity, validity.Tag == 23).Ms;
        validity.Done();
        var subject = tbs.Take(48);
        var spki = tbs.Take(48, true);
        var extensions = tbs.Only(163).Only();
        var seen = new HashSet<String>(StringComparer.Ordinal);
        while (extensions.Tag is not null)
        {
            var ext = extensions.Group();
            var oid = ext.OID();
            Require(seen.Add(oid));
            var critical = ext.Tag == 1;
            if (critical) Require(Hex(ext.Take(1)) == "ff");
            var content = ext.Take(4);
            ext.Done();
            if (oid == "2.5.29.37")
            {
                var eku = new Reader(content).Only();
                Require(critical && eku.OID() == "1.3.6.1.5.5.7.3.8");
                eku.Done();
            }
            else if (oid == "2.5.29.15")
            {
                var bits = new Reader(content).Take(3);
                Require(((bits.Length > 1 ? bits[1] : 0) & 0xc0) != 0);
            }
            else if (oid == "2.5.29.19") new Reader(content).Only().Done();
            else Require(!critical);
        }
        Require(seen.Contains("2.5.29.37"));
        return new(issuer, serial, subject, spki, from, until);
    }

    /// <summary>The subjectPublicKey bits of an authorized TSA leaf: an RSA key or an uncompressed P-256 point.</summary>
    public static Byte[] TSAPublicKey(Byte[] certificate)
    {
        var spki = new Reader(ParseLeaf(certificate).Spki).Only();
        spki.Take(48);
        var bits = spki.Take(3);
        spki.Done();
        Require(bits.Length > 1 && bits[0] == 0 && (bits[1] == 48 || (bits[1] == 4 && bits.Length == 66)));
        return bits[1..];
    }

    /// <summary>
    /// The public key of a pinned TSA leaf as a COSE key without an algorithm, to recognize the same key as
    /// another signer. RSA and P-256 keys only.
    /// </summary>
    public static COSEKey TSACoseKey(Byte[] certificate)
    {
        var spki = new Reader(ParseLeaf(certificate).Spki).Only();
        var algorithm = spki.Group();
        var oid = algorithm.OID();
        if (oid == RSA + "1") Require(algorithm.Take(5).Length == 0);
        else Require(oid == "1.2.840.10045.2.1" && algorithm.OID() == "1.2.840.10045.3.1.7");
        algorithm.Done();
        var bits = spki.Take(3);
        spki.Done();
        Require(bits.Length > 0 && bits[0] == 0);
        if (oid != RSA + "1")
        {
            Require(bits.Length == 66 && bits[1] == 4);
            return new COSEKey(COSEKeyType.EC2, COSECurve.P256, X: bits[2..34], Y: bits[34..]);
        }
        var rsaKey = new Reader(bits[1..]).Only();
        static Byte[] Magnitude(Byte[] value)
        {
            var start = 0;
            while (start < value.Length - 1 && value[start] == 0) start++;
            return value[start..];
        }
        var n = Magnitude(rsaKey.Take(2));
        var e = Magnitude(rsaKey.Take(2));
        rsaKey.Done();
        return new COSEKey(COSEKeyType.RSA, N: n, E: e);
    }

    /// <summary>SHA-256 of the SubjectPublicKeyInfo of an authorized TSA leaf.</summary>
    public static String KeyId(Byte[] certificate) => Convert.ToHexStringLower(SHA256.HashData(ParseLeaf(certificate).Spki));

    /// <summary>A TimeStampReq without nonce and with certReq, for SHA-384 or SHA-512.</summary>
    public static Byte[] CreateRequest(Byte[] data, String hash = "SHA-384")
    {
        Require(hash is "SHA-384" or "SHA-512");
        var imprint = EvidenceTimestamps.HashFunction(hash)(data);
        var algorithm = Convert.FromHexString("300d06096086480165030402" + (hash == "SHA-384" ? "02" : "03") + "0500");
        // All lengths in this fixed TimeStampReq profile fit in one DER length octet.
        return [48, (Byte)(imprint.Length + 25), 2, 1, 1, 48, (Byte)(imprint.Length + 17), ..algorithm, 4, (Byte)imprint.Length,
                ..imprint, 1, 1, 255];
    }

    private static Int64 Accuracy(Reader r)
    {
        var micros = 0L;
        if (r.Tag is null) throw new InvalidDataException("Missing TSA accuracy");
        if (r.Tag == 2) micros = checked(r.Integer() * 1_000_000);
        foreach (var tag in new[] { 128, 129 })
        {
            if (r.Tag != tag) continue;
            var part = r.Integer(tag);
            Require(part is > 0 and < 1000);
            micros += part * (tag == 128 ? 1000 : 1);
        }
        r.Done();
        Require(micros <= 86_400_000_000);
        return micros;
    }

    private static RFC3161Timestamp ParseInfo(Byte[] raw, Byte[] data, Leaf cert, String policyOid)
    {
        var info = new Reader(raw).Only();
        Require(info.Integer() == 1 && info.OID() == policyOid);
        var imprint = info.Group();
        var oid = imprint.Algorithm();
        Require(oid == SHA2 + "2" || oid == SHA2 + "3");
        var hash = oid == SHA2 + "2" ? "SHA-384" : "SHA-512";
        Require(imprint.Take(4).AsSpan().SequenceEqual(EvidenceTimestamps.HashFunction(hash)(data)));
        imprint.Done();
        var serial = Hex(info.Take(2));
        Require(Regex.IsMatch(serial, "^(?:00[89a-f]|[0-7][0-9a-f])") && !Regex.IsMatch(serial, "^00(?:[0-7]|$)") && serial.Length <= 42);
        var (issuedAt, extra) = Timestamp(info);
        var uncertaintyMs = (Int64)Math.Ceiling((Accuracy(info.Group()) * 1000m + extra) / 1_000_000m);
        Require(PolicyTimeline.Instant(issuedAt - uncertaintyMs) && PolicyTimeline.Instant(issuedAt + uncertaintyMs) &&
                issuedAt - uncertaintyMs >= cert.From && issuedAt + uncertaintyMs <= cert.Until);
        if (info.Tag == 1) Require(Hex(info.Take(1)) == "ff");
        if (info.Tag == 160)
        {
            var name = info.Group(160).Only(164);
            Require(name.Take(48).AsSpan().SequenceEqual(cert.Subject));
            name.Done();
        }
        info.Done();
        return new(issuedAt, uncertaintyMs, hash, "", serial, policyOid);
    }

    private static void CheckAttributes(Byte[] raw, Byte[] payload, Byte[] certificate)
    {
        var attrs = new Reader(raw).Only(160);
        const String prefix = "1.2.840.113549.1.9.";
        const String ess = prefix + "16.2.47";
        var seen = new HashSet<String>(StringComparer.Ordinal);
        var previous = "";
        while (attrs.Tag is not null)
        {
            var encoded = attrs.Take(48, true);
            var hex = Hex(encoded);
            Require(String.CompareOrdinal(previous, hex) < 0);
            previous = hex;
            var attr = new Reader(encoded).Only();
            var name = attr.OID();
            Require(seen.Add(name));
            var value = attr.Only(49);
            if (name == prefix + "3") Require(value.OID() == TST);
            else if (name == prefix + "4") Require(value.Take(4).AsSpan().SequenceEqual(SHA256.HashData(payload)));
            else if (name == prefix + "5") Timestamp(value, value.Tag == 23);
            else if (name == ess)
            {
                var id = value.Only().Only().Only();
                Require(id.Take(4).AsSpan().SequenceEqual(SHA256.HashData(certificate)));
                id.Done();
            }
            else throw new InvalidDataException("Unsupported TSA signed attribute");
            value.Done();
        }
        Require(seen.Contains(prefix + "3") && seen.Contains(prefix + "4") && seen.Contains(ess));
    }

    private static String VerifyCMS(Byte[] spki, Byte[] attrs, Byte[] signature, String oid)
    {
        var data = attrs.ToArray();
        data[0] = 49; // CMS signs the universal SET OF encoding of SignedAttributes.
        AsymmetricKeyParameter key;
        try { key = PublicKeyFactory.CreateKey(spki); }
        catch (Exception) { throw new InvalidDataException("Invalid or unsupported RFC 3161 evidence"); }
        if (oid == RSA + "1" || oid == RSA + "11")
        {
            Require(key is RsaKeyParameters { IsPrivate: false } rsa && rsa.Modulus.BitLength >= 2048);
            var signer = new RsaDigestSigner(new Sha256Digest());
            signer.Init(false, key);
            signer.BlockUpdate(data, 0, data.Length);
            Require(signer.VerifySignature(signature));
            return "RSASSA-PKCS1-v1_5-SHA256";
        }
        Require(oid == "1.2.840.10045.4.3.2");
        DERECDSASignature parsed;
        try { parsed = ASN1DER.DecodeECDSASignature(signature); }
        catch (FormatException) { throw new InvalidDataException("Invalid or unsupported RFC 3161 evidence"); }
        Require(parsed.R.BitLength <= 256 && parsed.S.BitLength <= 256);
        Require(key is ECPublicKeyParameters ec && ec.Parameters.Curve.Equals(ECNamedCurveTable.GetByName("P-256").Curve) &&
                ec.Parameters.G.Equals(ECNamedCurveTable.GetByName("P-256").G));
        var verifier = new ECDsaSigner();
        verifier.Init(false, key);
        Require(verifier.VerifySignature(SHA256.HashData(data), parsed.R, parsed.S));
        return "ECDSA-secp256r1-SHA256";
    }

    /// <summary>Offline, single-signer TimeStampResp or ContentInfo, with an independently authorized TSA certificate.</summary>
    public static RFC3161Timestamp VerifyToken(Byte[] token, Byte[] data, Byte[] certificate, String policyOid)
    {
        Require(token is not null && token.Length <= MaxToken);
        var cert = ParseLeaf(certificate);
        var cms = new Reader(token!).Only();
        if (cms.Tag == 48)
        {
            var status = cms.Group();
            Require(status.Integer() == 0);
            status.Done();
            cms = cms.Only();
        }
        Require(cms.OID() == "1.2.840.113549.1.7.2");
        var signed = cms.Only(160).Only();
        Require(signed.Integer() == 3);
        var algs = signed.Group(49);
        Require(algs.Algorithm() == SHA2 + "1");
        algs.Done();
        var content = signed.Group();
        Require(content.OID() == TST);
        var wrapped = content.Only(160);
        var payload = wrapped.Take(4);
        wrapped.Done();
        var info = ParseInfo(payload, data, cert, policyOid);
        if (signed.Tag == 160)
        {
            var carried = signed.Group(160);
            Require(carried.Take(48, true).AsSpan().SequenceEqual(certificate));
            carried.Done();
        }
        var signer = signed.Only(49).Only();
        Require(signer.Integer() == 1);
        var sid = signer.Group();
        Require(sid.Take(48).AsSpan().SequenceEqual(cert.Issuer) && sid.Take(2).AsSpan().SequenceEqual(cert.Serial));
        sid.Done();
        Require(signer.Algorithm() == SHA2 + "1");
        var attrs = signer.Take(160, true);
        CheckAttributes(attrs, payload, certificate);
        var oid = signer.Algorithm();
        var signature = signer.Take(4);
        signer.Done();
        return info with { Algorithm = VerifyCMS(cert.Spki, attrs, signature, oid) };
    }
}
