using System.Numerics;
using System.Text.RegularExpressions;

using Newtonsoft.Json.Linq;

using org.GraphDefined.Vanaheimr.DCC;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace cloud.charging.open.chargy.EV;

/// <summary>A calibrated operating range. Quantity is "current", "voltage", "power" or "temperature".</summary>
public sealed record DCCOperatingRange(String Quantity, String Min, String Max, String Unit)
{
    internal JObject ToJSON() => new() { ["quantity"] = Quantity, ["min"] = Min, ["max"] = Max, ["unit"] = Unit };
}

/// <summary>An operating value outside of the calibrated range.</summary>
public sealed record DCCRangeViolation(String Quantity, String Observed, String CalibratedMin, String CalibratedMax)
{
    internal JObject ToJSON() => new() {
        ["quantity"] = Quantity, ["observed"] = Observed, ["calibratedMin"] = CalibratedMin, ["calibratedMax"] = CalibratedMax
    };
}

/// <summary>The certified uncertainty and systematic error of one direction of energy flow.</summary>
/// <param name="CoverageFactor">The coverage factor k of the expanded uncertainty.</param>
/// <param name="RelativePercent">The expanded relative uncertainty, e.g. "0.18 %".</param>
/// <param name="AbsoluteEnergyJoules">The expanded absolute uncertainty, e.g. "36000 J".</param>
/// <param name="SystematicBiasPercent">The mean relative error (indicated - reference) / reference, e.g. "1.4 %".</param>
public sealed record DCCDirectionalCalibration(String CoverageFactor, String? RelativePercent, String? AbsoluteEnergyJoules, String? SystematicBiasPercent)
{
    /// <summary>The JSON representation upstream uses; undefined members are left out.</summary>
    internal JObject ToJSON()
    {
        var json = new JObject();
        if (RelativePercent       is not null) json["relativePercent"]       = RelativePercent;
        if (AbsoluteEnergyJoules  is not null) json["absoluteEnergyJoules"]  = AbsoluteEnergyJoules;
        json["coverageFactor"] = CoverageFactor;
        if (SystematicBiasPercent is not null) json["systematicBiasPercent"] = SystematicBiasPercent;
        return json;
    }
}

/// <summary>A calibrated 4-wire cable or connector resistance.</summary>
/// <param name="ResistanceOhm">The resistance in ohms.</param>
/// <param name="StandardUncertaintyOhm">Its standard uncertainty (k=1) in ohms.</param>
/// <param name="CoverageFactor">The coverage factor of the certificate.</param>
/// <param name="DisplayText">E.g. "(1.1 ±0.05) mΩ, k=2".</param>
public sealed record DCCCableResistance(String ResistanceOhm, String StandardUncertaintyOhm, String CoverageFactor, String DisplayText)
{
    internal JObject ToJSON() => new() {
        ["resistanceOhm"] = ResistanceOhm, ["standardUncertaintyOhm"] = StandardUncertaintyOhm,
        ["coverageFactor"] = CoverageFactor, ["displayText"] = DisplayText
    };
}

/// <summary>
/// What a Digital Calibration Certificate says about ranges, uncertainties,
/// systematic errors and resistances, computed with 50 significant digits.
/// </summary>
internal sealed partial class DCCMetrologicalProfile
{

    #region Arithmetic

    // Upstream: Decimal.clone({ precision: 50, rounding: ROUND_HALF_EVEN })
    private const Int32 Precision = 50;
    internal static readonly ExactDecimal Hundred = 100;
    internal static readonly ExactDecimal KelvinOffset = new (27315, -2);

    internal static ExactDecimal Round (ExactDecimal value)                       => value.ToSignificantDigits(Precision, MidpointRounding.ToEven);
    internal static ExactDecimal Div   (ExactDecimal value, ExactDecimal divisor) => value.Divide(divisor, Precision, MidpointRounding.ToEven);
    internal static ExactDecimal Square(ExactDecimal value)                       => Round(value*value);

