using System.Text;
using cloud.charging.open.chargy.Audit;
using Report = cloud.charging.open.chargy.Audit.VerificationReport;
using NUnit.Framework;

namespace cloud.charging.open.chargy.tests;

[TestFixture]
public class ReportParityTests
{
    [TestCase("poi-proof")]
    [TestCase("composite-poi")]
    public async Task RecomputeHistoricalBindings(string name)
    {
        var vector = ChargyLib.ParseJSONWithoutDuplicateKeys(AChargyTests.ReadTextFixture("VerificationReport/" + name + ".json"));
        var policy = vector["options"]!["meterKeyTrust"]!;
        var pins = (Newtonsoft.Json.Linq.JObject)policy["poiTrust"]!;
        var at = DateTimeOffset.FromUnixTimeMilliseconds((long)policy["evaluatedAt"]!);
        var input = vector["inputs"]![0]!;
        var file = new FileInfo((string)input["name"]!, Convert.FromHexString((string)input["hex"]!));
        var reference = Report.Read(Encoding.UTF8.GetBytes((string)vector["expected"]!["reportJson"]!));
        var result = await Report.Create([file], ValidationRules.Default, at, trust: MeterTrustPolicy.HistoricalWWCP(pins, at));
        Assert.That(VerificationEvidencePackage.Differences(reference, result).Differences
            .Where(p => !p.StartsWith("/software/", StringComparison.Ordinal)), Is.Empty);
        pins["trustedIdentityKeyIds"] = new Newtonsoft.Json.Linq.JArray("untrusted");
        var negative = await Report.Create([file], ValidationRules.Default, at, trust: MeterTrustPolicy.HistoricalWWCP(pins, at));
        Assert.That((string?)negative.ToJSON()["sessions"]![0]!["dimensions"]!["keyTrust"], Is.Not.EqualTo("verified"));
    }

    [TestCase("dcc-no-anchor")]
    [TestCase("dcc-overbilling")]
    [TestCase("v7-dcc")]
    [TestCase("v7-billing")]
    public async Task RecomputePortableProfile(string name)
    {
        var wire = ChargyLib.ParseJSONWithoutDuplicateKeys(AChargyTests.ReadTextFixture("VerificationReport/" + name + ".json"));
        var options = (Newtonsoft.Json.Linq.JObject)wire["options"]!;
        var expected = Report.Read(Encoding.UTF8.GetBytes((string)wire["reportJson"]!)).ToJSON();
        var files = wire["inputs"] is { } inputs
            ? inputs.Select(f => new FileInfo((string)f["name"]!,Convert.FromHexString((string)f["hex"]!))).ToArray()
            : new[] {"session.json","station-meter-dcc.xml","ev-inlet-meter-dcc.xml"}.Select(file =>
                new FileInfo(file,AChargyTests.ReadBinaryFixture("DCC/dc-overbilling-60kwh/"+file))).ToArray();
        var actual = name.StartsWith("v7",StringComparison.Ordinal)
            ? await Report.EvaluateV7Findings(files,options)
            : (await Report.CreateCalibrated(files, options)).ToJSON();
        expected.Remove("software");
        actual.Remove("software");
        Assert.That(Audit.AuditEncoding.Json(actual),Is.EqualTo(Audit.AuditEncoding.Json(expected)));
    }

    [TestCase("dcc-overbilling","signer")]
    [TestCase("dcc-overbilling","budget")]
    [TestCase("v7-billing","inventory")]
    [TestCase("v7-billing","duplicateCost")]
    public void ContradictoryEvidenceIsRejected(string name, string change)
    {
        var wire = ChargyLib.ParseJSONWithoutDuplicateKeys(AChargyTests.ReadTextFixture("VerificationReport/" + name + ".json"));
        var json = ChargyLib.ParseJSONWithoutDuplicateKeys((string)wire["reportJson"]!);
        var session = json["sessions"]![0]!;
        var dcc = session["dccVerification"]!;
        switch (change)
        {
            case "signer": dcc["meters"]![0]!["signer"] = "unknown"; break;
            case "budget": dcc["balances"]!["charge"]!["budget"]!["decision"] = "conforming"; break;
            case "inventory": json["software"]!["components"]!["sourceTreeSha256"] = new string('0',64); break;
            case "duplicateCost":
                var costs = (Newtonsoft.Json.Linq.JArray)session["costEvidence"]!;
                costs.Add(costs[0].DeepClone());
                break;
        }
        Assert.Throws<InvalidDataException>(() => Report.Read(Audit.AuditEncoding.Json(json)));
    }

