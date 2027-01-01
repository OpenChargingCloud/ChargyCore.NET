using Newtonsoft.Json.Linq;
using cloud.charging.open.chargy.Audit;
using static cloud.charging.open.chargy.tests.LongTerm.LongTermTestKeys;

namespace cloud.charging.open.chargy.tests.LongTerm;

/// <summary>Port of ChargyCore.TS tests/TimeQuorum.tests.ts.</summary>
[TestFixture]
public class TimeQuorumTests
{
    private static readonly TestKey Producer = Key(3), A = Key(4), B = Key(5), Rotated = Key(6);
    private static readonly TestKey PQ = MLDsa65(7);
    private static readonly TestKey[] Keys = [A, B, Rotated, PQ];
    private static readonly Int64 T = Year(2027);

    private static readonly LongTermPolicy Policy = new("time-test", 1,
        new[] { "ES384", "SHA-384", "SHA-512", "ML-DSA-65", "SHA-256", "RSASSA-PKCS1-v1_5-SHA256" }.Select(algorithm =>
            new AlgorithmHistory(algorithm, 0, algorithm == "ES384" ? Year(2030) : null, algorithm == "ES384" ? Year(2035) : null)).ToArray(),
        new[] { Producer }.Concat(Keys).Select(k => new KeyHistory(k.Id, 0, Year(2060), null, Year(2050))).ToArray());

    private static readonly LongTermVerificationOptions Options = new(Producer.PublicBytes, Year(2029), Policy, Keys.Select(k => k.Public).ToArray()) {
        History = new([]),
        TimeQuorum = new(2, 2000, Keys.Select((k, i) => new TimeAuthorityPin(k.Id, i == 2 ? "A" : ((Char)(65 + i)).ToString())).ToArray())
    };

    private static Byte[]? vep, first;

    private static Byte[] Round(Byte[] bytes, IEnumerable<(TestKey Key, Int64 At, Int64 Uncertainty)> votes, IReadOnlyList<TimeTarget>? targets = null)
    {
        var req = TimeRounds.CreateRequest(bytes, targets ?? [], ReferenceEquals(bytes, vep) ? "SHA-384" : "SHA-512");
        return TimeRounds.Append(bytes, req, votes.Select(v => TimeRounds.Sign(req, v.At, v.Uncertainty, v.Key.Cose)).ToArray());
    }

    [OneTimeSetUp]
    public async Task Setup()
    {
        vep = await VerificationEvidencePackage.CreateCore([Fixture("ALFEN/signed-negative-scale.alfen", "meter.alfen")],
            ValidationRules.Default, null, Producer.ECDsa!, null);
        first = Round(vep, [(A, T, 10), (B, T + 5, 10)]);
    }

    private static async Task<JObject> Verify(Byte[] bytes, LongTermVerificationOptions? options = null)
        => (await LongTermVerification.Verify(bytes, options ?? Options)).ToJSON();

    [Test]
    public async Task TimeQuorumCountsIndependentHoldersAndPreservesTheConservativeExistenceBound()
    {
        var report = await LongTermVerification.Verify(first!, Options);
        var json = report.ToJSON();
        Assert.That(report.FirstProvenAt, Is.EqualTo(T + 15));
        Assert.That(report.Preservation, Is.EqualTo("preserved"));
        Assert.That((Boolean)json["reproduced"]!, Is.True, json.ToString());
        Assert.That(Valid(3, json), Is.True);
        var round = json["timeRounds"]![0]!;
        Assert.That((Int64)round["lower"]!, Is.EqualTo(T - 10));
        Assert.That((Int64)round["upper"]!, Is.EqualTo(T + 15));
        Assert.That(round["holders"]!.Values<String>(), Is.EqualTo(new[] { "A", "B" }));
        Assert.That((String?)round["reason"], Is.EqualTo("QUORUM_MET"));
        Assert.That(TimeRounds.ExtractOriginalEvidencePackage(first!), Is.EqualTo(vep));
        var duplicate = await LongTermVerification.Verify(Round(vep!, [(A, T, 1), (Rotated, T, 1)]), Options);
        Assert.That(duplicate.Preservation, Is.EqualTo("unproven"));
        Assert.That(duplicate.FirstProvenAt, Is.Null);
        Assert.That((String?)duplicate.ToJSON()["timeRounds"]![0]!["reason"], Is.EqualTo("INSUFFICIENT_HOLDERS"));
        var signed = LongTermVerification.SignReport(report, Producer.Cose);
        Assert.That(LongTermVerification.VerifyReport(signed, report, Producer.Public), Is.True);
        Assert.That(LongTermVerification.VerifyReport(signed, duplicate, Producer.Public), Is.False);
    }