    /// <summary>The square root of a non-negative number, rounded half to even.</summary>
    internal static ExactDecimal Sqrt(ExactDecimal value)
    {
        if (value.IsNegative) throw new ArgumentOutOfRangeException(nameof(value));
        if (value.IsZero) return ExactDecimal.Zero;
        var digits = BigInteger.Abs(value.Mantissa).ToString(System.Globalization.CultureInfo.InvariantCulture).Length;
        var shift  = Math.Max(0, 2*(Precision+2) - digits);
        if ((value.Exponent-shift) % 2 != 0) shift++;
        var n = value.Mantissa * BigInteger.Pow(10, shift);
        var x = BigInteger.One << (Int32) ((n.GetBitLength()+1)/2);
        while (true)
        {
            var next = (x + n/x) / 2;
            if (next >= x) break;
            x = next;
        }
        // A further digit of 1 keeps an inexact root off a tie.
        return x*x == n ? Round(new ExactDecimal(x, (value.Exponent-shift)/2))
                        : Round(new ExactDecimal(x*10+1, (value.Exponent-shift)/2-1));
    }

    internal static String Clean(ExactDecimal value, Int32 digits = 9) => value.ToDecimalPlaces(digits, MidpointRounding.ToEven).ToFixed();

    internal static ExactDecimal Number(String text)
        => ExactDecimal.TryParse(text, out var value) ? value : throw new FormatException("Not a decimal number.");

    /// <summary>The number of a "1.4 %" text.</summary>
    internal static ExactDecimal Percent(String text) => Number(text[..^2]);

    #endregion

    #region Metrological values

    internal readonly record struct Uncertainty(ExactDecimal Expanded, ExactDecimal Standard, ExactDecimal K);
    private  readonly record struct Comparable(Boolean IsEnergy, ExactDecimal Value, Uncertainty? Uncertainty);

    internal static ExactDecimal Magnitude(MetrologicalValue value) => ExactDecimal.From(value.Value).ScaleByPowerOfTen(value.Prefix.Exponent);

    internal static Uncertainty? UncertaintyOf(MetrologicalValue value)
    {
        if (value.Uncertainty is not { } u) return null;
        var expanded = ExactDecimal.From(u.Value).ScaleByPowerOfTen(value.Prefix.Exponent);
        var k        = ExactDecimal.From(u.CoverageFactor);
        return expanded.IsNegative || k <= 0 ? null : new(expanded, Div(expanded, k), k);
    }

    private static UInt16? UnitId(MetrologicalValue value) => value.Unit.IsSimple ? (UInt16?) value.Unit.SingleUnit.Numeric : null;

    private static Comparable? Energy(MetrologicalValue value)
    {
        var id = UnitId(value);
        var u  = UncertaintyOf(value);
        if (id == UnitOfMeasure.WattHour.Numeric)
            return new(true, EnergyQuantities.WattHoursToJoules(Magnitude(value)), u is { } wh
                ? new(EnergyQuantities.WattHoursToJoules(wh.Expanded), EnergyQuantities.WattHoursToJoules(wh.Standard), wh.K) : null);
        return id == UnitOfMeasure.Joule.Numeric ? new(true,  Magnitude(value), u) :
               id == UnitOfMeasure.Watt. Numeric ? new(false, Magnitude(value), u) : null;
    }

    /// <summary>
    /// The value a laboratory states, also when it is written as "-0.00". CBOR tag 44252 has no negative zero, so
    /// DCC.NET converts neither such a reading nor the list it is in. Without them the certificate would seem to state
    /// a smaller uncertainty, no bias or a narrower range. Here only the amount counts, not the sign of a zero.
    /// </summary>
    private static MetrologicalValue? Value(DSIReal real)
    {
        var reading = DSIXmlFormatting.IsNegativeZero(real.Value) ? real with { Value = Decimal.Abs(real.Value) } : real;
        return reading.TryToMetrologicalValue(out var value, allowStandardUncertaintyFallback: true) ? value : null;
    }

