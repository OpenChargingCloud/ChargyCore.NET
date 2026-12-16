using cloud.charging.open.chargy.Audit;
using static cloud.charging.open.chargy.tests.LongTerm.LongTermTestKeys;

namespace cloud.charging.open.chargy.tests.LongTerm;

/// <summary>Port of ChargyCore.TS tests/LongTermVerification.tests.ts.</summary>
[TestFixture]
public class LongTermVerificationTests
{
    private static readonly TestKey Producer = Key(3), Clock = Key(4), Auditor = Key(5);
    private static readonly TestKey PQ = MLDsa65(6);
    private static readonly MeterTrustPolicy MeterTrust = HistoricalKeyPolicy(out MeterId);
    private static readonly String MeterId;
    private static readonly FileInfo File = Fixture("POISession/historical-session.chargy");

    private static readonly LongTermPolicy Policy = new("test-policy", 1,
        new[] { "ES384", "SHA-384", "SHA-512", "ML-DSA-65", "ECDSA-secp256r1-SHA256" }.Select(algorithm =>
            new AlgorithmHistory(algorithm, Year(2020), algorithm == "ES384" ? Year(2030) : null, algorithm == "ES384" ? Year(2035) : null)).ToArray(),
        new[] { Producer, Auditor, Clock, PQ }.Select(k => k.Id).Append(MeterId)
            .Select(id => new KeyHistory(id, Year(2020), Year(2060), null, Year(2050))).ToArray());

    private static LongTermVerificationOptions Options => new(Producer.PublicBytes, Year(2045), Policy, [Clock.Public, PQ.Public]) {
        ReportKey = Auditor.PublicBytes, MeterTrust = MeterTrust
    };

    private static Byte[]? vep, initial, renewed;

    private static Byte[] Stamp(Byte[] bytes, Int32 y, TestKey? signer = null, String hash = "SHA-384")
        => EvidenceTimestamps.SignRequest(EvidenceTimestamps.CreateRequest(bytes, hash), Year(y), (signer ?? Clock).Cose);

    [OneTimeSetUp]
    public async Task Setup()
    {
        vep = await VerificationEvidencePackage.CreateCore([File], ValidationRules.Default,
            DateTimeOffset.FromUnixTimeMilliseconds(Year(2025)), Producer.ECDsa!, Auditor.ECDsa, null, MeterTrust);
        initial = EvidenceTimestamps.Append(vep, Stamp(vep, 2027));
        renewed = EvidenceTimestamps.Append(initial, Stamp(initial, 2031, PQ, "SHA-512"));
    }

    private static Task<LongTermVerificationReport> Verify(Byte[] bytes, LongTermVerificationOptions? options = null)
        => LongTermVerification.Verify(bytes, options ?? Options);

    [Test]
    public async Task NeverTreatsReportCreationTimeOrHistoricAssociationAsProofOfExistence()
    {
        var report = (await Verify(vep!)).ToJSON();
        Assert.That(report["firstProvenAt"]!.Type, Is.EqualTo(Newtonsoft.Json.Linq.JTokenType.Null));
        Assert.That((String?)report["preservation"], Is.EqualTo("unproven"));
        Assert.That((Boolean)report["reproduced"]!, Is.True);
        Assert.That(report["manifest"]!["atProof"]!.Type, Is.EqualTo(Newtonsoft.Json.Linq.JTokenType.Null));
    }

