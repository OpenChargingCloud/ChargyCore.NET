using System.Globalization;
using System.Text;
using Newtonsoft.Json.Linq;
using cloud.charging.open.chargy.Crypto;
using cloud.charging.open.chargy.EV;
using static cloud.charging.open.chargy.Audit.AuditEncoding;

namespace cloud.charging.open.chargy.Audit;

public sealed partial class VerificationReport
{
    /// <summary>Verify a record with its calibration certificates and caller-selected EV and laboratory keys,
    /// all given as the JSON verification options of ChargyCore.TS. A v6 report, or v7 when the options ask for it
    /// with <c>reportVersion</c>.</summary>
    public static Task<VerificationReport> CreateCalibrated(IEnumerable<FileInfo> inputs, JObject options)
        => CreatePortable(inputs, options, (JToken?)options["reportVersion"] is { Type: JTokenType.Integer } version && (Int64)version == 7);

    /// <summary>Recompute the findings of a v7 report: everything except <c>software</c>, which names the implementation
    /// that computed it.</summary>
    public static async Task<JObject> EvaluateV7Findings(IEnumerable<FileInfo> inputs, JObject options)
    {
        var result = (await CreatePortable(inputs, options, true).ConfigureAwait(false)).ToJSON();
        result.Remove("software");
        return result;
    }

    private static async Task<VerificationReport> CreatePortable(IEnumerable<FileInfo> inputs, JObject settings, Boolean audit)
    {
        var options = ChargyLib.ParseJSONWithoutDuplicateKeys(Encoding.UTF8.GetString(Json(settings)));
        if (options.Properties().Any(p => p.Name is not ("createdAt" or "validationRules" or "evPublicKeys" or "dccTrust" or "reportVersion")) ||
            options["reportVersion"] is { } version && (int)version != (audit ? 7 : 6))
            throw new NotSupportedException("Unsupported verification options");
        var supplied = inputs.Take(18).ToArray();
        if (supplied.Length is < 1 or > 17 || supplied.Any(f => f.Data.Length > 16 * 1024 * 1024) ||
            supplied.Sum(f => (long)f.Data.Length) > 64 * 1024 * 1024)
            throw new InvalidDataException("Expected a record with bounded companions");
        var validation = (JObject?)options["validationRules"] ?? ChargyResources.GetDefaultValidationRulesJSON();
        var rules = ValidationRules.Parse(validation);
        if (validation.Properties().Any(p => p.Name != "chargingSession") ||
            validation["chargingSession"] is not JObject limits ||
            limits.Properties().Any(p => p.Name is not ("totalEnergy" or "energyBalance")) ||
            limits.ContainsKey("totalEnergy") && rules.TotalEnergy is null)
            throw new NotSupportedException("Unsupported validation rule");
        var pins = options["evPublicKeys"]?.ToObject<DocumentPublicKey[]>();
        var dcc = options["dccTrust"] is JObject trust ? DCCTrustPolicy.Parse(trust) : null;
        var when = options["createdAt"] is { } timestamp
            ? DateTimeOffset.ParseExact((string)timestamp!, "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal)
            : (DateTimeOffset?)null;
        // The rules exactly as given: ChargyCore.TS archives the caller's object, stated defaults included.
        var archive = new JObject { ["validationRules"] = validation, ["evPublicKeys"] = options["evPublicKeys"], ["meterKeyTrust"] = null };
        if (dcc is not null) archive["dccTrust"] = dcc.ToJSON();
        return await CreateCore(supplied, rules, when, null, null, null, pins, dcc, audit ? 7 : null, calibrated: true,
                                configuration: Json(archive)).ConfigureAwait(false);
    }
}