    /// <summary>All or none, as the positions pair the reference with the measured values.</summary>
    private static IReadOnlyList<MetrologicalValue> AllValues(IReadOnlyList<DSIReal> reals)
    {
        var values = reals.Select(Value).OfType<MetrologicalValue>().ToArray();
        return values.Length == reals.Count ? values : [];
    }

    private static IReadOnlyList<MetrologicalValue> Values(IDSIQuantity? quantity)
    {
        switch (quantity)
        {
            case DSIReal real:
                return Value(real) is { } single ? [ single ] : [];
            case DSIRealInterval interval:
                return [ .. new[] { interval.LowerBound, interval.UpperBound }.SelectMany(bound => Values(new DSIReal(bound, interval.Unit))) ];
            case DSIRealListXmlList list:
                return AllValues(list.ExpandToReals());
            case DSIRealList list:
                return AllValues(list.Items);
            case DSIList list:
                return [ .. list.Children.SelectMany(Values) ];
            case DSIHybrid hybrid:
                // The same quantity in several units: the first that can be converted.
                return [ .. hybrid.Representations.OfType<DSIReal>().Select(Value).OfType<MetrologicalValue>().Take(1) ];
            case DSIConstant constant:
                return constant.TryToMetrologicalValue(out var fixedValue) ? [ fixedValue ] : [];
            default:
                return [];
        }
    }

    private static ExactDecimal? PercentFactor(String unit) => unit.Trim() switch {
        "\\percent" or "%"   => 1,
        "\\one"     or "1"   => Hundred,
        "\\ppm"     or "ppm" => new ExactDecimal(1, -4),
        _ => null
    };

    private static ExactDecimal PercentFactor(DCCRelativeUncertaintyUnit unit) => unit switch {
        DCCRelativeUncertaintyUnit.One => Hundred, DCCRelativeUncertaintyUnit.Ppm => new ExactDecimal(1, -4), _ => 1
    };

    private static void Percentages(IDSIQuantity? quantity, List<ExactDecimal> values, List<(ExactDecimal Expanded, ExactDecimal K)> uncertainties)
    {
        if (quantity is DSIReal real)
        {
            if (PercentFactor(real.Unit.Text) is not { } factor) return;
            values.Add(ExactDecimal.From(real.Value)*factor);
            if (real.Uncertainty is DSIExpandedMU expanded)
                uncertainties.Add((ExactDecimal.From(expanded.ValueExpandedMU).Abs()*factor, ExactDecimal.From(expanded.CoverageFactor)));
            else if (real.Uncertainty is DSIStandardMU standard)
                uncertainties.Add((ExactDecimal.From(standard.ValueStandardMU).Abs()*factor, 1));
        }
        else if (quantity is DSIRealListXmlList or DSIRealList)
            foreach (var item in quantity is DSIRealList list ? list.Items : ((DSIRealListXmlList) quantity).ExpandToReals())
                Percentages(item, values, uncertainties);
    }

    #endregion

    #region Direction

    private enum Scope { Both, Charge, Discharge }

    [GeneratedRegex(@"\b(chargy_discharge|eichrecht_export|iec_export|discharge|discharging|export|2\.8\.0|entladung|rueckspeisung|rückspeisung)\b", RegexOptions.ECMAScript)]
    private static partial Regex DischargeTokens();
    [GeneratedRegex(@"\b(chargy_charge|eichrecht_import|iec_import|charge|charging|import|1\.8\.0|ladung|bezug)\b", RegexOptions.ECMAScript)]
    private static partial Regex ChargeTokens();

