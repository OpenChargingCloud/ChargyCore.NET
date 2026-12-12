using System.Security.Cryptography;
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
        Assert.That(charge["budget"]!["terms"]!.Count(), Is.GreaterThanOrEqualTo(4));
        var log = VerificationDecisionLog.Create(report);
        Assert.That(System.Text.Encoding.UTF8.GetString(log), Does.Contain("Metrology.EnergyBalance"));
        Assert.That(await Report.Read(report.Serialize()).Reproduce(inputs,ValidationRules.Default,policy), Is.True);
        Assert.That(Report.FromMcbor(report.ToMcbor()).Sha256, Is.EqualTo(report.Sha256));
        using var a = ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP384);
        using var b = ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP384);
        var archive = await VerificationEvidencePackage.Create(inputs,new ValidationRules(),DateTimeOffset.UnixEpoch,a,b,policy);
        var replay = await VerificationEvidencePackage.Replay(archive,new EvidenceTrust(EvidenceCose.PublicKey(a),EvidenceCose.PublicKey(b),
            "b9129254a8b2fbdb12fe34917c2d3eb8c48bbbae8667cd9dbcf79e64ca95cd27"));
        Assert.That(replay.Accepted, Is.True, replay.Failure+" "+replay.Detail);
        charge["budget"]!["varianceJoulesSquared"] = "999999999";
        Assert.Throws<InvalidDataException>(() => Report.Read(org.GraphDefined.Vanaheimr.Illias.CanonicalJSON.ToUTF8Bytes(json)));
    }

    [Test]
    public async Task CborRetainsAll34SignificantUncertaintyDigits()
    {
        const String file = "full-session-ctr-ev.json";
        FileInfo[] inputs = [new(file,ReadBinaryFixture("CTR-EV/"+file),"application/json")];
        var policy = new cloud.charging.open.chargy.EV.BalancePolicy("120 Wh","2","independent",AlignmentUncertainty:"1 Wh");
        var report = await Report.Create(inputs,new ValidationRules(),DateTimeOffset.UnixEpoch,policy);
        var decoded = Report.FromMcbor(report.ToMcbor());
        Assert.That(decoded.Serialize(), Is.EqualTo(report.Serialize()));
        var budget = decoded.ToJSON()["sessions"]![0]!["energyBalances"]!["charge"]!["budget"]!;
        // 4 x (50 Wh)^2 + (25 Wh)^2 + (1 Wh)^2. The conversion factor to J² is 3600².
        Assert.That((String?)budget["varianceJoulesSquared"], Is.EqualTo("137712960000"));
        Assert.That((String?)budget["expandedUncertainty"], Is.EqualTo("742193.9369194550352366409243863638 J"));
    }
}
