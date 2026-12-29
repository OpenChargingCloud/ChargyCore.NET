using System.Security.Cryptography;
using System.Text;

using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.Audit;
using cloud.charging.open.chargy.Crypto;
using cloud.charging.open.chargy.EV;

using org.GraphDefined.Vanaheimr.DCC;

using static cloud.charging.open.chargy.tests.EV.DCCVerificationTests;
using Report = cloud.charging.open.chargy.Audit.VerificationReport;

namespace cloud.charging.open.chargy.tests;

/// <summary>Reports v5 and v6 and evidence packages with calibration certificates, as in ChargyCore.TS 0.27.0.</summary>
[TestFixture]
public class DCCReportTests : AChargyTests
{

    private static readonly ValidationRules Rules = new(EnergyBalance: Policy);

    private static Task<Report> Create(FileInfo[] files, ValidationRules rules, String scenario, DCCTrustPolicy? trust, Int32? target = null)
        => Report.CreateCore(files, rules, null, null, null, null, Pins(scenario), trust, target);

    private static Task<Boolean> Reproduce(Report report, FileInfo[] files, ValidationRules rules, String scenario, DCCTrustPolicy? trust)
        => ReproduceCore(report, files, rules, scenario, trust);

    private static async Task<Boolean> ReproduceCore(Report report, FileInfo[] files, ValidationRules rules, String scenario, DCCTrustPolicy? trust)
        => (await Create(files, rules, scenario, trust, report.Version)).Serialize().SequenceEqual(report.Serialize());

    private static Report Read(JObject json) => Report.Read(AuditEncoding.Json(json));

    [Test]
    public async Task Version6_IsReproducibleAndIndexedByTheDecisionLog()
    {
        var report  = await Create(OverbillingFiles, Rules, Overbilling, Trust(Overbilling));
        var dcc     = report.ToJSON()["sessions"]![0]!["dccVerification"]!;
        var log     = ChargyLib.ParseJSON(Encoding.UTF8.GetString(VerificationDecisionLog.Create(report)));
        var checks  = log["decisions"]!.Where(d => (String?) d["ruleId"] == "DCC.Certificate").ToArray();
        var balance = log["decisions"]!.Single(d => (String?) d["ruleId"] == "Metrology.EnergyBalance");
        var again   = await Reproduce(report, OverbillingFiles, Rules, Overbilling, Trust(Overbilling));
        Assert.Multiple(() => {
            Assert.That(report.Version,                                                         Is.EqualTo(6));
            Assert.That(again);
            Assert.That((String?) dcc["status"],                                                Is.EqualTo("warning"));
            Assert.That(dcc["declaredMeters"]!.Count(),                                         Is.EqualTo(2));
            Assert.That((String?) dcc["meters"]![0]!["contentBasis"],                           Is.EqualTo("authenticated"));
            Assert.That((String?) dcc["balances"]!["charge"]!["budget"]!["expandedUncertainty"], Is.EqualTo("648000 J"));
            Assert.That((String?) log["@context"],                                              Does.EndWith("/v2"));
            Assert.That(checks,                                                                 Has.Length.EqualTo(2));
            Assert.That((String?) checks[0]["result"],                                          Is.EqualTo("verified"));
            Assert.That((String?) balance["result"],                                            Is.EqualTo("nonConforming"));
            Assert.That(balance["evidence"]!.Values<String>(),                                  Does.Contain("/policy/dccTrustSha256"));
            Assert.That(Report.FromMcbor(report.ToMcbor()).Serialize(),                         Is.EqualTo(report.Serialize()));
        });
    }