    /// <summary>A scope of its own, from reference types, id and names; otherwise the enclosing one.</summary>
    private static Scope Within(Scope parent, DCCReferenceAttributes? references, DCCText? name = null)
    {
        var text = String.Join(' ', [ .. references?.RefTypes ?? [], references?.Id ?? "", .. Texts(name) ]).ToLowerInvariant();
        var discharge = DischargeTokens().IsMatch(text);
        var charge    = ChargeTokens().   IsMatch(text);
        return discharge == charge ? parent : charge ? Scope.Charge : Scope.Discharge;
    }

    internal static String[] Texts(DCCText? text) => [ .. (text?.Contents ?? []).Select(item => item.Text.Trim()).Where(item => item.Length > 0) ];

    /// <summary>What one direction collects; of several uncertainties the largest standard uncertainty counts.</summary>
    internal sealed class Direction
    {
        internal ExactDecimal? MaxStandardPercent, ExpandedPercent, MaxStandardJoules, ExpandedJoules;
        private  ExactDecimal  percentK = 2, joulesK = 2;
        internal List<ExactDecimal> Bias { get; } = [];

        internal void Relative(ExactDecimal expanded, ExactDecimal k)
        {
            if (expanded.IsNegative || k <= 0) return;
            var standard = Div(expanded, k);
            if (MaxStandardPercent is { } max && standard <= max) return;
            (MaxStandardPercent, ExpandedPercent, percentK) = (standard, expanded, k);
        }

        internal void Absolute(ExactDecimal expanded, ExactDecimal k)
        {
            if (expanded.IsNegative || k <= 0) return;
            var standard = Div(expanded, k);
            if (MaxStandardJoules is { } max && standard <= max) return;
            (MaxStandardJoules, ExpandedJoules, joulesK) = (standard, expanded, k);
        }

        internal DCCDirectionalCalibration? Summary()
        {
            if (ExpandedPercent is null && ExpandedJoules is null && Bias.Count == 0) return null;
            return new(Clean(ExpandedPercent is not null ? percentK : ExpandedJoules is not null ? joulesK : 2, 4),
                       ExpandedPercent is { } percent ? Clean(percent, 6)+" %" : null,
                       ExpandedJoules  is { } joules  ? Clean(joules,  6)+" J" : null,
                       Bias.Count > 0 ? Clean(Div(Bias.Aggregate(ExactDecimal.Zero, (sum, item) => Round(sum+item)), Bias.Count), 6)+" %" : null);
        }
    }

    #endregion

    #region Result

    private readonly Dictionary<String, (ExactDecimal Min, ExactDecimal Max, String Unit)> ranges = new(StringComparer.Ordinal);

    internal Direction Charge { get; } = new ();
    internal Direction Discharge { get; } = new ();
    internal IReadOnlyList<DCCOperatingRange> Ranges { get; }
    internal DCCDirectionalCalibration? ChargeCalibration { get; }
    internal DCCDirectionalCalibration? DischargeCalibration { get; }
    internal String? RoundTripBiasPercent { get; }
    internal DCCCableResistance? Cable { get; private set; }

    internal DCCMetrologicalProfile(DigitalCalibrationCertificate certificate)
    {
        var results = certificate.MeasurementResults;
        Conditions(results.InfluenceConditions);
        foreach (var measurement in results.MeasurementResults)
        {
            Conditions(measurement.InfluenceConditions);
            var scope = Within(Scope.Both, measurement.References, measurement.Name);
            foreach (var result in measurement.Results)
                Visit(result.Data, Within(scope, result.References, result.Name));
        }

        Ranges = [ .. new[] { "current", "voltage", "power", "temperature" }.Where(ranges.ContainsKey).Select(kind =>
            new DCCOperatingRange(kind, Clean(ranges[kind].Min, 6), Clean(ranges[kind].Max, 6), ranges[kind].Unit)) ];
        ChargeCalibration    = Charge.   Summary();
        DischargeCalibration = Discharge.Summary();
        if (ChargeCalibration?.SystematicBiasPercent is { } charge && DischargeCalibration?.SystematicBiasPercent is { } discharge &&
            Percent(charge) - Percent(discharge) is { IsZero: false } roundTrip)
            RoundTripBiasPercent = Clean(roundTrip, 6)+" %";
    }

