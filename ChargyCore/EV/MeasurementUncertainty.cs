using System.Numerics;
using System.Globalization;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace cloud.charging.open.chargy.EV;

/// <summary>One signed term. Energy and uncertainty are metrological text. Relative uncertainty uses percent.</summary>
public sealed record BalanceTerm(String Id, String Sign, String Energy, String? Uncertainty, String CoverageFactor = "1", String? Source = null);
/// <summary>Correlation of two distinct terms.</summary>
public sealed record Correlation(String A, String B, String Rho);
/// <summary>Independent quantization step, optionally already included in the stated uncertainty.</summary>
public sealed record Quantization(String Id, String Step, Boolean Included);
/// <summary>Externally selected guard band and covariance assumptions.</summary>
public sealed record BalancePolicy(String Tolerance, String CoverageFactor, String UnlistedCorrelations,
    IReadOnlyList<Correlation>? Correlations = null, IReadOnlyList<Quantization>? Quantization = null,
    String? AlignmentUncertainty = null)
{
    internal JObject ToJSON() => MeasurementUncertainty.Json(this with {
        Correlations = Correlations ?? [], Quantization = Quantization ?? []
    });

    /// <summary>What the caller stated, without the defaults: the form an evidence package archives, as ChargyCore.TS does.</summary>
    internal JObject ToArchiveJSON()
    {
        var json = MeasurementUncertainty.Json(this);
        foreach (var member in json.Properties().Where(member => member.Value.Type == JTokenType.Null).ToArray()) member.Remove();
        return json;
    }
}
/// <summary>One normalized uncertainty contribution.</summary>
public sealed record BudgetTerm(String Id, String Sign, String Energy, String? Uncertainty, String CoverageFactor,
                                String? Source, String? StandardUncertainty);
/// <summary>Variance is an exact fraction in J². Display uncertainties are never decision inputs.</summary>
public sealed record EnergyBudget(IReadOnlyList<BudgetTerm> Terms, String? Residual, String? VarianceJoulesSquared,
    String? CombinedStandardUncertainty, String? ExpandedUncertainty, String Decision, String Reason);

/// <summary>Linear propagation for up to sixteen signed terms, with exact rational guard-band comparisons.</summary>
public static class MeasurementUncertainty
{
    internal static JObject Json(Object value) => JObject.FromObject(value, JsonSerializer.Create(new JsonSerializerSettings {
        ContractResolver = new CamelCasePropertyNamesContractResolver()
    }));

    internal static BalanceTerm FromSource(String id, String sign, String source)
    {
        var parsed = EVMetrologicalCBOR.ParseMetrologicalMeasurement(source);
        if (parsed?.EnergyJoules is not { } joules) throw new InvalidDataException("Invalid energy source");
        var factor = parsed.MetrologicalValue.Uncertainty?.CoverageFactor ?? 1;
        var uncertainty = EVMetrologicalCBOR.EnergyUncertaintyJoules(source);
        return new(id,sign,joules.ToFixed()+" J",uncertainty is { } u ? u.ToFixed()+" J" : null,
                   ExactDecimal.From(factor).ToFixed(),source);
    }

