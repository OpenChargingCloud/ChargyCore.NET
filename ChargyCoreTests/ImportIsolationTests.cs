using Newtonsoft.Json.Linq;
using cloud.charging.open.chargy.EV;

namespace cloud.charging.open.chargy.tests;

[TestFixture]
public class ImportIsolationTests : AChargyTests
{
    [TestCase("POISession/completed-session-with-evse-proof.chargy", "chargeIT/chargeIT-Testdata-02.chargy")]
    [TestCase("CTR-EV/dual-ctr-station.json", "CTR-EV/dual-ctr-vehicle.json")]
    public async Task OriginalBytesAndSessionsSurviveBothOrders(String a, String b)
    {
        foreach (var files in new[] { new[] { a, b }, new[] { b, a } })
        {
            var combined = (ChargeTransparencyRecord) await VerifyFixtures(files);
            Assert.That(combined.Originals.Select(o => o.Name), Is.EqualTo(files));
            foreach (var item in combined.Originals)
            {
                var single = ((ChargeTransparencyRecord) await VerifyFixtures([item.Name])).Originals.Single();
                Assert.That(item.GetBytes(), Is.EqualTo(ReadBinaryFixture(item.Name)));
                Assert.That(item.Pipeline, Is.EqualTo(single.Pipeline));
                Assert.That(item.Keys.Select(k => k.Source), Is.EqualTo(single.Keys.Select(k => k.Source)));
                Assert.That(item.Sessions.Select(s => s.VerificationResult?.Status),
                            Is.EqualTo(single.Sessions.Select(s => s.VerificationResult?.Status)));
                Assert.That(item.Sessions.Select(s => s.EVVerificationResult?.Status),
                            Is.EqualTo(single.Sessions.Select(s => s.EVVerificationResult?.Status)));
            }
        }
    }

    [Test]
    public void ConflictingEvseCannotInheritStationSignature()
    {
        var station = ChargyLib.ParseJSON(ReadTextFixture("CTR-EV/dual-ctr-station.json"));
        var car = ChargyLib.ParseJSON(ReadTextFixture("CTR-EV/dual-ctr-vehicle.json"));
        car["chargingSessions"]![0]!["EVSEId"] = "other";
        station["signatures"] = new JArray(new JObject());
        var result = EVDualCTRMerge.ReconcileDualCTRs(station, car);
        Assert.That(result.MergedCTR.Property("signatures"), Is.Null);
        Assert.That(result.Station.Document.Signatures, Has.Count.EqualTo(1));
        Assert.That(result.SessionComparisons[0].Findings.Select(f => f.Code), Does.Contain("DUAL_CTR_SESSION_IDENTITY_CONFLICT"));
    }
}
