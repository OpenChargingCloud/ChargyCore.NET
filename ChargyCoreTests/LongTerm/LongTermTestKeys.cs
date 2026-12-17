using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using Org.BouncyCastle.Asn1.X9;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Math;
using org.GraphDefined.Vanaheimr.Illias;
using org.GraphDefined.Vanaheimr.COSE;
using cloud.charging.open.chargy.Audit;
using cloud.charging.open.chargy.Crypto;
using cloud.charging.open.chargy.Formats.OCMF;

namespace cloud.charging.open.chargy.tests.LongTerm;

/// <summary>The public test keys of the ChargyCore.TS long-term tests, built from the same scalars and seeds.</summary>
internal sealed class TestKey
{
    public required COSEKey Cose { get; init; }
    public ECDsa? ECDsa { get; init; }
    public COSEKey Public => Cose.ToPublicCOSEKey();
    public String Id => EvidenceTimestamps.LongTermKeyId(Cose);
    public Byte[] PublicBytes => EvidenceCose.PublicKey(ECDsa ?? throw new InvalidOperationException("Not an ECDSA key"));
}

internal static class LongTermTestKeys
{
    /// <summary>ChargyCore.TS key(n): a P-384 ES384 key whose scalar is 48 bytes of n.</summary>
    public static TestKey Key(Byte n)
    {
        var d = Enumerable.Repeat(n, 48).ToArray();
        var curve = ECNamedCurveTable.GetByName("P-384");
        var domain = new ECDomainParameters(curve);
        var q = domain.G.Multiply(new BigInteger(1, d)).Normalize();
        var ecdsa = System.Security.Cryptography.ECDsa.Create(new ECParameters {
            Curve = System.Security.Cryptography.ECCurve.NamedCurves.nistP384, D = d,
            Q = new ECPoint { X = q.AffineXCoord.GetEncoded(), Y = q.AffineYCoord.GetEncoded() }
        });
        return new() { Cose = COSEKey.From(new ECPrivateKeyParameters(new BigInteger(1, d), domain), null, COSEAlgorithm.ES384), ECDsa = ecdsa };
    }

    /// <summary>ChargyCore.TS CoseKey.fromAkpSeed(ML-DSA-65, 32 bytes of n).</summary>
    public static TestKey MLDsa65(Byte n)
        => new() { Cose = COSEKey.From(Org.BouncyCastle.Crypto.Parameters.MLDsaPrivateKeyParameters.FromSeed(
                       Org.BouncyCastle.Crypto.Parameters.MLDsaParameters.ml_dsa_65, Enumerable.Repeat(n, 32).ToArray())) };

    /// <summary>ChargyCore.TS CoseKey.fromAkpSeed(ML-DSA-44-Ed25519, 64 bytes of n).</summary>
    public static TestKey Hybrid(Byte n)
        => new() { Cose = COSEKey.From(CompositeMLDsaPrivateKeyParameters.FromEncoding(CompositeMLDsaParameters.MLDsa44Ed25519,
                       Enumerable.Repeat(n, 64).ToArray())) };

    public static Int64 Year(Int32 y) => new DateTimeOffset(y, 1, 1, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    public static FileInfo Fixture(String path, String? name = null)
        => new(name ?? path.Split('/')[^1], AChargyTests.ReadBinaryFixture(path));

    /// <summary>The historical meter key policy fixture as direct bindings, as ReferenceTrust reads it.</summary>
    public static MeterTrustPolicy HistoricalKeyPolicy(out String meterKeyId)
    {
        var json = ChargyLib.ParseJSON(AChargyTests.ReadTextFixture("VerificationReport/historical.key-policy.json"));
        var bindings = json["bindings"]!.Cast<JObject>().Select(source => {
            var evidence = source["evidence"]!;
            var key = new AuthorizedMeterKey((String)source["key"]!["id"]!, (String)source["key"]!["idScheme"]!,
                (String)source["key"]!["canonicalId"]!, (String)source["key"]!["value"]!,
                source["key"]!["encodings"]!.Values<String>().ToArray()!, (String)source["key"]!["algorithm"]!);
            return new MeterKeyBinding((String)source["evseId"]!, (String)source["chargingStationId"]!, (String)source["meterId"]!,
                (String)source["meterSerialNumber"]!, key,
                new MeterKeyBindingEvidence(DateTimeOffset.FromUnixTimeMilliseconds((Int64)evidence["verifiedAt"]!),
                    DateTimeOffset.FromUnixTimeMilliseconds((Int64)evidence["validUntil"]!), MeterKeyAssociation.HistoricalAttestation,
                    (String)evidence["roamingNetworkId"]!, (String)evidence["roamingNetworkOperatorId"]!, (String)evidence["commitId"]!,
                    (UInt64)evidence["revision"]!, (String)evidence["treeRoot"]!, (String)evidence["keyStatementDigest"]!,
                    evidence["measurementTimes"]?.Values<Int64>().Select(DateTimeOffset.FromUnixTimeMilliseconds).ToArray()));
        }).ToArray();
        meterKeyId = bindings[0].Key.Id;
        return new MeterTrustPolicy(MeterKeyAssociation.HistoricalAttestation,
            DateTimeOffset.FromUnixTimeMilliseconds((Int64)json["evaluatedAt"]!), bindings);
    }

    /// <summary>
    /// ChargyCore.TS createWWCPPOIEvidenceVerifier pins the trust anchor, identity keys and witnesses only.
    /// The .NET verifier also pins the effective tree and checkpoint, so take them from its own trace.
    /// </summary>
    public static MeterTrustPolicy WWCPVerifier(String fixture, JObject local, Int32 requiredWitnesses, IReadOnlyList<CheckpointWitness> witnesses)
    {
        var data = AChargyTests.ReadBinaryFixture(fixture);
        var at = DateTimeOffset.Parse("2026-11-01T00:16:21Z");
        var pins = new PublicationPolicy((String)local["trustAnchor"]!, local["trustedIdentityKeyIds"]!.ToObject<String[]>()!,
                                         "", "", requiredWitnesses, witnesses);
        var tree = PublishedMeterEvidence.Evaluate(data, pins, at).Hashes["effectiveTree"];
        var checkpoint = PublishedMeterEvidence.Evaluate(data, pins with { EffectiveTree = tree }, at).Hashes["checkpoint"];
        pins = pins with { EffectiveTree = tree, CheckpointId = checkpoint };
        Assert.That(PublishedMeterEvidence.Evaluate(data, pins, at).Status, Is.EqualTo("verified"));
        return new MeterTrustPolicy(MeterKeyAssociation.HistoricalAttestation, at, Verifier: pins);
    }

    public static IReadOnlyList<CheckpointWitness> Witnesses(JObject policy)
        => JArray.Parse((String)policy["historical"]!["trustedWitnessesJSON"]!).Select(entry => {
            var key = entry["key"]!;
            return new CheckpointWitness((String)entry["witness"]!, (String)key["@id"]!, (String)key["key"]!,
                key["notBefore"]!.ToObject<DateTimeOffset>(), key["notAfter"]!.ToObject<DateTimeOffset>());
        }).ToArray();

    public static Byte[] Flip(Byte[] bytes)
    {
        var copy = bytes.ToArray();
        copy[^1] ^= 1;
        return copy;
    }

    /// <summary>Validate against a bundled long-term schema, as the TS tests use Ajv.</summary>
    public static Boolean Valid(Int32 version, JObject report)
    {
        var schema = LongTermSchemas.Schema(version);
        return LongTermSchemas.Matches(report, schema, schema);
    }
}