    /// <summary>ChargyCore.TS 0e69ad4: without a document the values are placeholders, frozen with the formats v6 and v7.</summary>
    [Test]
    public async Task MissingCertificate_HasFixedPlaceholdersAndKeepsTheDeclaredDigest()
    {

        var report = await Report.Create([ OverbillingFiles[0] ], ValidationRules.Default);
        var dcc    = report.ToJSON()["sessions"]![0]!["dccVerification"]!;
        Assert.That(report.Version, Is.EqualTo(6));

        // The record declares a digest for both meters. That is where a reader finds it.
        Assert.That(dcc["declaredMeters"]!.Select(m => (String?) m["meterId"]+" "+(String?) m["dccHash"]), Is.EqualTo(new[] {
            StationMeter+" sha256:"+Station.SHA256Hex,
            InletMeter  +" sha256:"+Inlet.  SHA256Hex
        }));

        var expected = JObject.Parse("""
            { "status": "missing-certificate", "trusted": false, "contentBasis": "unauthenticated", "sha256": null,
              "binding": "undeclared", "schema": "invalid", "signature": "notCheckable",
              "signatureAlgorithms": [], "uncertaintyConsistent": true }
            """);
        Assert.That(dcc["meters"]!.Count(), Is.EqualTo(2));
        foreach (var meter in dcc["meters"]!)
        {
            foreach (var (name, value) in expected)
                Assert.That(JToken.DeepEquals(meter[name], value), $"{name}: {meter[name]}");
            Assert.That(meter["findingCodes"]!.Values<String>(), Does.Contain("DCC_CERTIFICATE_MISSING"));
        }

        // The decision log names the missing certificate, not one of the placeholders.
        var log = ChargyLib.ParseJSON(Encoding.UTF8.GetString(VerificationDecisionLog.Create(report)));
        Assert.That(log["decisions"]!.Where(d => (String?) d["ruleId"] == "DCC.Certificate").Select(d => (String?) d["result"]),
                    Is.EqualTo(new[] { "missing-certificate", "missing-certificate" }));

    }

    [Test]
    public async Task Version6_WithoutABalancePolicy()
    {
        var report  = await Create(HPCFiles, ValidationRules.Default, HPC, Trust(HPC));
        var session = report.ToJSON()["sessions"]![0]!;
        Assert.That(report.Version,                                                                         Is.EqualTo(6));
        Assert.That(session["energyBalances"],                                                              Is.Null);
        Assert.That((String?) session["dccVerification"]!["connectorCheck"]!["peakExcessHeatPowerWatts"],   Is.EqualTo("864 W"));
        Assert.That((String?) session["dccVerification"]!["connectorCheck"]!["estimatedUncompensatedLossKWh"], Is.EqualTo("0.432 kWh"));
    }

    [Test]
    public async Task Version5_FromAnArchiveIsReadReplayedAndLoggedAsVersion1()
    {
        var json = (await Create(OverbillingFiles, Rules, Overbilling, Trust(Overbilling))).ToJSON();
        json["@context"] = ((String) json["@context"]!)[..^1]+"5";
        var dcc = (JObject) json["sessions"]![0]!["dccVerification"]!;
        dcc.Remove("declaredMeters");
        foreach (var meter in dcc["meters"]!.Cast<JObject>())
            foreach (var name in new[] { "binding", "schema", "signature", "signer", "contentBasis" })
                meter.Remove(name);
        var archived = Read(json);
        var log      = Encoding.UTF8.GetString(VerificationDecisionLog.Create(archived));
        Assert.That(archived.Version, Is.EqualTo(5));
        Assert.That(log, Does.Contain("verificationDecisionLog/v1").And.Not.Contain("DCC.Certificate"));
        Assert.That(await Reproduce(archived, OverbillingFiles, Rules, Overbilling, Trust(Overbilling)));

        dcc["meters"]![0]!["status"] = "expired";
        Assert.Throws<InvalidDataException>(() => Read(json));
    }

    [Test]
    public async Task Version4_FromAnArchiveIsNotUpgradedByCertificates()
    {
        FileInfo[] files = [ OverbillingFiles[0] ];
        Assert.That((await Create(files, Rules, Overbilling, null)).Version, Is.EqualTo(6));
        var archived = await Create(files, Rules, Overbilling, null, 4);
        Assert.That(archived.Version, Is.EqualTo(4));
        Assert.That(archived.ToJSON()["policy"]!["dccTrustSha256"], Is.Null);
        Assert.That(archived.ToJSON()["sessions"]![0]!["evFindingCodes"]!.Values<String>().Any(code => code!.StartsWith("DCC_", StringComparison.Ordinal)), Is.False);

        // The same as for a record that never mentioned a certificate.
        var clean = JSON(Overbilling+"/session.json");
        foreach (var meter in clean.Descendants().OfType<JObject>().Where(item => item["dccHash"] is not null).ToArray()) { meter.Remove("dccHash"); meter.Remove("dccUrl"); }
        var plain = await Create([ File("clean.json", clean) ], Rules, Overbilling, null);
        Assert.That(plain.Version, Is.EqualTo(4));
        Assert.That(JToken.DeepEquals(archived.ToJSON()["sessions"]![0]!["dimensions"], plain.ToJSON()["sessions"]![0]!["dimensions"]));
        Assert.That(await Reproduce(archived, files, Rules, Overbilling, null));
    }