    [Test]
    public async Task InconsistentTimeExcessiveUncertaintyAndFutureEvidenceNeverProduceUsableProof()
    {
        foreach (var (at, accuracy, reason) in new[] { (T + 21, 10L, "TIME_CONFLICT"), (T, 2001L, "EXCESSIVE_UNCERTAINTY"), (Year(2029) + 1000, 1L, "FUTURE_TIME") })
        {
            var report = await Verify(Round(vep!, [(A, T, 10), (B, at, accuracy)]));
            Assert.That((String?)report["timeRounds"]![0]!["reason"], Is.EqualTo(reason));
            Assert.That(report["firstProvenAt"]!.Type, Is.EqualTo(JTokenType.Null));
        }
        await Assert.CatchAsync(() => Verify(first!, Options with { TimeQuorum = Options.TimeQuorum! with { Required = 0 } }));
        await Assert.CatchAsync(() => Verify(first!, Options with { TimeAuthorities = [Producer.Public] }));
    }

    [Test]
    public async Task AFreshTimeRoundIsNotYetSettledNotBrokenUntilItsUncertaintyHasPassed()
    {
        var now = Options.EvaluatedAt;
        var fresh = Round(vep!, [(A, now - 5, 10), (B, now - 3, 10)]);
        var report = await Verify(fresh);
        Assert.That(Valid(3, report), Is.True, report.ToString());
        Assert.That(((String?)report["timeRounds"]![0]!["status"], (String?)report["timeRounds"]![0]!["reason"]), Is.EqualTo(("unproven", "NOT_YET_SETTLED")));
        Assert.That(report["firstProvenAt"]!.Type, Is.EqualTo(JTokenType.Null));
        var later = (await Verify(fresh, Options with { EvaluatedAt = now + 7 }))["timeRounds"]![0]!;
        Assert.That(((String?)later["status"], (String?)later["reason"]), Is.EqualTo(("preserved", "QUORUM_MET")));
        // A stamp after the evaluation time stays broken, and a conflict is not hidden by freshness.
        foreach (var (at, reason) in new[] { (now + 1, "FUTURE_TIME"), (now - 100, "TIME_CONFLICT") })
        {
            var votes = reason == "FUTURE_TIME" ? new[] { (A, now - 5, 10L), (B, at, 10L) } : [(A, at, 10L), (B, now - 3, 10L)];
            var round = (await Verify(Round(vep!, votes)))["timeRounds"]![0]!;
            Assert.That(((String?)round["status"], (String?)round["reason"]), Is.EqualTo(("broken", reason)));
        }
    }

    [Test]
    public async Task ARenewalCoversEveryEarlierTimeRoundBeforeRetirementAndDetectsRollback()
    {
        var future = Options with { EvaluatedAt = Year(2045), TimeQuorum = Options.TimeQuorum! with { Required = 1 } };
        Assert.That((String?)(await Verify(first!, future))["preservation"], Is.EqualTo("broken"));
        var renewed = Round(first!, [(PQ, Year(2031), 2)]);
        var report = await LongTermVerification.Verify(renewed, future);
        Assert.That(report.Preservation, Is.EqualTo("preserved"));
        Assert.That(report.FirstProvenAt, Is.EqualTo(T + 15));
        Assert.That((String?)report.ToJSON()["timeRounds"]![0]!["status"], Is.EqualTo("renewalRequired"));
        Assert.That((String?)(await Verify(Round(first!, [(PQ, Year(2035), 1)]), future))["preservation"], Is.EqualTo("broken"));
        Assert.That((await Verify(Round(first!, [(PQ, T + 16, 1)]), future))["firstProvenAt"]!.Type, Is.EqualTo(JTokenType.Null));
        await Assert.CatchAsync(() => Verify(first!, future with { ExpectedArchiveSha512 = report.ArchiveSha512 }));
        var entries = EvidenceArchive.Read(renewed);
        entries["rounds/0001.json"] = [0];
        await Assert.CatchAsync(() => Verify(EvidenceArchive.Write(entries), future));
    }

