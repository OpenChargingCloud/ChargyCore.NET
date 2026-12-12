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

    [TestCase("1-b:1.8.0", "charge")]
    [TestCase("0100020800FF", "discharge")]
    [TestCase("0:2.8.0", "discharge")]
    [TestCase("2:2.8.0", null)]
    public void DirectedRegisters(String obis, String? direction)
        => Assert.That(EnergyQuantities.StationEnergyDirection(new JObject { ["obis"] = obis }), Is.EqualTo(direction));
}
