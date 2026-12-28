using Newtonsoft.Json.Linq;
using cloud.charging.open.chargy.EV;

namespace cloud.charging.open.chargy.tests;

[TestFixture]
public class EnergyNormalizationTests : AChargyTests
{
    [TestCase(">", false)]
    [TestCase(">=", true)]
    [TestCase("<", false)]
    [TestCase("<=", true)]
    [TestCase("=", true)]
    [TestCase("==", true)]
    public async Task ExclusionLeavesBothReadingsValid(String op, Boolean excluded)
    {
        Assert.That(ValidationRuleOperatorExtensions.TryParse(op, out var comparison), Is.True);
        var record = (ChargeTransparencyRecord) await VerifyFixtures(["chargeIT/chargeIT-Testdata-02.chargy"],
            new ValidationRules(new EnergyValidationRule(comparison, 648.4m, "Wh", SeverityLevel.Low)));
        var session = record.ChargingSessions.Single();
        var dimensions = session.Dimensions!;
        Assert.That(session.Measurements.Single().Values.Select(v => v.Value), Is.EqualTo(new Decimal[] { 110281, 116765 }));
        Assert.That(dimensions.Registers.Single().Delta.Joules?.ToFixed(), Is.EqualTo("2334240"));
        Assert.That(dimensions.TotalEnergyPlausibility, Is.EqualTo(excluded ? "implausible" : "plausible"));
        Assert.That(dimensions.Signature, Is.EqualTo("valid"));
        Assert.That(dimensions.Readings.Select(r => r.Outcome), Is.EqualTo(new[] { "valid", "valid" }));
        Assert.That(dimensions.KeyTrust, Is.EqualTo("not-evaluated"));
    }

    [Test]
    public void ConflictHasDiagnosticEvenWhenTheDifferenceIsTiny()
    {
        var n = new String('9', 220);
        var register = new JObject {
            ["unit"] = "J", ["unitEncoded"] = 30, ["scale"] = -1,
            ["values"] = new JArray(new JObject { ["value"] = n + ".000000001" }, new JObject { ["value"] = n + ".000000002" })
        };
        var result = EnergyQuantities.StationDeltaEnergy(new(), register);
        Assert.That(result.Joules, Is.Null);
        Assert.That(result.Issue, Is.EqualTo("ENERGY_UNIT_CONFLICT"));
        register["unitEncoded"] = 25;
        Assert.That(EnergyQuantities.StationDeltaJoules(new(), register)?.ToFixed(), Is.EqualTo("0.0000000001"));
        register["alreadyScaled"] = true;
        Assert.That(EnergyQuantities.StationDeltaJoules(new(), register)?.ToFixed(), Is.EqualTo("0.000000001"));
        register["alreadyScaled"] = "true";
        Assert.That(EnergyQuantities.StationDeltaEnergy(new(), register).Issue, Is.EqualTo("ENERGY_INVALID_SCALE"));
    }

    // The signature holds, but it signs Wh. A reading shown with another unit is not the signed one.
    [Test]
    public async Task ReportsAUnitThatContradictsTheSignedDLMSCodeAndDoesNotCallTheReadingValid()
    {
        var data    = System.Text.Encoding.UTF8.GetBytes(ReadTextFixture("chargeIT/chargeIT-Testdata-02.chargy").Replace("WATT_HOUR", "J"));
        var report  = await Audit.VerificationReport.Create([new FileInfo("contradiction.chargy", data)], ValidationRules.Default);
        var session = report.ToJSON()["sessions"]![0]!;
        var reading = session["measurements"]![0]!["readings"]![0]!;
        Assert.Multiple(() => {
            Assert.That((String?) session["dimensions"]!["verifierStatus"],         Is.EqualTo("InvalidSignature"));
            Assert.That((String?) session["dimensions"]!["signature"],              Is.EqualTo("not-evaluated"));
            Assert.That((String?) session["dimensions"]!["totalEnergyPlausibility"], Is.EqualTo("not-evaluated"));
            Assert.That(JToken.DeepEquals(session["dimensions"]!["readings"], new JObject { ["valid"] = 0, ["invalid"] = 0, ["notEvaluated"] = 2 }), $"{session["dimensions"]}");
            Assert.That(reading["energy"]?.Type,                                    Is.EqualTo(JTokenType.Null));
            Assert.That(reading["errorCodes"]!.Values<String>(),                    Is.EqualTo(new[] { "Verification_UnitDescriptorMismatch", "ENERGY_UNIT_CONFLICT" }));
        });
    }