    [Test]
    public async Task TimeTargetsResolveAgainstFreshReadingAndSignatureBytesAndRejectSubstitutedPaths()
    {
        var bare = await LongTermVerification.Verify(vep!, Options);
        var targets = LongTermVerification.TimeTargetsOf(bare);
        Assert.That(targets.Select(v => v.Kind), Does.Contain("reading"));
        var report = await Verify(Round(vep!, [(A, T, 0), (B, T, 0)], targets));
        Assert.That(report["timeDecisions"]!.Any(d => (String?)d["ruleId"] == "Time.Target" && (String?)d["result"] == "supported"), Is.True);
        var bad = Round(vep!, [(A, T, 0), (B, T, 0)], targets.Select(v => v with { Sha256 = new String('f', 64) }).ToArray());
        var error = await Assert.CatchAsync(() => Verify(bad));
        Assert.That(error!.Message, Does.Contain("target"));
    }

    [Test]
    public async Task RFC3161OpenSSLResponseBindsTheExactRoundTimestampingCertificatePolicyAndAccuracy()
    {
        var bytes = AChargyTests.ReadBinaryFixture("time/alfen.vep");
        var certificate = AChargyTests.ReadBinaryFixture("time/tsa.der");
        var token = AChargyTests.ReadBinaryFixture("time/response.tsr");
        var req = TimeRounds.CreateRequest(bytes);
        const String policyOid = "1.2.3.4.1";
        var data = TimeRounds.RequestBytes(req);
        Assert.That(data, Is.EqualTo(AChargyTests.ReadBinaryFixture("time/request.json")));
        Assert.That(RFC3161.CreateRequest(data, "SHA-384"), Is.EqualTo(AChargyTests.ReadBinaryFixture("time/request.tsq")));
        var stamp = RFC3161.VerifyToken(token, data, certificate, policyOid);
        Assert.That(stamp.UncertaintyMs, Is.EqualTo(501));
        Assert.Catch(() => RFC3161.VerifyToken(token, [], certificate, policyOid));
        Assert.Catch(() => RFC3161.VerifyToken(token, data, certificate, "1.2.3"));
        var keyId = RFC3161.KeyId(certificate);
        var archive = TimeRounds.Append(bytes, req, [new TimeToken("rfc3161", keyId, token), TimeRounds.Sign(req, stamp.IssuedAt, 1, A.Cose)]);
        var result = await Verify(archive, Options with {
            EvaluatedAt = Year(2031),
            Policy = Policy with { Keys = [.. Policy.Keys, new KeyHistory(keyId, 0, Year(2060), null, Year(2050))] },
            TimeQuorum = Options.TimeQuorum! with { Authorities = [.. Options.TimeQuorum.Authorities, new TimeAuthorityPin(keyId, "TSA", certificate, policyOid)] }
        });
        Assert.That(Valid(3, result), Is.True);
        Assert.That(result["timeRounds"]![0]!["holders"]!.Values<String>(), Is.EqualTo(new[] { "A", "TSA" }));
        Assert.That((Int64?)result["firstProvenAt"], Is.EqualTo(stamp.IssuedAt + 501));
    }

