using cloud.charging.open.chargy.Audit;
using static cloud.charging.open.chargy.tests.LongTerm.LongTermTestKeys;

namespace cloud.charging.open.chargy.tests.LongTerm;

/// <summary>
/// Port of ChargyCore.TS tests/TimeRoundHashing.tests.ts. Every renewal binds all earlier
/// rounds. Hashing them all again for each round made reading an archive quadratic in its
/// size, before any signature check. Each entry must be hashed at most once per algorithm and read.
/// </summary>
[TestFixture]
public class TimeRoundHashingTests
{
    private const Int32 Entries = 48;
    private static readonly TestKey Authority = Key(4);
    private static readonly Int64 T = Year(2027);
    private static Byte[]? vep;

    [OneTimeSetUp]
    public async Task Setup()
        => vep = await VerificationEvidencePackage.CreateCore([Fixture("ALFEN/signed-negative-scale.alfen", "meter.alfen")],
                                                             ValidationRules.Default, null, Authority.ECDsa!, null);

    private static Int32 Counted(Action run)
    {
        var count = 0;
        EvidenceTimestamps.HashObserver.Value = () => count++;
        try { run(); }
        finally { EvidenceTimestamps.HashObserver.Value = null; }
        return count;
    }

    [Test]
    public void ATimeRoundRequestHashesEachEarlierRoundOnce()
    {
        var archive = vep!;
        for (var i = 0; i < Entries; i++)
        {
            // Alternate algorithms: each one keeps its own digests.
            var req = TimeRounds.CreateRequest(archive, [], i % 2 == 0 ? "SHA-384" : "SHA-512");
            archive = TimeRounds.Append(archive, req, [TimeRounds.Sign(req, T + i, 1, Authority.Cose)]);
        }
        var hashes = Counted(() => TimeRounds.CreateRequest(archive, [], "SHA-512"));
        Assert.That(hashes, Is.GreaterThanOrEqualTo(Entries));
        // Quadratic hashing needed more than entries * (entries - 1) / 2 = 1128 calls.
        Assert.That(hashes, Is.LessThanOrEqualTo(4 * Entries + 16));
    }

    [Test]
    public void AnEvidenceTimestampRequestHashesEachEarlierTimestampOnce()
    {
        var archive = vep!;
        for (var i = 0; i < Entries; i++)
            archive = EvidenceTimestamps.Append(archive, EvidenceTimestamps.SignRequest(
                EvidenceTimestamps.CreateRequest(archive, i % 2 == 0 ? "SHA-384" : "SHA-512"), T + i, Authority.Cose));
        var hashes = Counted(() => EvidenceTimestamps.CreateRequest(archive, "SHA-512"));
        Assert.That(hashes, Is.GreaterThanOrEqualTo(Entries));
        Assert.That(hashes, Is.LessThanOrEqualTo(4 * Entries + 16));
    }
}