    [Test]
    public async Task WrongLaboratoryDoesNotSupplyAnUncertainty()
    {
        var wire = ChargyLib.ParseJSONWithoutDuplicateKeys(AChargyTests.ReadTextFixture("VerificationReport/dcc-overbilling.json"));
        var options = (Newtonsoft.Json.Linq.JObject)wire["options"]!;
        options["dccTrust"]!["trustedKeys"]![0]!["laboratoryCode"] = "other";
        var files = new[] {"session.json","station-meter-dcc.xml","ev-inlet-meter-dcc.xml"}.Select(file =>
            new FileInfo(file,AChargyTests.ReadBinaryFixture("DCC/dc-overbilling-60kwh/"+file))).ToArray();
        var report = await Report.CreateCalibrated(files,options);
        var dcc = report.ToJSON()["sessions"]![0]!["dccVerification"]!;
        Assert.That((string?)dcc["meters"]![0]!["signer"], Is.EqualTo("unknown"));
        Assert.That((string?)dcc["balances"]!["charge"]!["budget"]!["decision"], Is.EqualTo("notEvaluated"));
        var changed = files[1].Data.ToArray();
        changed[0] ^= 1;
        files[1] = new FileInfo(files[1].Name,changed);
        // No longer a DCC at all, so the other certificate is the only one left and does not match.
        var tampered = (await Report.CreateCalibrated(files,options)).ToJSON()["sessions"]![0]!["dccVerification"]!;
        Assert.That((string?)tampered["meters"]![0]!["status"], Is.EqualTo("hash-mismatch"));
        Assert.That((bool)tampered["meters"]![0]!["trusted"]!, Is.False);
        Assert.That((string?)tampered["balances"]!["charge"]!["budget"]!["decision"], Is.EqualTo("notEvaluated"));
    }

    [Test]
    public async Task SuppliedOcmfStatusCannotAuthorizeModifiedReading()
    {
        var record = ChargyLib.ParseJSONWithoutDuplicateKeys(AChargyTests.ReadTextFixture("DCC/dc-overbilling-60kwh/session.json"));
        var shown = record["chargingSessions"]![0]!["measurements"]![0]!["values"]![0]!;
        shown["value"] = "12501";
        var file = new FileInfo("changed.json",Encoding.UTF8.GetBytes(record.ToString(Newtonsoft.Json.Formatting.None)));
        var report = await Report.Create([file], ValidationRules.Default);
        Assert.That((string?)report.ToJSON()["sessions"]![0]!["dimensions"]!["signature"], Is.Not.EqualTo("valid"));
    }

    [TestCase("station-meter-dcc.xml")]
    [TestCase("ev-inlet-meter-dcc.xml")]
    public void EmbeddedDccIntegrity(string file)
    {
        var result = org.GraphDefined.Vanaheimr.DCC.DCCXmlSignature.Verify(AChargyTests.ReadTextFixture("DCC/dc-overbilling-60kwh/" + file));
        Assert.That(result.AllValid, Is.True, string.Join("; ", result.Errors));
    }

    [TestCase("dcc-no-anchor")]
    [TestCase("dcc-overbilling")]
    [TestCase("v7-dcc")]
    [TestCase("v7-billing")]
    public void ReadPortableProfile(string name)
    {
        var wire = ChargyLib.ParseJSONWithoutDuplicateKeys(AChargyTests.ReadTextFixture("VerificationReport/" + name + ".json"));
        var json = Encoding.UTF8.GetBytes((string)wire["reportJson"]!);
        var report = Report.Read(json);
        Assert.That(report.IsFresh, Is.False);
        Assert.That(Report.FromMcbor(Convert.FromHexString((string)wire["mcborHex"]!)).Serialize(), Is.EqualTo(json));
        Assert.That(VerificationDecisionLog.Create(report), Is.EqualTo(Encoding.UTF8.GetBytes((string)wire["decisionLogJson"]!)));
    }

    [Test]
    public async Task InvalidSignatureCannotPassEnergyPlausibility()
    {
        var xml = AChargyTests.ReadTextFixture("format-audit/edl.xml").Replace("GKC2", "AKC2");
        var report = await Report.Create([new FileInfo("edl.xml", Encoding.UTF8.GetBytes(xml))], ValidationRules.Default);
        var dimensions = report.ToJSON()["sessions"]![0]!["dimensions"]!;
        Assert.That((string?)dimensions["signature"], Is.EqualTo("invalid"));
        Assert.That((string?)dimensions["totalEnergyPlausibility"], Is.EqualTo("not-evaluated"));
    }
}