    [Test]
    public void RFC3161ValidatesECDSAAndRejectsSubstitutedCertificatesInvalidCMSSignaturesAndTrailingData()
    {
        var cert = AChargyTests.ReadBinaryFixture("time/ec-tsa.der");
        var token = AChargyTests.ReadBinaryFixture("time/ec-response.tsr");
        var data = TimeRounds.RequestBytes(TimeRounds.CreateRequest(AChargyTests.ReadBinaryFixture("time/alfen.vep"), [], "SHA-512"));
        Assert.That(data, Is.EqualTo(AChargyTests.ReadBinaryFixture("time/ec-request.json")));
        RFC3161Timestamp Check(Byte[] bytes, Byte[]? pin = null) => RFC3161.VerifyToken(bytes, data, pin ?? cert, "1.2.3.4.1");
        var stamp = Check(token);
        Assert.That(stamp.Algorithm, Is.EqualTo("ECDSA-secp256r1-SHA256"));
        Assert.That(stamp.Hash, Is.EqualTo("SHA-512"));
        Assert.That(stamp.UncertaintyMs, Is.EqualTo(1020));
        Assert.Catch(() => Check(token, AChargyTests.ReadBinaryFixture("time/tsa.der")));
        Assert.Catch(() => Check([.. token, 0]));
        Assert.Catch(() => Check(Flip(token)));
        Assert.Catch(() => Check(token, Flip(cert)));
        Assert.Catch(() => Check(new Byte[65537]));
    }

    [Test]
    public async Task EVEventsAndCountersignaturesCarryReplayableTimeDecisionsIndependentOfReportedEventTime()
    {
        var bytes = await VerificationEvidencePackage.CreateCore([Fixture("CTR-EV/full-session-ctr-ev.json", "ev.json")],
            ValidationRules.Default, null, Producer.ECDsa!, null);
        var targets = LongTermVerification.TimeTargetsOf(await LongTermVerification.Verify(bytes, Options));
        Assert.That(targets.Any(v => v.Kind == "event" && v.Path.Contains("evConfirmations")), Is.True);
        Assert.That(targets.Any(v => v.Kind == "signature" && v.Path.Contains("stationCountersignatures")), Is.True);
        var report = await Verify(Round(bytes, [(A, Year(2025), 1), (B, Year(2025), 1)], targets));
        Assert.That(report["timeDecisions"]!.Any(d => (String?)d["reason"] == "EVENT_AFTER_PROOF"), Is.True);
        Assert.That(Valid(3, report), Is.True);
        var insufficient = await Verify(Round(bytes, [(A, T, 0)], targets));
        Assert.That((String?)insufficient["timeDecisions"]!.First(d => (String?)d["ruleId"] == "Time.Target")["result"], Is.EqualTo("unproven"));
    }

    [Test]
    public async Task LegacyTimestampChainsCanBeRenewedWithoutTreatingSerialTimestampsAsAQuorum()
    {
        var token = EvidenceTimestamps.SignRequest(EvidenceTimestamps.CreateRequest(vep!), T, A.Cose);
        var legacy = EvidenceTimestamps.Append(vep!, token);
        Assert.That((await Verify(legacy))["firstProvenAt"]!.Type, Is.EqualTo(JTokenType.Null));
        var overlap = Round(legacy, [(A, T + 5, 5), (B, T + 5, 5)]);
        Assert.That((String?)(await Verify(overlap))["preservation"], Is.EqualTo("broken"));
        var renewed = Round(legacy, [(A, T + 20, 1), (B, T + 20, 1)]);
        var report = await Verify(renewed);
        Assert.That((Int64?)report["firstProvenAt"], Is.EqualTo(T + 21));
        Assert.That((Int64?)report["timestamps"]![0]!["protectedUntil"]!["at"], Is.EqualTo(T + 21));
        Assert.That(TimeRounds.ExtractOriginalEvidencePackage(renewed), Is.EqualTo(vep));
        var legacyOptions = Options with { TimeQuorum = null };
        await Assert.CatchAsync(() => Verify(renewed, legacyOptions));
        await Assert.CatchAsync(() => Verify(renewed, Options with { History = null }));
    }

