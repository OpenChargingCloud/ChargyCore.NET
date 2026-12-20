using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace cloud.charging.open.chargy.Audit;

/// <summary>
/// Only live verification objects carry these associations. Imported JSON and
/// archived report fields cannot manufacture them, even with identical IDs:
/// the tables are keyed by object identity and are internal to this assembly.
/// </summary>
internal static class ReplayFacts
{
    internal sealed record SignatureMaterial(String Profile, String Algorithm, String KeyId, String PayloadSha256);

    /// <param name="Profile">The signature profile of the receipt.</param>
    /// <param name="Role">chargingStation, electricVehicle, stationCountersignature or unknown.</param>
    /// <param name="Subject">The subject the receipt names, if any.</param>
    /// <param name="Timestamp">The timestamp the receipt carries, if any.</param>
    internal sealed record ReceiptScope(String Profile, String Role, String? Subject, JToken? Timestamp);

    internal sealed record SignedScope(String Subject, Int64? At = null);

    internal sealed record CheckpointCandidate(String Role, String? Signer, Int64 SignedAt, String KeyId, String Algorithm, Int64? RevokedFrom);

    /// <summary>Delegate holder independence, signer roles, cryptography and the quorum to the WWCP verifier.</summary>
    internal sealed record CheckpointReplay(IReadOnlyList<CheckpointCandidate> Candidates, Int32 RequiredWitnesses,
                                            Func<IReadOnlySet<Int32>, (String[] SignedBy, String[] WitnessedBy)?> Verify);

    internal static readonly ConditionalWeakTable<Object, SignatureMaterial> Material = new();
    internal static readonly ConditionalWeakTable<Object, ReceiptScope> Receipts = new();
    internal static readonly ConditionalWeakTable<Object, SignedScope> Scopes = new();
    internal static readonly ConditionalWeakTable<Object, Func<Int32, CheckpointReplay?>> CheckpointReaders = new();

    private static readonly Regex HexKey = new(@"\A(?:[0-9a-fA-F]{2})+\z", RegexOptions.CultureInvariant);

    internal static void RememberSignature(Object result, String profile, String algorithm, String key, Byte[] message, SignedScope? scope = null)
    {
        if (key is null || !HexKey.IsMatch(key)) return;
        RememberSignature(result, profile, algorithm, Convert.FromHexString(key), message, scope);
    }

    internal static void RememberSignature(Object result, String profile, String algorithm, Byte[] key, Byte[] message, SignedScope? scope = null)
    {
        if (scope is not null) Scopes.AddOrUpdate(result, scope);
        Material.AddOrUpdate(result, new(profile, algorithm, Convert.ToHexStringLower(SHA256.HashData(key)),
                                         Convert.ToHexStringLower(SHA256.HashData(message))));
    }

    internal static void RememberSignature(Object result, String profile, String algorithm, String key, String message, SignedScope? scope = null)
        => RememberSignature(result, profile, algorithm, key, Encoding.UTF8.GetBytes(message), scope);

    internal static String ECDSAProfile(String curve)
    {
        var name = curve.StartsWith("curve", StringComparison.Ordinal) ? "secp" + curve[5..] : curve;
        return "ECDSA-" + name + (name == "secp384r1" ? "-SHA384" : name == "secp521r1" ? "-SHA512" : "-SHA256");
    }

    internal static T CarryCheckpointReader<T>(Object from, T to) where T : class
    {
        if (CheckpointReaders.TryGetValue(from, out var read)) CheckpointReaders.AddOrUpdate(to, read);
        return to;
    }
}