    [TestCase("budget")]
    [TestCase("status")]
    [TestCase("duplicate meter")]
    [TestCase("duplicate declaration")]
    [TestCase("digest")]
    [TestCase("uncertainty")]
    [TestCase("authenticated without a signer")]
    [TestCase("missing but valid")]
    [TestCase("not checkable")]
    [TestCase("untrusted balance")]
    [TestCase("unknown meter")]
    [TestCase("no meters")]
    public async Task ContradictoryReportsAreRejected(String change)
    {
        var json  = (await Create(OverbillingFiles, Rules, Overbilling, Trust(Overbilling))).ToJSON();
        Assert.DoesNotThrow(() => Read(json));
        var dcc   = json["sessions"]![0]!["dccVerification"]!;
        var meter = dcc["meters"]![0]!;
        var balances = dcc["balances"]!;
        switch (change)
        {
            case "budget":                balances["charge"]!["budget"]!["decision"] = "conforming"; break;
            case "status":                meter["status"] = "expired"; break;
            case "duplicate meter":       ((JArray) dcc["meters"]!).Add(meter.DeepClone()); break;
            case "duplicate declaration": ((JArray) dcc["declaredMeters"]!).Add(dcc["declaredMeters"]![0]!.DeepClone()); break;
            case "digest":                meter["sha256"] = null; break;
            case "uncertainty":           meter["uncertaintyConsistent"] = false; break;
            case "authenticated without a signer":
                meter["status"] = "untrusted-signer"; meter["trusted"] = false; meter["signer"] = "noTrustAnchors"; balances["charge"] = null; break;
            case "missing but valid":
                meter["status"] = "missing-certificate"; meter["trusted"] = false; meter["sha256"] = null; meter["signature"] = "unsigned";
                meter["signer"] = "noTrustAnchors"; meter["contentBasis"] = "unauthenticated"; balances["charge"] = null; break;
            case "not checkable":         meter["signature"] = "notCheckable"; break;
            case "untrusted balance":     balances["charge"]!["stationDCCTrusted"] = false; break;
            case "unknown meter":         balances["charge"]!["stationMeterId"] = "UNKNOWN-METER"; break;
            case "no meters":             dcc["meters"] = new JArray(); balances["charge"] = null; dcc["status"] = "verified"; break;
        }
        Assert.Throws<InvalidDataException>(() => Read(json));
    }

    [Test]
    public async Task EvidencePackage_ReplaysWithTheApprovedLaboratories()
    {

        using var key = ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP384);
        var trust  = new EvidencePackageTrust(EvidenceCose.PublicKey(key), EvidenceCose.PublicKey(key));
        var bytes  = await VerificationEvidencePackage.Create(OverbillingFiles, new EvidencePackageOptions {
            Rules = Rules, DCCTrust = Trust(Overbilling), ManifestKey = key, ReportKey = key
        });
        var opened = VerificationEvidencePackage.Open(bytes, trust);
        var pin    = AuditEncoding.Digest(Encoding.UTF8.GetBytes(opened.PolicyJSON));
        Assert.That(opened.Report.Version, Is.EqualTo(6));
        Assert.That(opened.PolicyJSON, Does.Contain("\"dccTrust\""));