    [Test]
    public async Task QuorumChecksBothUncertaintyEndpointsEffectiveRevocationAndIncompleteAuthorityHistory()
    {
        async Task<LongTermVerificationReport> Assess(Func<KeyHistory, KeyHistory> delta)
            => await LongTermVerification.Verify(first!, Options with {
                Policy = Policy with { Keys = Policy.Keys.Select(k => k.KeyId == B.Id ? delta(k) : k).ToArray() } });
        Assert.That((await Assess(k => k with { ValidFrom = T - 4 })).Preservation, Is.EqualTo("broken"));
        Assert.That((await Assess(k => k with { RevokedFrom = Options.EvaluatedAt })).Preservation, Is.EqualTo("broken"));
        Assert.That((await Assess(k => k with { CheckedThrough = T })).Preservation, Is.EqualTo("unproven"));
        var old = await LongTermVerification.Verify(first!, Options with { EvaluatedAt = Year(2031) });
        Assert.That(old.Preservation, Is.EqualTo("renewalRequired"));
        Assert.That(old.FirstProvenAt, Is.EqualTo(T + 15));
    }

    [Test]
    public async Task TimeRoundEncodingRejectsDuplicateTokensBadPinsChangedTargetsAndDetachedVotes()
    {
        var req = TimeRounds.CreateRequest(vep!);
        var vote = TimeRounds.Sign(req, T, 0, A.Cose);
        Assert.Catch(() => TimeRounds.Sign(req, T, -1, A.Cose));
        Assert.Catch(() => TimeRounds.Append(vep!, req, []));
        Assert.Catch(() => TimeRounds.Append(vep!, req, [vote, vote]));
        Assert.Catch(() => TimeRounds.Append(first!, req, [vote]));
        var target = new TimeTarget("reading", 0, "/bad", new String('0', 64));
        Assert.Catch(() => TimeRounds.CreateRequest(vep!, [target, target]));
        var changed = TimeRounds.CreateRequest(vep!, [target]);
        var commitment = await Assert.CatchAsync(() => Verify(TimeRounds.Append(vep!, changed, [vote])));
        Assert.That(commitment!.Message, Does.Contain("commitment"));
        var swapped = TimeRounds.Append(vep!, req, [vote with { KeyId = B.Id }]);
        var signature = await Assert.CatchAsync(() => Verify(swapped));
        Assert.That(signature!.Message, Does.Contain("signature"));
        var authorities = Options.TimeQuorum!.Authorities;
        foreach (var pins in new IReadOnlyList<TimeAuthorityPin>[] {
                     authorities.Skip(1).ToArray(), [.. authorities, .. authorities], authorities.Take(1).ToArray(),
                     [.. authorities, new TimeAuthorityPin(new String('1', 64), "TSA", AChargyTests.ReadBinaryFixture("time/tsa.der"), "1.2")] })
            await Assert.CatchAsync(() => Verify(first!, Options with { TimeQuorum = Options.TimeQuorum with { Authorities = pins } }));
        var current = EvidenceArchive.Read(first!);
        current["unexpected.json"] = [0];
        Assert.Catch(() => TimeRounds.CreateRequest(EvidenceArchive.Write(current)));
        var history = EvidenceArchive.Read(Round(first!, [(PQ, T + 100, 1)]));
        var replacement = EvidenceArchive.Read(Round(vep!, [(A, T, 2)]));
        history["rounds/0001.json"] = replacement["rounds/0001.json"];
        var full = Assert.Catch(() => TimeRounds.CreateRequest(EvidenceArchive.Write(history)));
        Assert.That(full!.Message, Does.Contain("full archive"));
    }