    #endregion

    #region Visitors

    private Direction[] Targets(Scope scope) => scope switch { Scope.Charge => [ Charge ], Scope.Discharge => [ Discharge ], _ => [ Charge, Discharge ] };

    private void Visit(DCCDataBlock data, Scope parent)
    {
        var scope = Within(parent, data.References);
        Uncertainties(data.Uncertainties, Targets(scope));
        foreach (var item in data.Items) if (item.List is { } list) Visit(list, scope);
        Group([ .. data.Items.Select(item => item.Quantity).OfType<DCCQuantity>() ], scope);
    }

    private void Visit(DCCResultDataList list, Scope parent)
    {
        Conditions(list.InfluenceConditions);
        var scope = Within(parent, list.References, list.Name);
        Uncertainties(list.Uncertainties, Targets(scope));
        foreach (var entry in list.Entries) if (entry.List is { } inner) Visit(inner, scope);
        Group([ .. list.Entries.Select(entry => entry.Quantity).OfType<DCCQuantity>() ], scope);
    }

    private static IEnumerable<DCCQuantity> Quantities(DCCResultDataList list)
        => list.Entries.SelectMany(entry => entry.Quantity is { } quantity ? [ quantity ] : entry.List is { } inner ? Quantities(inner) : []);

    private void Conditions(IReadOnlyList<DCCInfluenceCondition>? conditions)
    {
        foreach (var condition in conditions ?? [])
            foreach (var item in condition.Data?.Items ?? [])
                foreach (var quantity in item.Quantity is { } single ? [ single ] : item.List is { } list ? Quantities(list) : [])
                    foreach (var value in Values(quantity.Value.DSIQuantityValue))
                        Range(value);
    }

    private void Range(MetrologicalValue value)
    {
        var id = UnitId(value);
        var (kind, unit) = id == UnitOfMeasure.Ampere.Numeric ? ("current", "A") :
                           id == UnitOfMeasure.Volt.  Numeric ? ("voltage", "V") :
                           id == UnitOfMeasure.Watt.  Numeric ? ("power",   "W") :
                           id == UnitOfMeasure.Kelvin.Numeric || id == UnitOfMeasure.Celsius.Numeric ? ("temperature", "K") : ("", "");
        if (kind.Length == 0) return;
        var amount = Magnitude(value);
        if (id == UnitOfMeasure.Celsius.Numeric) amount += KelvinOffset;
        ranges[kind] = ranges.TryGetValue(kind, out var known)
            ? (amount < known.Min ? amount : known.Min, amount > known.Max ? amount : known.Max, unit)
            : (amount, amount, unit);
    }

    private static void Uncertainties(DCCUncertaintyList? list, Direction[] targets)
    {
        foreach (var relative in (list?.Entries ?? []).Select(entry => entry.RelativeUncertainty).OfType<DCCRelativeUncertainty>())
            for (var i = 0; i < relative.Values.Count; i++)
            {
                if (relative.Units.Count == 0) continue;
                var expanded = Round(ExactDecimal.From(relative.Values[i]).Abs() * PercentFactor(relative.Units[i < relative.Units.Count ? i : 0]));
                var k = relative.CoverageFactors is { Count: > 0 } factors ? ExactDecimal.From(factors[i < factors.Count ? i : 0]) : 2;
                foreach (var target in targets) target.Relative(expanded, k);
            }
    }

