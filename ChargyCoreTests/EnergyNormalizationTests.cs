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

    // tests/EnergyNormalization.tests.ts:37: the DLMS code beside a unit never changes what the unit says.
    [TestCase("Wh",         30, "3600")]
    [TestCase("WATT_HOUR",  30, "3600")]
    [TestCase("kWh",        30, "3600000")]
    [TestCase("MWh",        30, "3600000000")]
    [TestCase("mWh",        30, "3.6")]
    [TestCase("J",          22, "1")]
    [TestCase("kJ",         25, "1000")]
    [TestCase("MJ",         25, "1000000")]
    [TestCase("mJ",         25, "0.001")]
    [TestCase(null,         30, "3600")]
    [TestCase(null,         22, "1")]
    [TestCase(null,         25, "1")]
    public void ConvertsEveryEnergyUnitWithItsDLMSCode(String? unit, Int32 code, String joules)
        => Assert.That(EnergyQuantities.StationEnergyJoules("1", unit, 0, code)?.ToFixed(), Is.EqualTo(joules));

    [TestCase(null,   null, "ENERGY_UNIT_MISSING")]
    [TestCase("",     null, "ENERGY_UNIT_MISSING")]
    [TestCase("mwh",  30,   "ENERGY_UNIT_AMBIGUOUS")]
    [TestCase("mj",   25,   "ENERGY_UNIT_AMBIGUOUS")]
    [TestCase("W",    30,   "ENERGY_UNIT_UNKNOWN")]
    [TestCase("kWh",  27,   "ENERGY_UNIT_UNKNOWN")]
    [TestCase("J",    30,   "ENERGY_UNIT_CONFLICT")]
    [TestCase("Wh",   25,   "ENERGY_UNIT_CONFLICT")]
    public void SaysWhatIsWrongWithAUnit(String? unit, Int32? code, String issue)
    {
        Assert.That(EnergyQuantities.NormalizeEnergy("1", unit, 0, code).Issue,     Is.EqualTo(issue));
        Assert.That(EnergyQuantities.StationEnergyJoules("1", unit, 0, code),     Is.Null);
    }

    private static JObject Register(JToken scale, params String[] values)
        => new() { ["energyMeterId"] = "test", ["name"] = "ENERGY_TOTAL", ["obis"] = "1-0:1.8.0", ["scale"] = scale, ["unit"] = "WATT_HOUR", ["unitEncoded"] = 30,
                   ["values"] = new JArray(values.Select(value => new JObject { ["timestamp"] = "2026-01-01T00:00:00Z", ["value"] = value })) };

    // tests/EnergyNormalization.tests.ts:56.
    [Test]
    public void SubtractsExactlyAndAppliesTheScaleOnce()
    {
        var n       = new String('9', 220);
        var values  = new[] { n + ".000000001", n + ".000000002" };
        var scaled  = Register(-1, values);
        scaled["alreadyScaled"] = true;
        var fraction = Register(0.5, values);
        Assert.Multiple(() => {
            Assert.That(EnergyQuantities.StationDeltaEnergy(new(), Register(-1, values)).Joules?.ToFixed(),                     Is.EqualTo("0.00000036"));
            Assert.That(EnergyQuantities.StationDeltaEnergy(new(), Register( 2, values)).Joules?.ToFixed(),                     Is.EqualTo("0.00036"));
            Assert.That(EnergyQuantities.StationDeltaEnergy(new(), scaled).Joules?.ToFixed(),                                   Is.EqualTo("0.0000036"));
            Assert.That(EnergyQuantities.StationReadingEnergy(new(), fraction, (JObject) fraction["values"]![1]!).Issue,        Is.EqualTo("ENERGY_INVALID_SCALE"));
            // One reading that is no number stands between two that are. It is not skipped.
            Assert.That(EnergyQuantities.StationDeltaEnergy(new(), Register(-1, values[0], "NaN", values[1])).Issue,            Is.EqualTo("ENERGY_INVALID_VALUE"));
            Assert.That(EnergyQuantities.StationDeltaEnergy(new(), Register(-1, values[0], "NaN", values[1])).Joules,           Is.Null);
        });
    }

    [Test]
    public void AnEnergyOutsideTheBoundsOfMetrologicalCBORIsNone()
    {
        var digits   = EnergyQuantities.MaxMantissaDigits;
        var exponent = EnergyQuantities.MaxDecimalExponent;
        Assert.Multiple(() => {
            Assert.That(EnergyQuantities.StationEnergyJoules("1", "J", 0)?.ToFixed(),                       Is.EqualTo("1"));
            Assert.That(EnergyQuantities.StationEnergyJoules("1", "J", exponent + 1),                       Is.Null);
            Assert.That(EnergyQuantities.StationEnergyJoules(new String('9', digits),     "J",  0),         Is.Not.Null);
            Assert.That(EnergyQuantities.StationEnergyJoules(new String('9', digits + 1), "J",  0),         Is.Null);
            Assert.That(EnergyQuantities.StationEnergyJoules(new String('9', digits),     "Wh", 0),         Is.Null);
            Assert.That(EnergyQuantities.StationEnergyJoules("1", "mJ", -exponent),                         Is.Null);
            Assert.That(EnergyQuantities.StationEnergyJoules("NaN", "Wh", 0),                               Is.Null);
        });
    }

    // tests/EnergyNormalization.tests.ts:100.
    [Test]
    public async Task TheUnitOfTheLastReadingIsCheckedOnItsOwn()
    {
        var json    = ReadTextFixture("chargeIT/chargeIT-Testdata-02.chargy");
        var last    = json.LastIndexOf("WATT_HOUR", StringComparison.Ordinal);
        var report  = await Audit.VerificationReport.Create([ new FileInfo("test.chargy", System.Text.Encoding.UTF8.GetBytes(json[..last] + "kWh" + json[(last + 9)..])) ], ValidationRules.Default);
        var series  = report.ToJSON()["sessions"]!.Single()["measurements"]!.Single();
        Assert.Multiple(() => {
            Assert.That((String?) series["readings"]![0]!["energy"],                    Is.EqualTo("39701160 J"));
            Assert.That(series["readings"]![1]!["errorCodes"]!.Values<String>(),        Does.Contain("ENERGY_UNIT_CONFLICT"));
            Assert.That(series["energyDelta"]!.Type,                                    Is.EqualTo(JTokenType.Null));
        });
    }

    // tests/EnergyNormalization.tests.ts:113.
    [TestCase("WATT_HOUR", "EV_CONFIRMATION_ORIGINAL_UNAVAILABLE")]
    [TestCase("J",         "EV_CONFIRMATION_STATION_READING_NOT_FOUND")]
    public void AConfirmationNeverMatchesAReadingWhoseUnitsDisagree(String unit, String code)
    {
        var station = Register(-1, "6484");
        station["energyMeterId"] = "meter";
        station["unit"]          = unit;
        var confirmation = new JObject {
            ["@id"] = "confirmation", ["timestamp"] = "2026-01-01T00:00:00Z", ["decision"] = "accepted",
            ["stationReadingRef"] = new JObject { ["energyMeterId"] = "meter", ["reading"] = "2334240 J", ["timestamp"] = "2026-01-01T00:00:00Z",
                                                  ["rawPayloadHash"] = "sha256:" + new String('0', 64) }
        };
        var session = new JObject { ["@id"] = "test", ["measurements"] = new JArray(station), ["evConfirmations"] = new JArray(confirmation) };
        var result  = EVMeasurementVerification.VerifySessionEVData(session, new JObject());
        Assert.That(result!.EVConfirmationResults!.Single().Findings.Select(finding => finding.Code), Does.Contain(code));
    }
}