    [Test]
    public async Task OCMFDocumentTargetsRetainTheHistoricalMeterDecisionThroughHybridTimeRenewal()
    {
        var meterTrust = HistoricalKeyPolicy(out var meterKey);
        var bytes = await VerificationEvidencePackage.CreateCore([Fixture("POISession/historical-session.chargy", "history.chargy")],
            ValidationRules.Default, null, Producer.ECDsa!, null, null, meterTrust);
        var hybrid = Hybrid(7);
        var keyId = hybrid.Id;
        var local = Options with {
            MeterTrust = meterTrust, EvaluatedAt = Year(2045), TimeAuthorities = [.. Options.TimeAuthorities, hybrid.Public],
            TimeQuorum = Options.TimeQuorum! with { Authorities = [.. Options.TimeQuorum.Authorities, new TimeAuthorityPin(keyId, "B")] },
            Policy = Policy with {
                Algorithms = [.. Policy.Algorithms, .. new[] { "ML-DSA-44-Ed25519", "ECDSA-secp256r1-SHA256" }.Select(a => new AlgorithmHistory(a, 0, null, null))],
                Keys = [.. Policy.Keys, .. new[] { keyId, meterKey }.Select(id => new KeyHistory(id, 0, Year(2060), null, Year(2050)))]
            }
        };
        var targets = LongTermVerification.TimeTargetsOf(await LongTermVerification.Verify(bytes, local));
        Assert.That(targets[0].Kind, Is.EqualTo("reading"));
        var stamped = Round(bytes, [(A, T, 3), (B, T, 4)], targets);
        var archived = Round(stamped, [(PQ, Year(2031), 1), (hybrid, Year(2031), 1)]);
        var report = await Verify(archived, local);
        Assert.That((String?)report["measurements"]![0]!["historicalStatus"], Is.EqualTo("supported"), report.ToString());
        Assert.That((Int64?)report["measurements"]![0]!["atProof"]!["at"], Is.EqualTo(T + 4));
        Assert.That((String?)report["timeDecisions"]!.First(d => (String?)d["ruleId"] == "Time.Target")["result"], Is.EqualTo("supported"));
    }

    /// <summary>Every byte of a token counts, and a part of one is none, as in audit/rfc3161.rs of ChargyCore.RS.</summary>
    [Test]
    public void EveryChangedByteOfAnRFC3161TokenIsFound()
    {
        var certificate = AChargyTests.ReadBinaryFixture("time/ec-tsa.der");
        var token       = AChargyTests.ReadBinaryFixture("time/ec-response.tsr");
        var data        = AChargyTests.ReadBinaryFixture("time/ec-request.json");
        Assert.DoesNotThrow(() => RFC3161.VerifyToken(token, data, certificate, "1.2.3.4.1"));
        Assert.Throws<InvalidDataException>(() => RFC3161.VerifyToken(token, "other"u8.ToArray(), certificate, "1.2.3.4.1"));
        Assert.Throws<InvalidDataException>(() => RFC3161.VerifyToken(token, data, certificate, "1.2.3.4.2"));
        Assert.Multiple(() => {
            for (var index = 0; index < token.Length; index++)
            {
                var changed = (Byte[]) token.Clone();
                changed[index] ^= 1;
                Assert.Catch(() => RFC3161.VerifyToken(changed, data, certificate, "1.2.3.4.1"));
                Assert.Catch(() => RFC3161.VerifyToken(token[..index], data, certificate, "1.2.3.4.1"));
            }
            for (var length = 0; length < certificate.Length; length++)
                Assert.Catch(() => RFC3161.KeyId(certificate[..length]));
        });
    }

    /// <summary>The time of a certificate has exactly one spelling. All of these have the length of the original.</summary>
    [TestCase("270229120000Z", false)]
    [TestCase("280229120000Z", true)]
    [TestCase("281301120000Z", false)]
    [TestCase("280101250000Z", false)]
    [TestCase("280101126000Z", false)]
    [TestCase("2801011200000", false)]
    [TestCase("28010112+0100", false)]
    [TestCase("28010112000.Z", false)]
    [TestCase("500101000000Z", true)]
    public void TheTimeOfACertificateIsReadStrictly(String time, Boolean accepted)
    {
        var certificate = AChargyTests.ReadBinaryFixture("time/ec-tsa.der");
        var index       = certificate.AsSpan().IndexOf("361209133356Z"u8);
        Assert.That(index, Is.GreaterThan(0));
        System.Text.Encoding.ASCII.GetBytes(time).CopyTo(certificate, index);
        if (accepted) Assert.DoesNotThrow(() => RFC3161.KeyId(certificate));
        else          Assert.Throws<InvalidDataException>(() => RFC3161.KeyId(certificate));
    }

    [TestCase(" B")]
    [TestCase("")]
    public async Task AHolderNeedsAProperName(String holder)
    {
        var authorities = Options.TimeQuorum!.Authorities.ToArray();
        authorities[1]  = authorities[1] with { Holder = holder };
        await Assert.CatchAsync(() => Verify(first!, Options with { TimeQuorum = Options.TimeQuorum with { Authorities = authorities } }));
    }
}
