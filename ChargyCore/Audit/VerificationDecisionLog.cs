using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using cloud.charging.open.chargy.EV;
using static cloud.charging.open.chargy.Audit.AuditEncoding;

namespace cloud.charging.open.chargy.Audit;

/// <summary>Reconstruct decisions from positions in a validated report. All evidence pointers are checked.</summary>
public static class VerificationDecisionLog
{
    private static String Code(String value) => Regex.Replace(value, "([a-z])([A-Z])", "$1_$2").Replace('-', '_').ToUpperInvariant();

    /// <summary>Require the complete canonical decision sequence, including rule versions, operands and report digest.</summary>
    public static Boolean Verify(VerificationReport report, Byte[] bytes) => bytes.SequenceEqual(Create(report));

    /// <summary>Build the decision log for the given producer's canonical bytes.</summary>
    public static Byte[] Create(VerificationReport report)
    {
        var root = report.ToJSON();
        var decisions = new JArray();
        void Add(String rule, String result, String[] paths, String? reason = null, JObject? operands = null, JObject? guard = null)
        {
            foreach (var path in paths)
            {
                JToken? node = root;
                foreach (var segment in path.Split('/').Skip(1))
                    node = node is JArray list ? list[Int32.Parse(segment)] : node?[segment];
                if (node is null) throw new InvalidDataException("Unresolved report pointer " + path);
            }
            var implementation = rule switch {
                "Billing.Evidence" => "CTRSource",
                "Software.Components" or "Trust.Configuration" => "VerificationProvenance",
                "DCC.Certificate" => "DCCVerification",
                "Session.Format" or "Session.Signature" or "Session.PublicKey" or "Session.Completeness" or
                "Session.TimestampOrder" or "EV.Verification" => "SessionVerification",
                "Session.Finding" or "Reading.Finding" or "EV.Finding" or "Reading.Verification" => "VerificationReport",
                "Energy.ImportLimit" => "EnergyQuantities", "Metrology.EnergyBalance" => "MeasurementUncertainty",
                "EV.Reconciliation.Charge" or "EV.Reconciliation.Discharge" => "EVReconciliation",
                "MeterKey.InclusionProof" => "EmbeddedEvidence", "MeterKey.Publication" => "WWCPPOIEvidence",
                "OCMF.MeterKey.HistoricalBinding" or "OCMF.MeterKey.CurrentBinding" => "MeterKeyTrust",
                _ => "chargy"
            };
            var decision = new JObject {
                ["ruleId"] = rule, ["ruleVersion"] = 1, ["implementation"] = implementation + ".ts",
                ["result"] = result, ["reason"] = reason ?? Code(result), ["evidence"] = new JArray(paths)
            };
            if (operands is not null) decision["operands"] = operands;
            if (guard is not null) decision["guardBand"] = guard;
            decisions.Add(decision);
        }
        void Findings(String rule, JToken codes, String path, String related)
        {
            var j = 0;
            foreach (var code in codes.Values<String>())
                Add(rule, "reported", [path + "/" + j++, related], String.IsNullOrEmpty(code) ? "UNSPECIFIED" : code);
        }
        Add("Record.Import", (String)root["importStatus"]!, ["/importStatus","/inputs","/recordWarningCount","/recordErrorCount"]);
        var rejected = (Int32)root["invalidDataSetCount"]!;
        Add("Record.RejectedInputs", rejected.ToString(), ["/invalidDataSetCount","/inputs"],
            rejected == 0 ? "NO_REJECTIONS_REPORTED" : "REJECTED_INPUTS");
        if (report.Version == 7)
        {
            Add("Software.Components","reported",["/software/components"],"BUILD_INPUTS_RECORDED");
            Add("Trust.Configuration","reported",["/policy/trust","/policySha256"],"LOCAL_POLICY_RECORDED");
        }
        var index = 0;
        foreach (var session in root["sessions"]!)
        {
            var s = "/sessions/" + index++;
            var d = s + "/dimensions";
            var dim = session["dimensions"]!;
            String Field(String name) => (String)dim[name]!;
            var verifier = d + "/verifierStatus";
            var cost = 0;
            foreach (var claim in session["costEvidence"] ?? new JArray())
                Add("Billing.Evidence",(string)claim["verification"]!,[s+"/costEvidence/"+cost++,"/inputs"],
                    (string?)claim["meterSignature"] == "not-covered" ? "OUTSIDE_METER_SIGNATURE" : "BILLING_NOT_EVALUATED");
            var certificate = 0;
            foreach (var meter in (report.Version >= 6 ? session["dccVerification"]?["meters"] : null) ?? new JArray())
            {
                var path = s+"/dccVerification/meters/"+certificate++;
                Add("DCC.Certificate",(string)meter["status"]!,
                    [path+"/binding",path+"/schema",path+"/signature",path+"/signer","/policy/dccTrustSha256"]);
            }
            foreach (var direction in new[] { "charge", "discharge" })
            {
                var calibrated = session["dccVerification"]?["balances"]?[direction] as JObject;
                if ((calibrated ?? session["energyBalances"]?[direction] as JObject)?["budget"] is JObject budget &&
                    root["policy"]!["energyBalance"] is JObject policy)
                {

                    Add("Metrology.EnergyBalance", (String)budget["decision"]!,
                        calibrated is null
                            ? [s+"/energyBalances/"+direction, "/policy/energyBalance", d+"/evReconciliation/"+direction]
                            : [s+"/dccVerification/balances/"+direction,"/policy/energyBalance","/policy/dccTrustSha256",d+"/evReconciliation/"+direction],
                        (String)budget["reason"]!, guard: new JObject {
                            ["direction"] = direction, ["tolerance"] = policy["tolerance"], ["coverageFactor"] = policy["coverageFactor"],
                            ["residual"] = budget["residual"], ["varianceJoulesSquared"] = budget["varianceJoulesSquared"],
                            ["expandedUncertainty"] = budget["expandedUncertainty"]
                        });
                }
            }
            Findings("Session.Finding", session["errorCodes"]!, s+"/errorCodes", s+"/status");
            Add("Session.Format",Field("format"),[d+"/format",s+"/context",verifier]);
            Add("Session.Signature",Field("signature"),[d+"/signature",d+"/signatureScope",d+"/readings",verifier]);
            Add("Session.PublicKey",Field("publicKey"),[d+"/publicKey",s+"/errorCodes",verifier]);
            Add("Session.Completeness",Field("completeness"),[d+"/completeness",s+"/measurements"]);
            Add("Session.TimestampOrder",Field("timestampOrder"),[d+"/timestampOrder",s+"/measurements"]);
            var trust = new List<String> { d+"/keyTrust" };
            if (dim["proofChecks"] is JArray checks)
                for (var j = 0; j < checks.Count; j++)
                {
                    var path = d+"/proofChecks/"+j;
                    Add("MeterKey.InclusionProof",(String)checks[j]["status"]!,[path,"/policy/meterKeyTrustSha256"],(String?)checks[j]["reason"]);
                    var k = 0;
                    foreach (var publication in checks[j]["publications"]!)
                        Add("MeterKey.Publication",(String)publication["publication"]!,[path+"/publications/"+k++,path+"/commitIds"]);
                }
            if (dim["keyEvidence"] is JObject keys)
            {
                trust.Add(d+"/keyEvidence");
                var j = 0;
                foreach (var doc in keys["documents"]!)
                    Add((String?)keys["association"] == "historical-attestation" ? "OCMF.MeterKey.HistoricalBinding" : "OCMF.MeterKey.CurrentBinding",
                        (String)doc["status"]!,[d+"/keyEvidence/documents/"+j++,d+"/keyEvidence/minimumOperators",d+"/keyEvidence/evaluatedAt","/policy/meterKeyTrustSha256"]);
            }
            if (dim["proofChecks"] is JArray) trust.Add(d+"/proofChecks");
            Add("MeterKey.Trust",Field("keyTrust"),trust.ToArray());

            var eligible = Field("verifierStatus") == "ValidSignature";
            var stopped = false;
            var imports = 0;
            var series = 0;
            foreach (var measurement in session["measurements"]!)
            {
                var m = s+"/measurements/"+series++;
                var n = 0;
                foreach (var reading in measurement["readings"]!)
                {
                    var r = m+"/readings/"+n++;
                    Add("Reading.Verification",(String?)reading["status"] ?? "not-evaluated",[r,m+"/meterId",d+"/signatureScope"]);
                    Findings("Reading.Finding",reading["errorCodes"]!,r+"/errorCodes",r);
                }
                if ((String?)measurement["direction"] != "charge") continue;
                imports++;
                String[] evidence = [m+"/direction",m+"/energyDelta",m+"/readings","/policy/totalEnergy",verifier];
                if (!eligible || stopped || (String?)measurement["energyDelta"] is not { } delta)
                {
                    Add("Energy.ImportLimit","not-evaluated",evidence,!eligible ? "VERIFIER_NOT_VALID" :
                        stopped ? "PRIOR_IMPORT_IMPLAUSIBLE" : "ENERGY_DELTA_UNAVAILABLE");
                    continue;
                }
                var rule = root["policy"]!["totalEnergy"] as JObject;
                var op = (String?)rule?["operator"];
                var decision = EnergyQuantities.AssessImportLimit(ExactDecimal.Parse(delta[..^2]),op,
                    rule is null ? null : EnergyQuantities.StationEnergyJoules(rule["threshold"],(String?)rule["unit"],0));
                stopped = decision.Result == "implausible";
                Add("Energy.ImportLimit",decision.Result,evidence,decision.Reason,new JObject {
                    ["delta"] = delta, ["operator"] = op, ["threshold"] = decision.Threshold is { } t ? t.ToFixed()+" J" : null
                });
            }
            var total = Field("totalEnergyPlausibility");
            Add("Energy.TotalPlausibility",total,[d+"/totalEnergyPlausibility",verifier,"/policy/totalEnergy",s+"/measurements",s+"/errorCodes"],
                !eligible ? "VERIFIER_NOT_VALID" : imports == 0 ? "NO_IMPORT_REGISTER" : Code(total));
            Add("EV.Verification",Field("ev"),[d+"/ev",s+"/evFindingCodes","/policy/evPublicKeysSha256"]);
            Findings("EV.Finding",session["evFindingCodes"]!,s+"/evFindingCodes",d+"/ev");
            foreach (var dir in new[] { "charge", "discharge" })
                Add("EV.Reconciliation."+Char.ToUpperInvariant(dir[0])+dir[1..],(String)dim["evReconciliation"]![dir]!,
                    [d+"/evReconciliation/"+dir,s+"/evFindingCodes"]);
            var status = (String)session["status"]!;
            Add("Session.Status",status,[s+"/status",verifier,d+"/totalEnergyPlausibility",s+"/errorCodes"],
                status == Field("verifierStatus") ? "VERIFIER_STATUS" :
                total == "implausible" && status == "InplausibleMeasurement" ? "PLAUSIBILITY_OVERRIDE" : "STATUS_DIFFERS");
        }
        return Json(new JObject {
            ["@context"] = "https://open.charging.cloud/contexts/evqi/verificationDecisionLog/v" + (report.Version == 7 ? "3" : report.Version == 6 ? "2" : "1"),
            ["reportSha256"] = report.Sha256, ["policySha256"] = root["policySha256"], ["decisions"] = decisions
        });
    }
}