    [Test]
    public async Task DistinguishesDeprecationRejectionAndTimelyRenewalWithoutRewritingTheSignedPackage()
    {
        Assert.That((await Verify(initial!, Options with { EvaluatedAt = Year(2030) })).Preservation, Is.EqualTo("renewalRequired"));
        Assert.That((await Verify(initial!)).Preservation, Is.EqualTo("broken"));
        Assert.That(TimeRoundsOriginal(renewed!), Is.EqualTo(vep));
        var report = await Verify(renewed!);
        var json = report.ToJSON();
        Assert.That(Valid(1, json), Is.True);
        // The bundled schema is closed: an archived report cannot carry extra or mistyped fields.
        var extra = report.ToJSON();
        extra["unexpected"] = 1;
        Assert.That(Valid(1, extra), Is.False);
        Assert.Catch(() => LongTermVerificationReport.FromJSON(extra));
        var mistyped = report.ToJSON();
        mistyped["preservation"] = "fine";
        Assert.That(Valid(1, mistyped), Is.False);
        Assert.That(report.Serialize(), Is.EqualTo((await Verify(renewed!)).Serialize()));
        Assert.That(report.FirstProvenAt, Is.EqualTo(Year(2027)));
        Assert.That(report.Preservation, Is.EqualTo("preserved"));
        Assert.That((Boolean)json["reproduced"]!, Is.True, json.ToString());
        Assert.That((String?)json["manifest"]!["atProof"]!["algorithm"], Is.EqualTo("acceptable"));
        Assert.That((String?)json["manifest"]!["atEvaluation"]!["algorithm"], Is.EqualTo("forbidden"));
        Assert.That((String?)json["timestamps"]![0]!["algorithm"], Is.EqualTo("ES384"));
        Assert.That((String?)json["timestamps"]![1]!["algorithm"], Is.EqualTo("ML-DSA-65"));
        Assert.That((String?)json["timestamps"]![1]!["hash"], Is.EqualTo("SHA-512"));
        var measurement = json["measurements"]![0]!;
        Assert.That((String?)measurement["atMeasurement"]!["algorithm"], Is.EqualTo("acceptable"));
        Assert.That((String?)measurement["atMeasurement"]!["key"], Is.EqualTo("valid"));
        Assert.That((String?)measurement["authorization"], Is.EqualTo("verified"));
        Assert.That((String?)measurement["atProof"]!["key"], Is.EqualTo("valid"));
        var signature = LongTermVerification.SignReport(report, Auditor.Cose);
        Assert.That(LongTermVerification.VerifyReport(signature, report, Auditor.Public), Is.True);
        Assert.That(LongTermVerification.VerifyReport(signature, report, Producer.Public), Is.False);
        json["evaluatedAt"] = Year(2046);
        Assert.That(LongTermVerification.VerifyReport(signature, LongTermVerificationReport.FromJSON(json), Auditor.Public), Is.False);
        Assert.Throws<InvalidOperationException>(() => LongTermVerification.SignReport(LongTermVerificationReport.FromJSON(report.ToJSON()), Auditor.Cose));
        await Assert.ThrowsAsync<InvalidDataException>(() => Verify(initial!, Options with { ExpectedArchiveSha512 = report.ArchiveSha512 }));
    }

    private static Byte[] TimeRoundsOriginal(Byte[] bytes) => TimeRounds.ExtractOriginalEvidencePackage(bytes);

    [Test]
    public async Task ALateRenewalCannotRepairAnExpiredProofOrARetroactiveRevocation()
    {
        var late = EvidenceTimestamps.Append(initial!, Stamp(initial!, 2035, PQ));
        Assert.That((await Verify(late)).Preservation, Is.EqualTo("broken"));
        var revoked = Policy with { Keys = Policy.Keys.Select(k => k.KeyId == Clock.Id ? k with { RevokedFrom = Year(2031) } : k).ToArray() };
        Assert.That((await Verify(renewed!, Options with { Policy = revoked })).FirstProvenAt, Is.Null);
    }

    [Test]
    public async Task RejectsForeignAuthoritiesAProducerActingAsItsOwnClockFutureAndNonIncreasingTime()
    {
        await Assert.CatchAsync(() => Verify(initial!, Options with { TimeAuthorities = [] }));
        await Assert.CatchAsync(() => Verify(initial!, Options with { EvaluatedAt = Year(2026) }));
        var self = EvidenceTimestamps.Append(vep!, Stamp(vep!, 2027, Producer));
        await Assert.CatchAsync(() => Verify(self, Options with { TimeAuthorities = [Producer.Public] }));
        Assert.Catch(() => EvidenceTimestamps.Append(initial!, Stamp(initial!, 2027)));
    }