    [TestCase("1-b:1.8.0", "charge")]
    [TestCase("0100020800FF", "discharge")]
    [TestCase("0:2.8.0", "discharge")]
    [TestCase("2:2.8.0", null)]
    public void DirectedRegisters(String obis, String? direction)
        => Assert.That(EnergyQuantities.StationEnergyDirection(new JObject { ["obis"] = obis }), Is.EqualTo(direction));

    // ChargyCore.TS cd39980: the apps display every reading with one scale,
    // so mixed signed scales are no valid chargeIT data.
    [Test]
    public async Task MixedSignedChargeITScalesAreNoValidChargeITData()
    {
        var json = ReadTextFixture("chargeIT/chargeIT-Testdata-02.chargy");
        var last = json.LastIndexOf("\"scale\": -1", StringComparison.Ordinal);
        Assert.That(last, Is.GreaterThan(0));
        var changed = json[..last] + "\"scale\": 0" + json[(last + "\"scale\": -1".Length)..];
        var result = await Verify([new FileInfo("test.chargy", System.Text.Encoding.UTF8.GetBytes(changed), "application/json")]);
        Assert.That(result, Is.Not.InstanceOf<ChargeTransparencyRecord>());
        Assert.That((result as SessionCryptoResult)?.Status, Is.EqualTo(SessionVerificationResult.InvalidSessionFormat), result.ToString());
    }

    // ChargyCore.TS cd39980: the signed measurement scale is used, never a different one of the reading.
    [Test]
    public void UsesTheSignedMeasurementScaleNeverADifferentOneOfTheReading()
    {
        var session = new JObject { ["@id"] = "emh",
            ["@context"] = "https://open.charging.cloud/contexts/SessionSignatureFormats/EMHCrypt01+json" };
        JObject Meter(Int32 scale) => new() { ["energyMeterId"] = "meter", ["name"] = "ENERGY_TOTAL", ["obis"] = "1-0:1.8.0",
            ["unit"] = "WATT_HOUR", ["unitEncoded"] = 30, ["scale"] = scale, ["values"] = new JArray() };
        JObject Reading(Int32? unitEncoded = null, Int32 scale = -1)
        {
            var reading = new JObject { ["timestamp"] = "2026-01-01T00:00:00Z", ["value"] = "6484" };
            if (unitEncoded is not null)
                reading["emhUnit"] = new JObject { ["unit"] = "WATT_HOUR", ["unitEncoded"] = unitEncoded, ["scale"] = scale };
            return reading;
        }
        Assert.Multiple(() => {
            Assert.That(EnergyQuantities.StationReadingEnergy(session, Meter(-1), Reading()).Joules?.ToFixed(),         Is.EqualTo("2334240"));
            Assert.That(EnergyQuantities.StationReadingEnergy(session, Meter(-1), Reading(30, -1)).Joules?.ToFixed(),   Is.EqualTo("2334240"));
            var changedScale = EnergyQuantities.StationReadingEnergy(session, Meter(0), Reading(30, -1));
            Assert.That(changedScale.Joules,  Is.Null);
            Assert.That(changedScale.Issue,   Is.EqualTo("ENERGY_UNIT_CONFLICT"));
            var changedCode = EnergyQuantities.StationReadingEnergy(session, Meter(-1), Reading(22, -1));
            Assert.That(changedCode.Joules,   Is.Null);
            Assert.That(changedCode.Issue,    Is.EqualTo("ENERGY_UNIT_CONFLICT"));
        });
    }
}
