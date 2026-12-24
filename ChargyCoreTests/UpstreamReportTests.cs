using System.Security.Cryptography;
using System.Text;

using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.Audit;

using Report = cloud.charging.open.chargy.Audit.VerificationReport;

namespace cloud.charging.open.chargy.tests;

/// <summary>
/// The reports ChargyCore.TS froze when it introduced the formats v1, v2 and v3. This port has to
/// read them, and to compute the same ones from the same charging records.
/// </summary>
[TestFixture]
public class UpstreamReportTests : AChargyTests
{

    private const String Folder = "VerificationReport/";

    private static Byte[]  Bytes(String name) => ReadBinaryFixture(Folder+name);
    private static JObject JSON (String path) => ChargyLib.ParseJSON(ReadTextFixture(path));

    private static MeterTrustPolicy? Trust(String report)
    {
        switch (report)
        {
            case "historical.report.json":
                return MeterTrustPolicy.FromJSON(JSON(Folder+"historical.key-policy.json"));
            case "historical.embedded.report.json":
                var local = JSON(Folder+"poi-trust.json");
                local["historical"] = new JObject { ["requirePublication"] = true };
                return MeterTrustPolicy.HistoricalWWCP(local, DateTimeOffset.Parse("2026-11-01T00:16:21Z"));
            default:
                return null;
        }
    }

    [TestCase("ptb.json",                        1, "completed-session-with-evse-proof.chargy", 0)]
    [TestCase("historical.report.json",          2, "historical-session.chargy",                2)]
    [TestCase("historical.embedded.report.json", 3, "historical-session.chargy",                2)]
    public async Task FrozenReports_AreReadAndComputedAgain(String name, Int32 version, String record, Int32 bindings)
    {

        var frozen   = Report.Read(Bytes(name));
        var expected = JSON(Folder+name);
        Assert.That(frozen.Version, Is.EqualTo(version));
        Assert.That(JToken.DeepEquals(frozen.ToJSON(), expected));
        Assert.That(Report.FromMcbor(frozen.ToMcbor()).Serialize(), Is.EqualTo(frozen.Serialize()));

        var live = (await Report.Create([ new FileInfo(record, ReadBinaryFixture("POISession/"+record)) ],
                                        ValidationRules.Default,
                                        trust: Trust(name))).ToJSON();
        Assert.That((String?) live["software"]!["name"], Is.EqualTo(Report.SoftwareName));
        live["software"] = expected["software"]!.DeepClone();
        Assert.That(Encoding.UTF8.GetString(AuditEncoding.Json(live)), Is.EqualTo(ReadTextFixture(Folder+name)));

        var log = VerificationDecisionLog.Create(frozen);
        var ids = ChargyLib.ParseJSON(Encoding.UTF8.GetString(log))["decisions"]!.Select(d => (String?) d["ruleId"]).ToArray();
        Assert.That(VerificationDecisionLog.Verify(frozen, log));
        Assert.That(ids.Count(id => id == "OCMF.MeterKey.HistoricalBinding"), Is.EqualTo(bindings));
        Assert.That(ids.Contains("MeterKey.InclusionProof"),                  Is.EqualTo(version == 3));

    }

    [Test]
    public void FrozenEncodingAndSignature_AreVerified()
    {
        var report   = Report.Read(Bytes("ptb.json"));
        var envelope = Bytes("ptb.cose");
        var signer   = Bytes("signer-public.cose");
        Assert.That(report.Serialize(),                                           Is.EqualTo(Bytes("ptb.json")));
        Assert.That(report.ToMcbor(),                                             Is.EqualTo(Bytes("ptb.mcbor")));
        Assert.That(Report.FromMcbor(Bytes("ptb.mcbor")).Serialize(),             Is.EqualTo(report.Serialize()));
        Assert.That(Convert.ToHexStringLower(SHA256.HashData(envelope)),          Is.EqualTo("9fb1c29973fde3849920fc73a7b1b2538652c63cfdd0639261c16e4acaa5beda"));
        Assert.That(EvidenceCose.VerifyReport(report, envelope, signer));
        envelope[^1] ^= 1;
        Assert.That(EvidenceCose.VerifyReport(report, envelope, signer),          Is.False);
        envelope[^1] ^= 1;
        Assert.That(EvidenceCose.VerifyReport(Report.Read(Bytes("historical.report.json")), envelope, signer), Is.False);
        using var other = ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP384);
        Assert.That(EvidenceCose.VerifyReport(report, envelope, EvidenceCose.PublicKey(other)), Is.False);
        Assert.Catch(() => Report.FromMcbor(envelope));
    }

    [TestCase("\"valid\":2",                   "\"valid\":1")]
    [TestCase("\"status\":\"ValidSignature\"", "\"status\":\"InvalidSignature\"")]
    [TestCase("{\"@context\"",                 "{\"createdAt\":null,\"@context\"")]
    [TestCase("\"importStatus\":\"record\"",   "\"importStatus\":\"unsupported\"")]
    public void ChangedFrozenReports_AreRefused(String before, String after)
    {
        var text    = ReadTextFixture(Folder+"ptb.json");
        var changed = text.Replace(before, after, StringComparison.Ordinal);
        Assert.That(changed, Is.Not.EqualTo(text));
        Assert.Catch(() => Report.Read(Encoding.UTF8.GetBytes(changed)));
    }

    /// <summary>Without a number of witnesses ChargyCore.TS requires none. Anything but a number stays refused.</summary>
    [Test]
    public void AWWCPPolicy_NeedsNoNumberOfWitnesses()
    {
        var at = DateTimeOffset.Parse("2026-11-01T00:16:21Z");
        JObject With(JObject historical) { var policy = JSON(Folder+"poi-trust.json"); policy["historical"] = historical; return policy; }
        Assert.That(MeterTrustPolicy.HistoricalWWCP(With(new() { ["requirePublication"] = true }), at).Verifier!.RequiredWitnesses, Is.Zero);
        foreach (var value in new JToken[] { "1", 1.5, JValue.CreateNull(), 1, -1 })
            Assert.Throws<ArgumentException>(() => MeterTrustPolicy.HistoricalWWCP(With(new() { ["requirePublication"] = true, ["requiredWitnesses"] = value }), at), value.ToString());
        Assert.Throws<ArgumentException>(() => MeterTrustPolicy.HistoricalWWCP(With(new() { ["requirePublication"] = false }), at));
    }

    [Test]
    public void CompositeRecords_AreTheOnesTheManifestNames()
    {
        const String folder = "POISession/composite/";
        var vectors = (JArray) JSON(folder+"manifest.json")["vectors"]!;
        Assert.That(vectors, Has.Count.EqualTo(5));
        foreach (var vector in vectors)
        {
            var file = (String) vector["file"]!;
            var data = ReadBinaryFixture(folder+file);
            var key  = Convert.FromBase64String((String) JSON(folder+file)["publicKey"]!);
            Assert.That(Convert.ToHexStringLower(SHA256.HashData(data)), Is.EqualTo((String?) vector["sha256"]),      file);
            Assert.That(Convert.ToHexStringLower(SHA256.HashData(key)),  Is.EqualTo((String?) vector["canonicalId"]), file);
        }
    }

}