    [Test]
    public async Task RejectsSubstitutionsReorderedEvidenceOpaqueExtraEntriesAndDamagedCOSESignatures()
    {
        var changed = await VerificationEvidencePackage.CreateCore([File], ValidationRules.Default, null, Producer.ECDsa!, Auditor.ECDsa);
        Assert.Catch(() => EvidenceTimestamps.Append(changed, Stamp(vep!, 2027)));
        foreach (var path in new[] { "timestamps/0001.cose", "timestamps/0002.cose", "evidence.vep", "extra.bin" })
        {
            var entries = new Dictionary<String, Byte[]>(EvidenceArchive.Read(renewed!));
            entries[path] = Flip(entries.TryGetValue(path, out var bytes) ? bytes : new Byte[1]);
            await Assert.CatchAsync(() => Verify(EvidenceArchive.Write(entries)), path);
        }
        var reordered = new Dictionary<String, Byte[]>(EvidenceArchive.Read(renewed!));
        reordered["timestamps/0001.cose"] = reordered["timestamps/0002.cose"];
        await Assert.CatchAsync(() => Verify(EvidenceArchive.Write(reordered)));
        var first = new Dictionary<String, Byte[]>(EvidenceArchive.Read(initial!));
        first["timestamps/0001.cose"] = Flip(first["timestamps/0001.cose"]);
        var error = await Assert.CatchAsync(() => Verify(EvidenceArchive.Write(first)));
        Assert.That(error!.Message, Does.Contain("signature"));
        var plain = await Audit.VerificationReport.Create([new FileInfo("renamed.zip", renewed!)], ValidationRules.Default);
        Assert.That(plain.ToJSON()["sessions"]!, Is.Empty);
    }

    [Test]
    public async Task DistinguishesRevocationBeforeMeasurementBetweenMeasurementAndProofAndAfterProof()
    {
        var measured = DateTimeOffset.Parse("2026-06-01T10:00:00Z").ToUnixTimeMilliseconds();
        foreach (var (revokedFrom, status) in new[] { (measured, "rejected"), (Year(2027), "unproven"), (Year(2027) + 1, "supported") })
        {
            var keys = Policy.Keys.Select(k => k.KeyId == MeterId ? k with { RevokedFrom = revokedFrom } : k).ToArray();
            var result = (await Verify(renewed!, Options with { Policy = Policy with { Keys = keys } })).ToJSON();
            Assert.That((String?)result["measurements"]![0]!["historicalStatus"], Is.EqualTo(status), revokedFrom.ToString());
            Assert.That((String?)result["measurements"]![0]!["atEvaluation"]!["key"], Is.EqualTo("revoked"));
        }
        var backdated = EvidenceTimestamps.Append(vep!, Stamp(vep!, 2025, PQ));
        Assert.That((String?)(await Verify(backdated)).ToJSON()["measurements"]![0]!["historicalStatus"], Is.EqualTo("chronologyConflict"));
    }

    [Test]
    public async Task TreatsMissingOrStaleAuthorityHistoryAndHashPolicyGapsAsUnproven()
    {
        var id = PQ.Id;
        async Task<String> Check(LongTermPolicy rules) => (await Verify(renewed!, Options with { Policy = rules })).Preservation;
        Assert.That(await Check(Policy with { Keys = Policy.Keys.Where(k => k.KeyId != id).ToArray() }), Is.EqualTo("unproven"));
        Assert.That(await Check(Policy with { Keys = Policy.Keys.Select(k => k.KeyId == id ? k with { CheckedThrough = Year(2045) - 1 } : k).ToArray() }),
                    Is.EqualTo("unproven"));
        Assert.That(await Check(Policy with { Algorithms = Policy.Algorithms.Where(a => a.Algorithm != "SHA-512").ToArray() }), Is.EqualTo("unproven"));
        Assert.That(await Check(Policy with { Algorithms = Policy.Algorithms.Select(a => a.Algorithm == "SHA-384" ? a with { ForbiddenFrom = Year(2031) } : a).ToArray() }),
                    Is.EqualTo("broken"));
        Assert.That(await Check(Policy with { Keys = Policy.Keys.Select(k => k.KeyId == id ? k with { ValidUntil = Year(2045) } : k).ToArray() }),
                    Is.EqualTo("broken"));
        Assert.That(await Check(Policy with { Keys = Policy.Keys.Select(k => k.KeyId == id ? k with { ValidFrom = Year(2032) } : k).ToArray() }),
                    Is.EqualTo("broken"));
        await Assert.CatchAsync(() => Check(Policy with { Version = 0 }));
        await Assert.CatchAsync(() => Check(Policy with { Keys = [.. Policy.Keys, .. Policy.Keys] }));
        await Assert.CatchAsync(() => Check(Policy with { Algorithms = [.. Policy.Algorithms, .. Policy.Algorithms] }));
    }