    private readonly struct Fraction
    {
        internal readonly BigInteger N, D;
        internal Fraction(BigInteger n, BigInteger d)
        {
            if (d <= 0) throw new ArgumentOutOfRangeException(nameof(d));
            var gcd = BigInteger.GreatestCommonDivisor(n,d);
            N = n / gcd;
            D = d / gcd;
        }
        internal static Fraction Of(ExactDecimal v) => v.Exponent < 0
            ? new(v.Mantissa, BigInteger.Pow(10,-v.Exponent)) : new(v.Mantissa * BigInteger.Pow(10,v.Exponent),1);
        public static Fraction operator +(Fraction a, Fraction b) => new(a.N*b.D + b.N*a.D, a.D*b.D);
        public static Fraction operator -(Fraction a) => new(-a.N,a.D);
        public static Fraction operator *(Fraction a, Fraction b) => new(a.N*b.N,a.D*b.D);
        public static Fraction operator /(Fraction a, Fraction b) => new(a.N*b.D,a.D*b.N);
        internal Fraction Square() => this * this;
        public override String ToString() => D.IsOne ? N.ToString(CultureInfo.InvariantCulture) :
            FormattableString.Invariant($"{N}/{D}");

        // Round sqrt(N/D) by comparing squared half-way points. No floating point.
        internal String DisplayRoot()
        {
            if (N.IsZero) return "0 J";
            var exponent = N.ToString(CultureInfo.InvariantCulture).Length - D.ToString(CultureInfo.InvariantCulture).Length;
            if (N * BigInteger.Pow(10,Math.Max(0,-exponent)) < D * BigInteger.Pow(10,Math.Max(0,exponent))) exponent--;
            var scale = 33 - (Int32)Math.Floor(exponent/2.0);
            var n = N * BigInteger.Pow(10, Math.Max(0,2*scale));
            var d = D * BigInteger.Pow(10, Math.Max(0,-2*scale));
            var x = BigInteger.One << (Int32)(((n/d).GetBitLength()+1)/2);
            while (true)
            {
                var next = (x + n/(d*x))/2;
                if (next >= x) break;
                x = next;
            }
            var cmp = 4*n - d*(2*x+1)*(2*x+1);
            if (cmp.Sign > 0 || (cmp.IsZero && !x.IsEven)) x++;
            return new ExactDecimal(x,-scale).ToFixed() + " J";
        }
    }

    private static Fraction? Scalar(String? value)
        => value is not null && Regex.IsMatch(value,@"\A-?[0-9]{1,64}(?:\.[0-9]{1,64})?\z") &&
           ExactDecimal.TryParse(value, out var number) ? Fraction.Of(number) : null;

    private static ExactDecimal? Energy(String? text)
    {
        if (text is null) return null;
        var match = Regex.Match(text,@"\A([+-]?[0-9]+(?:\.[0-9]+)?) (J|Wh|kWh|mWh|MWh|mJ|kJ|MJ)\z");
        if (match.Success) return EnergyQuantities.StationEnergyJoules(new JValue(match.Groups[1].Value),match.Groups[2].Value,0);
        var parsed = EVMetrologicalCBOR.ParseMetrologicalMeasurement(text);
        return parsed is not null && !parsed.MetrologicalValue.Uncertainty.HasValue ? parsed.EnergyJoules : null;
    }

    private static Fraction? Standard(BalanceTerm term, ExactDecimal energy)
    {
        if (Scalar(term.CoverageFactor) is not { } k || k.N <= 0 || term.Uncertainty is not { } text) return null;
        if (text.EndsWith(" %",StringComparison.Ordinal))
            return Scalar(text[..^2]) is { } relative && relative.N >= 0
                ? Fraction.Of(energy.Abs()) * relative * new Fraction(1,100) / k : null;
        return Energy(text) is { } amount && amount >= 0 ? Fraction.Of(amount) / k : null;
    }

    private static Boolean PositiveSemidefinite(Fraction[,] matrix)
    {
        var a = (Fraction[,])matrix.Clone();
        var size = a.GetLength(0);
        for (var i = 0; i < size; i++)
        {
            var pivot = a[i,i];
            if (pivot.N < 0) return false;
            for (var j = i+1; j < size; j++)
            {
                if (a[j,i].N.IsZero) continue;
                if (pivot.N.IsZero) return false;
                var ratio = -a[j,i] / pivot;
                for (var k = i+1; k < size; k++) a[j,k] += ratio * a[i,k];
            }
        }
        return true;
    }

