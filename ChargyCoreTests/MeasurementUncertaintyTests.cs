using cloud.charging.open.chargy.EV;
using static cloud.charging.open.chargy.EV.MeasurementUncertainty;

namespace cloud.charging.open.chargy.tests;

[TestFixture]
public class MeasurementUncertaintyTests
{
    private static readonly BalanceTerm[] Terms = [new("begin","-","1000 Wh","10 Wh"),new("end","+","1100 Wh","10 Wh")];
    private static readonly BalancePolicy Rule = new("120 Wh","2","independent",[new("begin","end","0.5")]);

    [TestCase("120 Wh","conforming")]
    [TestCase("119.9999999999999999999999999999999999999 Wh","indeterminate")]
    [TestCase("80 Wh","indeterminate")]
    [TestCase("79.9999999999999999999999999999999999999 Wh","nonConforming")]
    public void GuardBandsAreExact(String tolerance, String decision)
    {
        var result = CalculateEnergyBalance(Terms,Rule with { Tolerance = tolerance });
        Assert.That(result.VarianceJoulesSquared, Is.EqualTo("1296000000"));
        Assert.That(result.ExpandedUncertainty, Is.EqualTo("72000 J"));
        Assert.That(result.Decision, Is.EqualTo(decision));
    }

    [Test]
    public void SharedOffsetCancelsButGainRemains()
    {
        var rule = Rule with { Correlations = [new("begin","end","1")] };
        Assert.That(CalculateEnergyBalance(Terms,rule).VarianceJoulesSquared, Is.EqualTo("0"));
        var gain = Terms.Select(t => t with { Uncertainty = "1 %" }).ToArray();
        Assert.That(CalculateEnergyBalance(gain,rule).CombinedStandardUncertainty, Is.EqualTo("3600 J"));
        Assert.That(CalculateEnergyBalance(Terms,rule with { Quantization = [new("begin","1 J",false),new("end","1 J",true)] }).VarianceJoulesSquared,
                    Is.EqualTo("1/12"));
        Assert.That(CalculateEnergyBalance([new("x","+","1 J","1 J","3")],rule with { Correlations = [] }).VarianceJoulesSquared,
                    Is.EqualTo("1/9"));
    }

    [Test]
    public void MissingAndContradictoryInputsDoNotBecomeZero()
    {
        Assert.That(CalculateEnergyBalance([.. Terms,new("alignment","+","0 J",null)],Rule).Reason, Is.EqualTo("ALIGNMENT_UNCERTAINTY_UNAVAILABLE"));
        Assert.That(CalculateEnergyBalance(Terms,Rule with { UnlistedCorrelations = "unknown", Correlations = [] }).Reason, Is.EqualTo("CORRELATION_UNKNOWN"));
        var impossible = Rule with { Correlations = [new("begin","end","1"),new("begin","loss","1"),new("loss","end","-1")] };
        Assert.That(CalculateEnergyBalance([.. Terms,new("loss","-","1 J","1 J")],impossible).Reason, Is.EqualTo("INVALID_CORRELATION_MATRIX"));
        Assert.That(CalculateEnergyBalance(Terms,Rule with { Quantization = [new("begin","1 J",false),new("begin","1 J",false)] }).Reason,
                    Is.EqualTo("INVALID_QUANTIZATION"));
    }
}