    [Test]
    public async Task SupportsHybridRenewalAndKeepsPreservationIndependentOfReplayAndMeterAuthorization()
    {
        var hybrid = Hybrid(7);
        var bytes = EvidenceTimestamps.Append(initial!, Stamp(initial!, 2031, hybrid, "SHA-512"));
        var result = (await Verify(bytes, new LongTermVerificationOptions(Producer.PublicBytes, Year(2045), Policy with {
            Algorithms = [.. Policy.Algorithms, new AlgorithmHistory("ML-DSA-44-Ed25519", 0, null, null)],
            Keys = [.. Policy.Keys, new KeyHistory(hybrid.Id, 0, Year(2050), null, Year(2045))]
        }, [Clock.Public, hybrid.Public]) { ReportKey = Auditor.PublicBytes })).ToJSON();
        Assert.That((String?)result["preservation"], Is.EqualTo("preserved"));
        Assert.That((Boolean)result["reproduced"]!, Is.False);
        Assert.That((Boolean)result["policyMatches"]!, Is.False);
        Assert.That(result["measurements"]!.All(m => (String?)m["historicalStatus"] != "supported"), Is.True);
    }

    [Test]
    public async Task RefusesUnsignedPackagesAndInvalidLimitsAndReportsUnsupportedReadingsSeparately()
    {
        var unsigned = await Assert.CatchAsync(() => Verify(vep!, Options with { ManifestKey = null! }));
        Assert.That(unsigned!.Message, Does.Contain("manifest"));
        await Assert.CatchAsync(() => Verify(renewed!, Options with { EvaluatedAt = -1 }));
        Assert.Catch(() => EvidenceTimestamps.SignRequest(EvidenceTimestamps.CreateRequest(vep!), -1, Clock.Cose));
        Assert.Catch(() => EvidenceTimestamps.Append(vep!, new Byte[65537]));
        Assert.Catch(() => EvidenceTimestamps.CreateRequest(EvidenceArchive.Write(new Dictionary<String, Byte[]> { ["extra.bin"] = vep! })));
        var bytes = await VerificationEvidencePackage.CreateCore([Fixture("chargeIT/chargeIT-Testdata-02.chargy", "test.chargy")],
            ValidationRules.Default, null, Producer.ECDsa!, null);
        var checked_ = (await Verify(bytes, Options with { ReportKey = null })).ToJSON();
        Assert.That((Int32)checked_["unassessedReadings"]!, Is.GreaterThan(0));
        Assert.That(checked_["reportSignature"]!.Type, Is.EqualTo(Newtonsoft.Json.Linq.JTokenType.Null));
        Assert.That(checked_["measurements"]!, Is.Empty);

        // A non-map CBOR payload in a timestamp envelope yields a structured error.
        var nullToken = EvidenceCose.SignPayload([0xf6], Clock.Cose, EvidenceTimestamps.ContentType);
        var error = Assert.Catch(() => EvidenceTimestamps.Append(vep!, nullToken));
        Assert.That(error!.Message, Does.Contain("Invalid timestamp envelope"));

        // A missing policy id or algorithm throws a descriptive policy error.
        var id = await Assert.CatchAsync(() => Verify(renewed!, Options with { Policy = Policy with { Id = null! } }));
        Assert.That(id!.Message, Does.Contain("Invalid long-term policy identifier"));
        var algorithm = await Assert.CatchAsync(() => Verify(renewed!, Options with {
            Policy = Policy with { Algorithms = [new AlgorithmHistory(null!, 0, null, null)] } }));
        Assert.That(algorithm!.Message, Does.Contain("Invalid or duplicate algorithm timeline"));
    }
}
