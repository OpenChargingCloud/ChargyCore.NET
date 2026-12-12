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
}