    /// <summary>Compute the budget and classify the unrounded residual with the selected tolerance.</summary>
    public static EnergyBudget CalculateEnergyBalance(IReadOnlyList<BalanceTerm> input, BalancePolicy policy)
    {
        String? residual = null;
        var terms = input.Select(t => new BudgetTerm(t.Id,t.Sign,t.Energy,t.Uncertainty,t.CoverageFactor,t.Source,null)).ToArray();
        EnergyBudget Skip(String reason) => new(terms,residual,null,null,null,"notEvaluated",reason);
        var n = input.Count;
        if (n == 0) return Skip("BALANCE_UNAVAILABLE");
        if (n > 16 || policy.Correlations?.Count > 120 || policy.Quantization?.Count > 16) return Skip("BUDGET_LIMIT_EXCEEDED");
        if (Energy(policy.Tolerance) is not { } tolerance || tolerance < 0 ||
            Scalar(policy.CoverageFactor) is not { } k || k.N <= 0 ||
            policy.UnlistedCorrelations is not ("unknown" or "independent")) return Skip("INVALID_BALANCE_POLICY");
        var ids = new Dictionary<String,Int32>(StringComparer.Ordinal);
        var signed = new Fraction[n];
        ExactDecimal sum = 0;
        for (var i = 0; i < n; i++)
        {
            var term = input[i];
            if (String.IsNullOrEmpty(term.Id) || !ids.TryAdd(term.Id,i) || term.Sign is not ("+" or "-")) return Skip("INVALID_TERM");
            if (Energy(term.Energy) is not { } energy) return Skip("INVALID_ENERGY");
            sum += term.Sign == "+" ? energy : -energy;
            if (Standard(term,energy) is { } u)
            {
                terms[i] = terms[i] with { StandardUncertainty = u.Square().DisplayRoot() };
                signed[i] = term.Sign == "+" ? u : -u;
            }
        }
        residual = sum.ToFixed()+" J";
        if (terms.Any(t => t.StandardUncertainty is null))
            return Skip(terms.Any(t => t.Id == "alignment" && t.StandardUncertainty is null)
                ? "ALIGNMENT_UNCERTAINTY_UNAVAILABLE" : "UNCERTAINTY_UNAVAILABLE");
        var matrix = new Fraction[n,n];
        for (var i = 0; i < n; i++)
            for (var j = 0; j < n; j++) matrix[i,j] = new Fraction(i == j ? 1 : 0,1);
        var pairs = new HashSet<(Int32,Int32)>();
        foreach (var pair in policy.Correlations ?? [])
        {
            if (!ids.TryGetValue(pair.A,out var i) || !ids.TryGetValue(pair.B,out var j) || i == j ||
                Scalar(pair.Rho) is not { } r || BigInteger.Abs(r.N) > r.D || !pairs.Add((Math.Min(i,j),Math.Max(i,j))))
                return Skip("INVALID_CORRELATION");
            matrix[i,j] = matrix[j,i] = r;
        }
        if (policy.UnlistedCorrelations == "unknown" && pairs.Count != n*(n-1)/2) return Skip("CORRELATION_UNKNOWN");
        if (!PositiveSemidefinite(matrix)) return Skip("INVALID_CORRELATION_MATRIX");
        var variance = new Fraction(0,1);
        for (var i = 0; i < n; i++)
            for (var j = 0; j < n; j++) variance += signed[i]*signed[j]*matrix[i,j];
        var rounded = new HashSet<String>();
        foreach (var q in policy.Quantization ?? [])
        {
            if (!ids.ContainsKey(q.Id) || !rounded.Add(q.Id) || Energy(q.Step) is not { } step || step <= 0)
                return Skip("INVALID_QUANTIZATION");
            if (!q.Included) variance += Fraction.Of(step).Square()*new Fraction(1,12);
        }
        var margin = Fraction.Of(tolerance - sum.Abs());
        var expandedSquare = variance*k.Square();
        var discriminant = (margin.Square() + -expandedSquare).N;
        var (decision, reason) = margin.N >= 0 && discriminant >= 0 ? ("conforming","WITHIN_GUARD_BAND") :
                                  margin.N < 0 && discriminant > 0 ? ("nonConforming","OUTSIDE_TOLERANCE") :
                                  ("indeterminate","UNCERTAINTY_OVERLAPS_TOLERANCE");
        return new(terms,residual,variance.ToString(),variance.DisplayRoot(),expandedSquare.DisplayRoot(),decision,reason);
    }
}
