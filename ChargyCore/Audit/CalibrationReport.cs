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
    /// all given as the JSON verification options of ChargyCore.TS. Always a v6 report.</summary>
    public static async Task<VerificationReport> CreateCalibrated(IEnumerable<FileInfo> inputs, JObject options)
        => new(await EvaluatePortable(inputs, options, false), true);

    /// <summary>Recompute the non-software fields of a v7 report independently. The v7 software inventory
    /// requires TypeScript source paths and npm integrity pins and cannot describe a .NET build.</summary>
    public static async Task<JObject> EvaluateV7Findings(IEnumerable<FileInfo> inputs, JObject options)
    {
        var result = await EvaluatePortable(inputs, options, true);
        result.Remove("software");
        return result;
    }

    private static async Task<JObject> EvaluatePortable(IEnumerable<FileInfo> inputs, JObject settings, bool audit)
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
        var native = await CreateCore(supplied, rules, when, null, null, null, pins, dcc, calibrated: true).ConfigureAwait(false);
        var root = native.ToJSON();
        root["@context"] = Prefix + (audit ? "7" : "6");
        var policy = (JObject)root["policy"]!;
        if (audit)
        {
            var archive = new JObject { ["validationRules"] = validation, ["evPublicKeys"] = options["evPublicKeys"], ["meterKeyTrust"] = null };
            if (dcc is not null) archive["dccTrust"] = dcc.ToJSON();
            var anchors = new JArray();
            void Pin(string kind, JToken key) => anchors.Add(new JObject { ["kind"] = kind, ["sha256"] = Digest(Json(key)) });
            foreach (var key in options["evPublicKeys"] ?? new JArray()) Pin("ev-key",key);
            foreach (var key in dcc?.TrustedKeys ?? []) Pin("dcc-key",key.ToJSON());
            policy["trust"] = new JObject { ["profile"] = "evqi-trust/v1", ["association"] = null,
                ["evaluatedAt"] = null, ["configurationSha256"] = Digest(Json(archive)), ["anchors"] = anchors };
            foreach (var (imported, session) in native.Sessions.Zip(root["sessions"]!))
                session["costEvidence"] = new JArray(imported.CostValues().Select(cost => new JObject {
                    ["field"] = cost.Item1.Field, ["source"] = cost.Item1.Source,
                    ["meterSignature"] = cost.Item1.MeterSignature, ["verification"] = cost.Item1.Verification,
                    ["sourceSha256"] = Digest(imported.SourceFile?.Data.ToArray() ?? throw new InvalidDataException("Missing billing source")),
                    ["valueSha256"] = Digest(Json(cost.Item2)) }));
        }
        root["policySha256"] = Digest(Json(policy));
        return root;
    }
}