        async Task<EvidenceReproduction> Replay(EvidenceReplayOptions options) => await VerificationEvidencePackage.Reproduce(bytes, trust, options);
        var local   = new EvidenceReplayOptions { Rules = Rules, DCCTrust = Trust(Overbilling) };
        var younger = Trust(Overbilling) with { MaxCalibrationAgeDays = 30 };
        Assert.That((await Replay(local)).Reproduced);
        Assert.That((await Replay(new() { ApprovedPolicySha256 = pin })).Reproduced);
        Assert.That((await Replay(new())).Reproduced, Is.False);
        Assert.That((await Replay(local with { DCCTrust = younger })).ReportMatches, Is.False);

        var archive = await VerificationEvidencePackage.CreateCore(OverbillingFiles, Rules, DateTimeOffset.UnixEpoch, key, key, dccTrust: Trust(Overbilling));
        var policy  = AuditEncoding.Digest(Encoding.UTF8.GetBytes(VerificationEvidencePackage.Open(archive, trust).PolicyJSON));
        var replay  = await VerificationEvidencePackage.Replay(archive, new EvidenceTrust(trust.ManifestKey!, trust.ReportKey!, policy));
        Assert.That(replay.Accepted, replay.Failure+" "+replay.Detail);

    }

    [Test]
    public async Task EvidencePackage_ReplaysWithTheApprovedEVPins()
    {

        using var key = ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP384);
        var trust  = new EvidencePackageTrust(EvidenceCose.PublicKey(key), EvidenceCose.PublicKey(key));
        // One pin with every optional member. Its meters are the ones of the record, so it still counts.
        var pins   = Pins(Overbilling).Select((pin, i) => i > 0 ? pin : new DocumentPublicKey(pin.Algorithm, pin.Encodings, pin.Value, pin.KeyUsage) {
                         Id = pin.Id, Subject = pin.Subject, Source = pin.Source, CertificateRole = "oem-measurement", EnergyMeterIds = [ InletMeter ]
                     }).ToArray();
        Assert.That(pins, Is.Not.Empty);

        async Task<(Byte[] Bytes, JObject Policy, String Pin)> Package(IReadOnlyList<DocumentPublicKey>? evPublicKeys)
        {
            var bytes = await VerificationEvidencePackage.Create(OverbillingFiles, new EvidencePackageOptions {
                Rules = Rules, DCCTrust = Trust(Overbilling), EVPublicKeys = evPublicKeys, ManifestKey = key, ReportKey = key
            });
            var json  = VerificationEvidencePackage.Open(bytes, trust).PolicyJSON;
            return (bytes, ChargyLib.ParseJSON(json), AuditEncoding.Digest(Encoding.UTF8.GetBytes(json)));
        }

        var pinned = await Package(pins);
        var none   = await Package([]);
        var open   = await Package(null);
        Assert.That((String?) pinned.Policy["evPublicKeys"]![0]!["energyMeterIds"]![0], Is.EqualTo(InletMeter));

        // No pin at all is something else than pinning nothing: only the first asks the record for its keys.
        foreach (var package in new[] { pinned, none, open })
        {
            var replay = await VerificationEvidencePackage.Reproduce(package.Bytes, trust, new() { ApprovedPolicySha256 = package.Pin });
            Assert.That(replay.Reproduced, String.Join(' ', replay.Differences));
        }

        Assert.That(new[] { pinned.Pin, none.Pin, open.Pin }, Is.Unique);
        await Assert.ThrowsAsync<InvalidDataException>(() => VerificationEvidencePackage.Reproduce(pinned.Bytes, trust, new() { ApprovedPolicySha256 = open.Pin }));

    }

    [TestCase("""{ "algorithm": "ECDSA-secp256r1", "encodings": [ "hex" ], "value": "00", "keyUsage": [], "validUntil": "2020-01-01" }""")]
    [TestCase("""{ "algorithm": "ECDSA-secp256r1", "encodings": [ "hex" ], "value": "00" }""")]
    [TestCase("""{ "algorithm": "ECDSA-secp256r1", "encodings": "hex", "value": "00", "keyUsage": [] }""")]
    [TestCase("""{ "algorithm": "ECDSA-secp256r1", "encodings": [ "hex" ], "value": 0, "keyUsage": [] }""")]
    [TestCase("""{ "algorithm": "ECDSA-secp256r1", "encodings": [ "hex" ], "value": "00", "keyUsage": [], "energyMeterIds": null }""")]
    [TestCase("""{ "algorithm": "ECDSA-secp256r1", "encodings": [ "hex" ], "value": "00", "keyUsage": [], "subject": 7 }""")]
    [TestCase("\"key\"")]
    public void ArchivedEVPins_AreReadStrictly(String pin)
        => Assert.Throws<InvalidDataException>(() => Report.EVPinsFromJSON(JArray.Parse("["+pin+"]")));

    [Test]
    public async Task EvidencePackage_CarriesABinaryCertificateInItsPolicy()
    {
        using var laboratory = DCCPortableEdDsa.GenerateKey();
        using var key        = ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP384);
        var mcbor    = UnsignedCertificate(new(HPCFiles[1].Data.ToArray())).SignToMcborBytes(laboratory);
        var document = JSON(HPC+"/session.json");
        ((JObject) document["chargingStations"]![0]!["energyMeters"]![0]!).Remove("dccHash");
        var trust    = new EvidencePackageTrust(EvidenceCose.PublicKey(key), EvidenceCose.PublicKey(key));
        var bytes    = await VerificationEvidencePackage.Create([ File("session.json", document) ], new EvidencePackageOptions {
            DCCTrust = Only(laboratory) with { Certificates = [ new(mcbor, "hpc.mcbor") ] }, ManifestKey = key, ReportKey = key
        });
        var opened   = VerificationEvidencePackage.Open(bytes, trust);
        var dcc      = opened.Report.ToJSON()["sessions"]![0]!["dccVerification"]!;
        Assert.That((String?) dcc["meters"]![0]!["status"], Is.EqualTo("verified"));
        Assert.That((String?) dcc["connectorCheck"]!["peakExcessHeatPowerWatts"], Is.EqualTo("864 W"));
        var pin = AuditEncoding.Digest(Encoding.UTF8.GetBytes(opened.PolicyJSON));
        Assert.That((await VerificationEvidencePackage.Reproduce(bytes, trust, new() { ApprovedPolicySha256 = pin })).Reproduced);
    }

    // CHARGY-INV-014: the oracle is computed by hand. The calibration ended 208 days before the session did, the residual is
    // 0.7 kWh, and the variances are 136890² + 180000² and 133110² + 180000² J².
    [TestCase(100,  207)]
    [TestCase(100,  208)]
    [TestCase(565,  400)]
    [TestCase(700,  400)]
    [TestCase(825,  208)]
    [TestCase(826,  208)]
    [TestCase(1500, 50)]
    [TestCase(1500, 300)]
    public async Task CalibrationAgeAndToleranceDecideTheBalance(Int32 toleranceWh, Int32 days)
    {
        var rules  = new ValidationRules(EnergyBalance: new(toleranceWh+" Wh", "2", "independent"));
        var trust  = Trust(V2G) with { MaxCalibrationAgeDays = days };
        var report = await Create(V2GFiles, rules, V2G, trust);
        foreach (var (direction, variance) in new[] { ("charge", 51138872100L), ("discharge", 50118272100L) })
        {
            var balance  = report.ToJSON()["sessions"]![0]!["dccVerification"]!["balances"]![direction]!;
            var margin   = toleranceWh*3600L - 2520000L;
            var decision = margin >= 0 && margin*margin >= 4*variance ? "conforming" : margin < 0 && margin*margin > 4*variance ? "nonConforming" : "indeterminate";
            Assert.That((Boolean) balance["stationDCCTrusted"]!,        Is.EqualTo(days >= 208));
            Assert.That((String?) balance["budget"]!["decision"],       Is.EqualTo(days >= 208 ? decision : "notEvaluated"));
        }
        FileInfo[] altered = [ V2GFiles[0], new(V2GFiles[1].Name, (Byte[]) [ .. V2GFiles[1].Data.ToArray(), 0x0a ], V2GFiles[1].Type) ];
        Assert.That(await Reproduce(report, V2GFiles, rules, V2G, trust));
        Assert.That(await Reproduce(report, altered,  rules, V2G, trust), Is.False);
    }

}
