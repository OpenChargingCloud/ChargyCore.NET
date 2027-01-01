using Newtonsoft.Json.Linq;
using cloud.charging.open.chargy.Formats.OCMF;

namespace cloud.charging.open.chargy.tests;

[TestFixture]
public class PublishedMeterEvidenceTests : AChargyTests
{
    [Test]
    public async Task PublicationRequiresIndependentPinsAndDistinctWitnesses()
    {
        const String folder = "POISession/composite/";
        var data = ReadBinaryFixture(folder + "MLDSA44-Ed25519-SHA512.chargy");
        var policy = ChargyLib.ParseJSON(ReadTextFixture(folder + "policy.json"));
        var entry = JArray.Parse((String)policy["historical"]!["trustedWitnessesJSON"]!)[0];
        var key = entry["key"]!;
        var witness = new CheckpointWitness((String)entry["witness"]!, (String)key["@id"]!, (String)key["key"]!,
            key["notBefore"]!.ToObject<DateTimeOffset>(), key["notAfter"]!.ToObject<DateTimeOffset>());
        var pins = new PublicationPolicy((String)policy["trustAnchor"]!, policy["trustedIdentityKeyIds"]!.ToObject<String[]>()!,
            "c1a95dcdd90e128c1fc4a9c0b1b9e47b598b46f6009692db6e44bcf21fec1303",
            "bbba826a80ee38194341be2cdd0455d143010e6a3d5f39d8d51531a1b28ed9de", 1, [witness]);
        var at = DateTimeOffset.Parse("2026-11-01T00:16:21Z");
        var trace = PublishedMeterEvidence.Evaluate(data, pins, at);
        Assert.That(trace.Status, Is.EqualTo("verified"), trace.Reason);
        Assert.That(trace.Hashes["effectiveTree"], Is.EqualTo(pins.EffectiveTree));
        var trust = new Audit.MeterTrustPolicy(MeterKeyAssociation.HistoricalAttestation,at,Verifier:pins);
        FileInfo[] inputs = [new("example.chargy",data,"application/json")];
        foreach (var balance in new cloud.charging.open.chargy.EV.BalancePolicy?[] { null, new("20 Wh","2","independent") })
        {
            var report = await Audit.VerificationReport.Create(inputs,ValidationRules.Default,at,balance,trust);
            Assert.That(report.Version, Is.EqualTo(balance is null ? 3 : 4));
            var dimensions = report.ToJSON()["sessions"]![0]!["dimensions"]!;
            Assert.That((String?)dimensions["keyTrust"], Is.EqualTo("verified"),dimensions.ToString());
            var stored = Audit.VerificationReport.FromMcbor(report.ToMcbor());
            Assert.That(await stored.Reproduce(inputs,ValidationRules.Default,balance,trust), Is.True);
            Assert.That(Audit.VerificationDecisionLog.Verify(stored,Audit.VerificationDecisionLog.Create(report)), Is.True);
        }
        Assert.That(trace.Witnesses, Has.Count.EqualTo(1));
        Assert.That(PublishedMeterEvidence.Evaluate(data, pins with { RequiredWitnesses = 2 }, at).Reason, Is.EqualTo("witness-quorum"));
        Assert.That(PublishedMeterEvidence.Evaluate(data, pins with { IdentityKeyIds = [] }, at).Reason, Is.EqualTo("trust-anchor"));
        // The URL form of the same anchor. A host in front of "@" would only pretend to be the server.
        var anchorURL = $"https://poi.example/RNs/CHARGY-POI-DEMO?keys={String.Join(',', pins.IdentityKeyIds)}&minConsensus=2";
        Assert.That(PublishedMeterEvidence.Evaluate(data, pins with { TrustAnchor = anchorURL }, at).Status, Is.EqualTo("verified"));
        foreach (var (anchor, reason) in new[] { (anchorURL.Replace("//", "//hub.example@"), "anchor-url"), (anchorURL.Replace(',', ';').Replace("=2", "=1"), "statement-binding"), ("malformed", "anchor-format") })
        {
            var refused = PublishedMeterEvidence.Evaluate(data, pins with { TrustAnchor = anchor }, at);
            Assert.That((refused.Status, refused.Reason), Is.EqualTo(("invalid-evidence", reason)));
        }
        Assert.That(PublishedMeterEvidence.Evaluate(data, pins, DateTimeOffset.Parse("2026-06-01T15:00:00Z")).Status, Is.EqualTo("invalid-evidence"));
    }
}
