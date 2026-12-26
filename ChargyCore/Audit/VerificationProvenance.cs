using Newtonsoft.Json.Linq;
using cloud.charging.open.chargy.Crypto;
using cloud.charging.open.chargy.EV;
using static cloud.charging.open.chargy.Audit.AuditEncoding;

namespace cloud.charging.open.chargy.Audit;

public sealed partial class VerificationReport
{

    // Fingerprints of the configured trust inputs, as ChargyCore.TS describeTrust(). They say what the caller pinned,
    // not which of the keys was used or accepted.
    private static JObject TrustProfile(String configurationSha256, IReadOnlyList<DocumentPublicKey>? evPublicKeys,
                                        MeterTrustPolicy? trust, DCCTrustPolicy? dccTrust)
    {
        var meter   = trust?.Policy();
        var anchors = (evPublicKeys is null ? [] : EVPinsJSON(evPublicKeys).Select(key => (Kind: "ev-key", Value: key))).
                      Concat(trust?.Anchors() ?? []).
                      Concat(dccTrust?.TrustedKeys.Select(key => (Kind: "dcc-key", Value: (JToken) key.ToJSON())) ?? []);
        return new JObject {
            ["profile"]             = "evqi-trust/v1",
            ["configurationSha256"] = configurationSha256,
            ["association"]         = meter?["association"],
            ["evaluatedAt"]         = meter?["evaluatedAt"],
            ["anchors"]             = new JArray(anchors.Select(anchor => new JObject {
                ["kind"] = anchor.Kind, ["sha256"] = Digest(Json(anchor.Value))
            }))
        };
    }

    // Which billing data the session carries and what covers it. No amount is verified.
    private static JArray CostEvidence(ChargingSession session)
        => new(session.CostValues().Select(cost => new JObject {
            ["field"]          = cost.Evidence.Field,
            ["source"]         = cost.Evidence.Source,
            ["meterSignature"] = cost.Evidence.MeterSignature,
            ["verification"]   = cost.Evidence.Verification,
            ["sourceSha256"]   = Digest(session.SourceFile?.Data.ToArray() ?? throw new InvalidDataException("Missing billing source")),
            ["valueSha256"]    = Digest(Json(cost.JSON))
        }));

}
