using System.Security.Cryptography;
using System.Text;
using org.GraphDefined.Vanaheimr.Illias;

namespace cloud.charging.open.chargy.Audit;

/// <summary>Attached, tagged COSE Sign1 using ES384, protected content type, key thumbprint and empty external AAD.</summary>
public static class EvidenceCose
{
    internal const String ReportType = "application/vnd.openchargingcloud.chargy-verification-report+cbor";
    internal const String ManifestType = "application/vnd.openchargingcloud.evqi-evidence-manifest+cbor";

    /// <summary>Return the deterministic public COSE_Key without private material.</summary>
    public static Byte[] PublicKey(ECDsa signer)
    {
        var parameters = signer.ExportParameters(false);
        if (parameters.Curve.Oid.Value != "1.3.132.0.34") throw new ArgumentException("P-384 required");
        return [..Convert.FromHexString("A501020338222002215830"), ..parameters.Q.X!, 0x22, 0x58, 0x30, ..parameters.Q.Y!];
    }

    private static Byte[] Headers(Byte[] key, String type)
    {
        if (key.Length != 110 || !key.AsSpan(0,11).SequenceEqual(Convert.FromHexString("A501020338222002215830")) ||
            !key.AsSpan(59,3).SequenceEqual(Convert.FromHexString("225830")))
            throw new InvalidDataException("Invalid ES384 COSE key");
        Byte[] thumbprint = SHA256.HashData(new Byte[] { 0xA4, 1, 2 }.Concat(key.Skip(6)).ToArray());
        return [0xA3, 1, 0x38, 0x22, 3, 0x78, (Byte)type.Length, ..Encoding.ASCII.GetBytes(type), 4, 0x58, 32, ..thumbprint];
    }
    private static Byte[] Message(Byte[] headers, Byte[] payload)
        => CBORValue.FromArray([CBORValue.FromText("Signature1"),CBORValue.FromBytes(headers),CBORValue.FromBytes([]),
                               CBORValue.FromBytes(payload)]).ToByteArray(CBORWriterOptions.Canonical);

    private static Byte[] Envelope(Byte[] headers, Byte[] payload, Byte[] signature)
        => [0xD2, 0x84, 0x58, (Byte)headers.Length, ..headers, 0xA0,
            ..CBORValue.FromBytes(payload).ToByteArray(CBORWriterOptions.Canonical), 0x58, 96, ..signature];

    internal static Byte[] Sign(Byte[] payload, ECDsa signer, String type)
    {
        var headers = Headers(PublicKey(signer), type);
        return Envelope(headers, payload, signer.SignData(Message(headers, payload), HashAlgorithmName.SHA384,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
    }
    internal static Boolean Verify(Byte[] envelope, Byte[] payload, Byte[] key, String type)
    {
        if (envelope.Length < 96) return false;
        var signature = envelope[^96..];
        var headers = Headers(key, type);
        if (!Envelope(headers, payload, signature).SequenceEqual(envelope)) return false;
        using var verifier = ECDsa.Create(new ECParameters {
            Curve = System.Security.Cryptography.ECCurve.NamedCurves.nistP384,
            Q = new ECPoint { X = key[11..59], Y = key[62..] }
        });
        return verifier.VerifyData(Message(headers, payload), signature, HashAlgorithmName.SHA384,
                                   DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
    }

    /// <summary>Sign a freshly computed verification report.</summary>
    public static Byte[] SignReport(VerificationReport report, ECDsa signer)
        => report.IsFresh ? Sign(report.ToMcbor(), signer, ReportType) : throw new InvalidOperationException("Stored report");

    /// <summary>Verify the exact attached report against an independently supplied public COSE key.</summary>
    public static Boolean VerifyReport(VerificationReport report, Byte[] envelope, Byte[] publicKey)
        => Verify(envelope, report.ToMcbor(), publicKey, ReportType);
}
