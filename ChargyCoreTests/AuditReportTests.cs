using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using cloud.charging.open.chargy.Audit;
using Report = cloud.charging.open.chargy.Audit.VerificationReport;

namespace cloud.charging.open.chargy.tests;

[TestFixture]
public class AuditReportTests : AChargyTests
{
    private static FileInfo[] Inputs() => [
        new("OCMF-Testdata-01.ocmf",ReadBinaryFixture("OCMF/OCMF-Testdata-01.ocmf"),"application/ocmf"),
        new("OCMF-Testdata-01_publicKey.txt",ReadBinaryFixture("OCMF/OCMF-Testdata-01_publicKey.txt"),"text/plain")
    ];

    [Test]
    public async Task OriginalBytesReproduceWhileImportedReportsCannotBeSigned()
    {
        var report = await Report.Create(Inputs(),ValidationRules.Default);
        Assert.That(report.Version, Is.EqualTo(1));
        var stored = Report.Read(report.Serialize());
        Assert.That(Report.FromMcbor(report.ToMcbor()).Sha256, Is.EqualTo(report.Sha256));
        Assert.That(await stored.Reproduce(Inputs(),ValidationRules.Default), Is.True);
        Assert.That(stored.IsFresh, Is.False);
        using var key = ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP384);
        Assert.Throws<InvalidOperationException>(() => EvidenceCose.SignReport(stored,key));
        var log = VerificationDecisionLog.Create(report);
        Assert.That(VerificationDecisionLog.Verify(stored,log), Is.True);
        log[^2] ^= 1;
        Assert.That(VerificationDecisionLog.Verify(stored,log), Is.False);
    }

    /// <summary>ChargyCore.TS 0.27.0: only the time of creation tells two reports on the same bytes apart.</summary>
    [Test]
    public async Task TheReportInstantIsTheOnlyDifferenceBetweenTwoReports()
    {
        const String name = "chargeIT-Testdata-02.chargy";
        FileInfo[] files = [ new(name, ReadBinaryFixture("chargeIT/"+name)) ];
        var rules   = new ValidationRules(new EnergyValidationRule(ValidationRuleOperator.GreaterThanOrEqual, 648.4m, "Wh", SeverityLevel.Low));
        var dated   = await Report.Create(files, rules, DateTimeOffset.FromUnixTimeMilliseconds(1793492181000));
        var undated = await Report.Create(files, rules);
        Assert.That((String?) dated.ToJSON()["sessions"]![0]!["dimensions"]!["signature"],              Is.EqualTo("valid"));
        Assert.That((String?) dated.ToJSON()["sessions"]![0]!["dimensions"]!["totalEnergyPlausibility"], Is.EqualTo("implausible"));
        Assert.That(VerificationDecisionLog.Verify(undated, VerificationDecisionLog.Create(dated)),     Is.False);
        var json = dated.ToJSON();
        json["createdAt"] = null;
        Assert.That(JToken.DeepEquals(json, undated.ToJSON()));
    }

    [Test]
    public async Task SignedArchiveNeedsExternalApprovalAndTwoCorrectKeys()
    {
        using var a = ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP384);
        using var b = ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP384);
        var rules = new ValidationRules(new EnergyValidationRule(ValidationRuleOperator.GreaterThan,1500,"kWh",SeverityLevel.Low));
        var archive = await VerificationEvidencePackage.Create(Inputs(),rules,DateTimeOffset.UnixEpoch,a,b);
        var trust = new EvidenceTrust(EvidenceCose.PublicKey(a),EvidenceCose.PublicKey(b),
            "84742f62a70f47a89e65c4220e66d8c660c76d1c8bbe054abea7505077797d6e");
        var result = await VerificationEvidencePackage.Replay(archive,trust);
        Assert.That(result.Accepted, Is.True, result.Failure+" "+result.Detail);
        Assert.That((await VerificationEvidencePackage.Replay(archive,trust with { ReportKey = trust.ManifestKey })).Failure, Is.EqualTo("report-signature"));
        Assert.That((await VerificationEvidencePackage.Replay(archive,trust with { ApprovedPolicySha256 = "" })).Failure, Is.EqualTo("policy"));
    }

    [Test]
    public async Task BalanceUsesOriginalRegistersAndRejectsChangedBudgets()
    {
        const String file = "dc-session-40min-winter-heating.json";
        FileInfo[] inputs = [new(file,ReadBinaryFixture("CTR-EV/"+file),"application/json")];
        var policy = new cloud.charging.open.chargy.EV.BalancePolicy("120 Wh","2","independent");
        var report = await Report.Create(inputs,ValidationRules.Default,balance:policy);
        Assert.That(report.Version, Is.EqualTo(4));
        var json = report.ToJSON();
        var charge = json["sessions"]![0]!["energyBalances"]!["charge"]!;
        Assert.That((String?)charge["calibration"]!["verification"], Is.EqualTo("notEvaluated"));
        // The fixture measures at the inlet: its cable loss estimate is unsigned, so no budget exists (ChargyCore.TS 8420106).
        Assert.That(charge["budget"]!["terms"]!.Count(), Is.Zero);
        Assert.That((String?)charge["budget"]!["reason"], Is.EqualTo("BALANCE_UNAVAILABLE"));
        var log = VerificationDecisionLog.Create(report);
        Assert.That(System.Text.Encoding.UTF8.GetString(log), Does.Contain("Metrology.EnergyBalance"));
        Assert.That(await Report.Read(report.Serialize()).Reproduce(inputs,ValidationRules.Default,policy), Is.True);
        Assert.That(Report.FromMcbor(report.ToMcbor()).Sha256, Is.EqualTo(report.Sha256));
        using var a = ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP384);
        using var b = ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP384);
        var archive = await VerificationEvidencePackage.Create(inputs,new ValidationRules(),DateTimeOffset.UnixEpoch,a,b,policy);
        // evidencePolicySha256 of ChargyCore.TS 0.27.0 for the same policy.
        const String pin = "3b9d9d3d1d7a413a4c458e3fa1c199e8af40a345c80c6ec87262395f3fe22990";
        var replay = await VerificationEvidencePackage.Replay(archive,new EvidenceTrust(EvidenceCose.PublicKey(a),EvidenceCose.PublicKey(b),pin));
        Assert.That(replay.Accepted, Is.True, replay.Failure+" "+replay.Detail);
        // Whether a default is stated or left out makes no difference, neither with local nor with approved options.
        var keys   = new EvidencePackageTrust(EvidenceCose.PublicKey(a),EvidenceCose.PublicKey(b));
        var stated = await VerificationEvidencePackage.Create(inputs,new ValidationRules(),DateTimeOffset.UnixEpoch,a,b,policy with { Correlations = [], Quantization = [] });
        var other  = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(VerificationEvidencePackage.Open(stated,keys).PolicyJSON)));
        Assert.That(other, Is.Not.EqualTo(pin));
        Assert.That((await VerificationEvidencePackage.Reproduce(stated,keys,new() { Rules = new(), Balance = policy })).Reproduced);
        Assert.That((await VerificationEvidencePackage.Reproduce(stated,keys,new() { ApprovedPolicySha256 = other })).Reproduced);
        Assert.That((await VerificationEvidencePackage.Reproduce(archive,keys,new() { ApprovedPolicySha256 = pin })).Reproduced);
        Assert.That((await VerificationEvidencePackage.Reproduce(archive,keys,new() { Rules = new(), Balance = policy with { Tolerance = "121 Wh" } })).PolicyMatches, Is.False);
        charge["budget"]!["varianceJoulesSquared"] = "999999999";
        Assert.Throws<InvalidDataException>(() => Report.Read(org.GraphDefined.Vanaheimr.Illias.CanonicalJSON.ToUTF8Bytes(json)));
    }

    private static readonly cloud.charging.open.chargy.EV.BalancePolicy ReferencePolicy =
        new("120 Wh","2","independent",AlignmentUncertainty:"1 Wh");

    private static async Task<Report> FullSessionReport(cloud.charging.open.chargy.EV.BalancePolicy policy)
    {
        const String file = "full-session-ctr-ev.json";
        FileInfo[] inputs = [new(file,ReadBinaryFixture("CTR-EV/"+file),"application/json")];
        return await Report.Create(inputs,new ValidationRules(),DateTimeOffset.UnixEpoch,policy);
    }

    /// <summary>The report with the charge budget a reference meter would yield for the same readings.</summary>
    private static JObject WithReferenceBudget(Report report, params cloud.charging.open.chargy.EV.BalanceTerm[] extra)
    {
        var json = report.ToJSON();
        var policy = json["policy"]!["energyBalance"]!.ToObject<cloud.charging.open.chargy.EV.BalancePolicy>()!;
        cloud.charging.open.chargy.EV.BalanceTerm Vehicle(String id, String sign, String energy, String source)
            => new(id,sign,energy,"360000 J","2",source);
        json["sessions"]![0]!["energyBalances"]!["charge"]!["budget"] = cloud.charging.open.chargy.EV.MeasurementUncertainty.Json(
            cloud.charging.open.chargy.EV.MeasurementUncertainty.CalculateEnergyBalance([
                new("station.begin","-","3600000000 J",null,"1",null),
                new("station.end","+","3690000000 J",null,"1",null),
                Vehicle("vehicle.begin","+","172800000000 J","(48000.000 ±0.100) kWh, k=2"),
                Vehicle("vehicle.end","-","172889640000 J","(48024.900 ±0.100) kWh, k=2"),
                new("alignment","+","0 J",policy.AlignmentUncertainty,"1",null),
                .. extra
            ],policy));
        return json;
    }

    private static Report Read(JObject json) => Report.Read(org.GraphDefined.Vanaheimr.Illias.CanonicalJSON.ToUTF8Bytes(json));

    [Test]
    public async Task InletBudgetStaysOpenWithoutUnsignedLosses()
    {
        var report = await FullSessionReport(ReferencePolicy);
        var budget = Report.FromMcbor(report.ToMcbor()).ToJSON()["sessions"]![0]!["energyBalances"]!["charge"]!["budget"]!;
        Assert.Multiple(() => {
            Assert.That(budget["terms"]!.Count(), Is.Zero);
            Assert.That(budget["residual"]!.Type, Is.EqualTo(JTokenType.Null));
            Assert.That(budget["varianceJoulesSquared"]!.Type, Is.EqualTo(JTokenType.Null));
            Assert.That((String?)budget["decision"], Is.EqualTo("notEvaluated"));
            Assert.That((String?)budget["reason"], Is.EqualTo("BALANCE_UNAVAILABLE"));
        });
    }

    [Test]
    public async Task V4AcceptsStationAndVehicleTermsOnlyWithoutStationUncertainty()
    {
        var report = await FullSessionReport(ReferencePolicy);
        var json = WithReferenceBudget(report);
        var read = Read(json);
        var budget = read.ToJSON()["sessions"]![0]!["energyBalances"]!["charge"]!["budget"]!;
        Assert.That((String?)budget["residual"], Is.EqualTo("360000 J"));
        Assert.That((String?)budget["decision"], Is.EqualTo("notEvaluated"));
        Assert.That((String?)budget["reason"], Is.EqualTo("UNCERTAINTY_UNAVAILABLE"));
        // The 34 significant digits of an exact budget survive Metrological CBOR.
        Assert.That(Report.FromMcbor(read.ToMcbor()).Serialize(), Is.EqualTo(read.Serialize()));

        // A report may not claim an uncertainty for a station endpoint: no meter signature covers one.
        var injected = (JObject)json.DeepClone();
        var station = injected["sessions"]![0]!["energyBalances"]!["charge"]!["budget"]!["terms"]![0]!;
        station["source"] = "0.050 kWh";
        station["uncertainty"] = "0.050 kWh";
        Assert.Throws<InvalidDataException>(() => Read(injected));

        // An unsigned loss estimate may not reappear as a budget term.
        Assert.Throws<InvalidDataException>(() => Read(WithReferenceBudget(report,
            new cloud.charging.open.chargy.EV.BalanceTerm("estimatedCableLoss","-","360000 J","180000 J","2","(0.100 ±0.050) kWh, k=2"))));

        foreach (var change in new Action<JToken>[] {
            terms => terms[2]!["id"] = "vehicle.end",
            terms => terms[2]!["source"] = "(48000.000 ±0.100) kWh, k=3",
            terms => terms[4]!["uncertainty"] = "0 Wh"
        })
        {
            var changed = (JObject)json.DeepClone();
            change(changed["sessions"]![0]!["energyBalances"]!["charge"]!["budget"]!["terms"]!);
            Assert.Throws<InvalidDataException>(() => Read(changed));
        }
    }

    [Test]
    public async Task V4RefusesAnImplicitZeroTimeContribution()
    {
        var report = await FullSessionReport(new("120 Wh","2","independent"));
        var budget = Read(WithReferenceBudget(report)).ToJSON()["sessions"]![0]!["energyBalances"]!["charge"]!["budget"]!;
        Assert.That((String?)budget["reason"], Is.EqualTo("ALIGNMENT_UNCERTAINTY_UNAVAILABLE"));
    }
}
