using Newtonsoft.Json.Linq;
using cloud.charging.open.chargy.EV;
using static cloud.charging.open.chargy.Audit.AuditEncoding;

namespace cloud.charging.open.chargy.Audit;

public sealed partial class VerificationReport
{
    private static void CheckPortable(JObject root, Int32 version)
    {
        if (root["software"]!["components"] is JObject inventory)
        {
            var fields = (JObject)inventory.DeepClone();
            fields.Remove("sha256");
            static bool Sorted(string[] paths) => paths.SequenceEqual(paths.Distinct().Order(StringComparer.Ordinal));
            var modules = inventory["modules"]!.Select(m => (string)m["path"]!).ToArray();
            var deps = inventory["dependencies"]!.Select(m => (string)m["purl"]!).ToArray();
            var groups = inventory["bySession"]!.Select(v => v.ToObject<string[]>()!).ToArray();
            if ((string?)inventory["sha256"] != Digest(Json(fields)) || groups.Length != root["sessions"]!.Count() ||
                groups.Any(paths => paths.Length == 0 || !Sorted(paths)) || !Sorted(modules) || !Sorted(deps) || deps.Length == 0 ||
                !groups.SelectMany(paths => paths).ToHashSet().SetEquals(modules))
                throw new InvalidDataException("Inconsistent component inventory");
            var trust = root["policy"]!["trust"]!;
            var meter = root["policy"]!["meterKeyTrustSha256"] is not null;
            if ((trust["association"]!.Type != JTokenType.Null) != meter || (trust["evaluatedAt"]!.Type != JTokenType.Null) != meter ||
                trust["anchors"]!.Any(k => (string?)k["kind"] switch {
                    "ev-key" => root["policy"]!["evPublicKeysSha256"]!.Type == JTokenType.Null, "dcc-key" => false, _ => !meter }))
                throw new InvalidDataException("Inconsistent trust profile");
        }
        foreach (var session in root["sessions"]!)
        {
            if (session["costEvidence"] is JArray costs)
            {
                string[] order = ["chargingTariffs","chargingPeriods","totalCosts"];
                var previous = -1;
                foreach (var cost in costs)
                {
                    var next = Array.IndexOf(order,(string)cost["field"]!);
                    if (next <= previous || !JToken.DeepEquals(cost["sourceSha256"],costs[0]["sourceSha256"]))
                        throw new InvalidDataException("Inconsistent cost evidence");
                    previous = next;
                }
            }
            var dcc = session["dccVerification"]!;
            var trusted = new HashSet<(string?,string?)>();
            foreach (var collection in new[] {"declaredMeters","meters"})
            {
                var seen = new HashSet<(string?,string?)>();
                foreach (var m in dcc[collection] ?? new JArray())
                {
                    var id = ((string?)m["role"],(string?)m["meterId"]);
                    if (!seen.Add(id)) throw new InvalidDataException("Duplicate calibration");
                    if (collection == "declaredMeters") continue;
                    // A v5 report has a single status and no separate answers for binding, schema, signature and signer.
                    var v5 = version < 6;
                    var auth = v5 || (string?)m["contentBasis"] == "authenticated";
                    var valid = (bool)m["trusted"]!;
                    var missing = (string?)m["status"] == "missing-certificate";
                    if (!v5 && auth && ((string?)m["binding"] == "mismatch" || (string?)m["schema"] != "valid" ||
                        (string?)m["signature"] != "intact" || (string?)m["signer"] != "trusted") ||
                        valid != (auth && (string?)m["status"] == "verified") || missing != (m["sha256"]!.Type == JTokenType.Null) ||
                        !v5 && missing && (auth || (string?)m["schema"] != "invalid") ||
                        valid && (!(bool)m["uncertaintyConsistent"]! || m["rangeViolations"]!.Any() || !m["signatureAlgorithms"]!.Any()))
                        throw new InvalidDataException("Inconsistent calibration trust");
                    if (valid) trusted.Add(id);
                }
            }
            if (!dcc["meters"]!.Any() && ((string?)dcc["status"] != "not-evaluated" ||
                dcc["balances"]!.Values().Any(v => v.Type != JTokenType.Null)))
                throw new InvalidDataException("Calibration result without meters");
            foreach (var direction in new[] {"charge","discharge"})
            {
                if (dcc["balances"]![direction] is not JObject item) continue;
                if ((string?)item["direction"] != direction || root["policy"]!["energyBalance"] is not JObject rules)
                    throw new InvalidDataException("Invalid calibrated balance");
                var budget = item["budget"]!;
                var terms = budget["terms"]!.ToObject<BalanceTerm[]>()!;
                foreach (var role in new[] {"station","vehicle"})
                {
                    var accepted = (bool)item[role+"DCCTrusted"]!;
                    if (accepted && !trusted.Contains((role,(string?)item[role+"MeterId"])) ||
                        !accepted && terms.Any(t => t.Id == role+".delta" && t.Uncertainty is not null))
                        throw new InvalidDataException("Unproven calibration");
                }
                var actual = MeasurementUncertainty.CalculateEnergyBalance(terms,rules.ToObject<BalancePolicy>()!);
                if (!Json(MeasurementUncertainty.Json(actual)).SequenceEqual(Json(budget)))
                    throw new InvalidDataException("Inconsistent calibrated balance");
            }
        }
    }
}
