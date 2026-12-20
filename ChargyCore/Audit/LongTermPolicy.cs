using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace cloud.charging.open.chargy.Audit;

/// <summary>All cutoffs are UTC Unix milliseconds. A missing algorithm or key has unknown status.</summary>
public sealed record AlgorithmHistory(String Algorithm, Int64 ValidFrom, Int64? DeprecatedFrom, Int64? ForbiddenFrom);

/// <summary>Key history. KeyId is a hexadecimal COSE public-key thumbprint or a SPKI SHA-256.</summary>
/// <param name="KeyId">The key's identifier.</param>
/// <param name="ValidFrom">First instant at which the key is valid.</param>
/// <param name="ValidUntil">Instant from which the key is no longer valid (exclusive upper bound).</param>
/// <param name="RevokedFrom">Instant from which the key is revoked, if it is.</param>
/// <param name="CheckedThrough">Last instant covered by the locally authenticated revocation information.</param>
public sealed record KeyHistory(String KeyId, Int64 ValidFrom, Int64 ValidUntil, Int64? RevokedFrom, Int64 CheckedThrough);

/// <summary>A caller-selected historical algorithm and key policy.</summary>
public sealed record LongTermPolicy(String Id, Int64 Version, IReadOnlyList<AlgorithmHistory> Algorithms, IReadOnlyList<KeyHistory> Keys)
{
    /// <summary>The policy as it is recorded within a long-term report.</summary>
    public JObject ToJSON() => new() {
        ["id"] = Id, ["version"] = Version,
        ["algorithms"] = new JArray(Algorithms.Select(a => new JObject {
            ["algorithm"] = a.Algorithm, ["validFrom"] = a.ValidFrom, ["deprecatedFrom"] = a.DeprecatedFrom, ["forbiddenFrom"] = a.ForbiddenFrom
        })),
        ["keys"] = new JArray(Keys.Select(k => new JObject {
            ["keyId"] = k.KeyId, ["validFrom"] = k.ValidFrom, ["validUntil"] = k.ValidUntil,
            ["revokedFrom"] = k.RevokedFrom, ["checkedThrough"] = k.CheckedThrough
        }))
    };
}

/// <summary>The state of an algorithm and a key at one instant.</summary>
/// <param name="At">The instant assessed, in UTC Unix milliseconds.</param>
/// <param name="Algorithm">acceptable, deprecated, forbidden or unknown.</param>
/// <param name="Key">valid, notYetValid, expired, revoked, unknown or stale.</param>
public sealed record CryptoAssessment(Int64 At, String Algorithm, String Key)
{
    internal JObject ToJSON() => new() { ["at"] = At, ["algorithm"] = Algorithm, ["key"] = Key };
    internal Boolean Invalid => Algorithm == "forbidden" || Key is "revoked" or "notYetValid" or "expired";
}

/// <summary>Monotone retirement timelines make endpoint checks sufficient between renewals.</summary>
public sealed class PolicyTimeline
{
    private readonly Dictionary<String, AlgorithmHistory> algorithms = new(StringComparer.Ordinal);
    private readonly Dictionary<String, KeyHistory> keys = new(StringComparer.Ordinal);

    /// <summary>An owned copy of the validated policy.</summary>
    public LongTermPolicy Policy { get; }

    internal static Boolean Instant(Int64 time) => time is >= 0 and <= 8640000000000000;

    private static Boolean NonEmpty(String? value) => value is not null && value.Trim().Length > 0;

    /// <summary>Validate the policy and take an owned snapshot.</summary>
    public PolicyTimeline(LongTermPolicy input)
    {
        if (input is null || input.Algorithms is null || input.Keys is null || !NonEmpty(input.Id) || input.Version < 1 ||
            input.Version > 9007199254740991)
            throw new ArgumentException("Invalid long-term policy identifier or version");
        Policy = input with { Algorithms = input.Algorithms.ToArray(), Keys = input.Keys.ToArray() };
        foreach (var rule in Policy.Algorithms)
        {
            if (rule is null || !NonEmpty(rule.Algorithm) || algorithms.ContainsKey(rule.Algorithm) || !Instant(rule.ValidFrom) ||
                (rule.DeprecatedFrom is { } deprecated && (!Instant(deprecated) || deprecated < rule.ValidFrom)) ||
                (rule.ForbiddenFrom is { } forbidden && (!Instant(forbidden) || forbidden < (rule.DeprecatedFrom ?? rule.ValidFrom))))
                throw new ArgumentException("Invalid or duplicate algorithm timeline");
            algorithms.Add(rule.Algorithm, rule);
        }
        foreach (var history in Policy.Keys)
        {
            if (history is null || history.KeyId is null || !Regex.IsMatch(history.KeyId, @"\A[0-9a-f]{64}\z") || keys.ContainsKey(history.KeyId) ||
                !Instant(history.ValidFrom) || !Instant(history.ValidUntil) || history.ValidFrom >= history.ValidUntil ||
                !Instant(history.CheckedThrough) || (history.RevokedFrom is { } revoked && !Instant(revoked)))
                throw new ArgumentException("Invalid or duplicate key history");
            keys.Add(history.KeyId, history);
        }
    }

    /// <summary>acceptable, deprecated, forbidden or unknown.</summary>
    public String AlgorithmAt(String name, Int64 at)
    {
        if (!algorithms.TryGetValue(name, out var rule)) return "unknown";
        if (at < rule.ValidFrom || (rule.ForbiddenFrom is { } forbidden && at >= forbidden)) return "forbidden";
        return rule.DeprecatedFrom is { } deprecated && at >= deprecated ? "deprecated" : "acceptable";
    }

    private String KeyAt(String? id, Int64 at, Int64? evidenceRevocation)
    {
        if (evidenceRevocation is { } revocation && at >= revocation) return "revoked";
        if (id is null || !keys.TryGetValue(id, out var key)) return "unknown";
        if (key.RevokedFrom is { } revoked && at >= revoked) return "revoked";
        if (at < key.ValidFrom) return "notYetValid";
        if (at >= key.ValidUntil) return "expired";
        return at > key.CheckedThrough ? "stale" : "valid";
    }

    /// <summary>Assess an algorithm and a key at one instant, optionally with a revocation taken from verified evidence.</summary>
    public CryptoAssessment Assess(String name, String? keyId, Int64 at, Int64? revokedFrom = null)
        => new(at, AlgorithmAt(name, at), KeyAt(keyId, at, revokedFrom));
}