    private void Group(DCCQuantity[] quantities, Scope group)
    {
        List<Comparable> references = [], measured = [];
        foreach (var quantity in quantities)
        {
            Conditions(quantity.InfluenceConditions);
            var targets = Targets(Within(group, quantity.References, quantity.Name));
            var types   = (quantity.References?.RefTypes ?? []).ToHashSet(StringComparer.Ordinal);
            var dsi     = quantity.Value.DSIQuantityValue;
            var values  = Values(dsi);

            void AllRelative(IDSIQuantity? source)
            {
                List<ExactDecimal> percentages = [];
                Percentages(source, percentages, []);
                foreach (var value in percentages) foreach (var target in targets) target.Relative(value.Abs(), 2);
            }

            Uncertainties(quantity.Uncertainties, targets);
            if (quantity.RelativeUncertaintyDeprecated is { } deprecated)
                AllRelative(deprecated.Single is { } single ? single : deprecated.XmlList);

            if (types.Contains("chargy_operatingRange") || types.Contains("basic_nominalValue") || types.Contains("basic_referenceValue") || dsi is DSIRealInterval)
                foreach (var value in values) Range(value);

            // 4-wire DC cable and HPC connector calibration: the first resistance counts.
            foreach (var value in values.Where(value => UnitId(value) == UnitOfMeasure.Ohm.Numeric))
            {
                var ohm = Magnitude(value);
                var u   = UncertaintyOf(value) ?? new(0, 0, 1);
                if (Cable is null && !ohm.IsNegative)
                    Cable = new(Clean(ohm), Clean(u.Standard), Clean(u.K, 4), ResistanceText(ohm, u.Expanded, u.K));
            }

            if (types.Contains("basic_relativeMeasurementUncertainty") || types.Contains("chargy_relativeUncertainty"))
                AllRelative(dsi);

            if (types.Contains("basic_measurementErrorRelative") || types.Contains("basic_relativeMeasurementError") || types.Contains("chargy_systematicBias"))
            {
                List<ExactDecimal> errors = [];
                List<(ExactDecimal Expanded, ExactDecimal K)> uncertainties = [];
                Percentages(dsi, errors, uncertainties);
                foreach (var target in targets)
                {
                    target.Bias.AddRange(errors);
                    foreach (var (expanded, k) in uncertainties) target.Relative(expanded, k);
                }
            }

            var absolute = types.Contains("chargy_absoluteEnergyUncertainty");
            foreach (var item in values.Select(Energy).OfType<Comparable>())
            {
                if (absolute)
                {
                    if (item.IsEnergy)
                        foreach (var target in targets) target.Absolute(item.Uncertainty?.Expanded ?? item.Value.Abs(), item.Uncertainty?.K ?? 2);
                }
                else if (item.Uncertainty is { } u && !item.Value.IsZero)
                    foreach (var target in targets) target.Relative(Round(Div(u.Expanded, item.Value.Abs())*Hundred), u.K);
                if (types.Contains("basic_referenceValue")) references.Add(item);
                if (types.Contains("basic_measuredValue"))  measured.  Add(item);
            }
        }

        // Pair reference and indicated values into systematic errors.
        foreach (var (reference, indicated) in references.Zip(measured))
        {
            if (reference.IsEnergy != indicated.IsEnergy || reference.Value <= 0) continue;
            var bias = Round(Div(indicated.Value-reference.Value, reference.Value)*Hundred);
            foreach (var target in Targets(group)) target.Bias.Add(bias);
            if (reference.Uncertainty is { } r && indicated.Uncertainty is { } m)
            {
                var expanded = Round(Div(Sqrt(Round(Square(r.Standard)+Square(m.Standard)))*2, reference.Value)*Hundred);
                foreach (var target in Targets(group)) target.Relative(expanded, 2);
            }
        }
    }

    private static String ResistanceText(ExactDecimal ohm, ExactDecimal expanded, ExactDecimal k)
        => ohm.Abs() < 1 ? $"({Clean(ohm*1000, 6)} ±{Clean(expanded*1000, 6)}) mΩ, k={Clean(k, 3)}"
                         : $"({Clean(ohm,      6)} ±{Clean(expanded,      6)}) Ω, k={Clean(k, 3)}";

    #endregion

}
