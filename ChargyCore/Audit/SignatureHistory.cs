using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using cloud.charging.open.chargy.Crypto;
using cloud.charging.open.chargy.EV;
using cloud.charging.open.chargy.Formats.ChargePoint;

namespace cloud.charging.open.chargy.Audit;

/// <summary>External, role-specific assignment of a key to a subject, with an exclusive upper bound.</summary>
/// <param name="Profile">The signature profile the binding applies to.</param>
/// <param name="Role">meter, stationSession, chargingStation, electricVehicle or stationCountersignature.</param>
/// <param name="Subject">The subject the key is assigned to.</param>
/// <param name="KeyId">The key's identifier.</param>
/// <param name="ValidFrom">First instant of the assignment.</param>
/// <param name="ValidUntil">Instant from which the assignment no longer holds (exclusive upper bound).</param>
public sealed record HistoricalBinding(String Profile, String Role, String Subject, String KeyId, Int64 ValidFrom, Int64 ValidUntil)
{
    internal JObject ToJSON() => new() {
        ["profile"] = Profile, ["role"] = Role, ["subject"] = Subject, ["keyId"] = KeyId, ["validFrom"] = ValidFrom, ["validUntil"] = ValidUntil
    };
}

/// <summary>The externally authorized signer roles a long-term v2 or v3 report checks historical signatures against.</summary>
public sealed record SignatureHistoryOptions(IReadOnlyList<HistoricalBinding> Bindings)
{
    internal JObject ToJSON() => new() { ["bindings"] = new JArray(Bindings.Select(b => b.ToJSON())) };
}

/// <summary>One instance per replay. Never reconstruct signer identity from an archived result.</summary>
internal sealed class SignatureHistory
{
    private static readonly HashSet<String> Roles = ["meter", "stationSession", "chargingStation", "electricVehicle", "stationCountersignature"];

    private sealed record Timeline(CryptoAssessment? AtEvent, CryptoAssessment? AtProof, CryptoAssessment AtEvaluation)
    {
        internal void Write(JObject row)
        {
            row["atEvent"] = AtEvent?.ToJSON();
            row["atProof"] = AtProof?.ToJSON();
            row["atEvaluation"] = AtEvaluation.ToJSON();
        }
    }

    private sealed record Claim(Int32 Session, String Path, String Profile, String Role, String? Subject, String? KeyId, String Algorithm,
                                String? PayloadSha256, String Signature, String Authorization);

    /// <summary>One live session of the replay and its proof checks, as built for the fresh report.</summary>
    internal sealed record Source(ChargingSession Session, JArray? ProofChecks);

    private readonly PolicyTimeline policy;
    private readonly Int64 now;
    private readonly Int64? proof;
    private readonly Dictionary<String, List<(Int32 Index, HistoricalBinding Row)>> windows = new(StringComparer.Ordinal);

    internal SignatureHistoryOptions Options { get; }
    internal JArray Signatures { get; } = [];
    internal JArray Publications { get; } = [];
    internal Int32 AssessedReadings { get; private set; }

    private static String BindingKey(String profile, String role, String? subject, String? keyId)
        => new JArray(profile, role, (Object?) subject ?? JValue.CreateNull(), (Object?) keyId ?? JValue.CreateNull()).ToString(Newtonsoft.Json.Formatting.None);

    internal SignatureHistory(SignatureHistoryOptions options, PolicyTimeline policy, Int64 now, Int64? proof)
    {
        if (options?.Bindings is null) throw new ArgumentException("Missing historical bindings");
        Options = options with { Bindings = options.Bindings.Select(b => b with { }).ToArray() };
        this.policy = policy;
        this.now = now;
        this.proof = proof;
        for (var i = 0; i < Options.Bindings.Count; i++)
        {
            var row = Options.Bindings[i];
            if (row is null || row.Role is null || !Roles.Contains(row.Role) || String.IsNullOrWhiteSpace(row.Subject) ||
                String.IsNullOrWhiteSpace(row.Profile) || row.KeyId is null || !Regex.IsMatch(row.KeyId, @"\A[0-9a-f]{64}\z") ||
                !PolicyTimeline.Instant(row.ValidFrom) || !PolicyTimeline.Instant(row.ValidUntil) || row.ValidUntil <= row.ValidFrom)
                throw new ArgumentException("Invalid historical binding");
            var key = BindingKey(row.Profile, row.Role, row.Subject, row.KeyId);
            if (!windows.TryGetValue(key, out var list)) windows[key] = list = [];
            list.Add((i, row));
        }
        foreach (var list in windows.Values)
        {
            list.Sort((a, b) => a.Row.ValidFrom.CompareTo(b.Row.ValidFrom));
            var until = Int64.MinValue;
            foreach (var (_, row) in list)
            {
                if (row.ValidFrom < until) throw new ArgumentException("Ambiguous historical binding");
                until = row.ValidUntil;
            }
        }
    }

    internal static Int64? Time(JToken? value) => value?.Type == JTokenType.String ? Time((String?)value) : null;

    internal static Int64? Time(String? value)
    {
        if (value is null) return null;
        var match = Regex.Match(value, @"\A(\d{4}-\d{2}-\d{2})T(?:[01]\d|2[0-3]):[0-5]\d:[0-5]\d(?:\.\d{1,3})?(?:Z|([+-]\d\d):?(\d\d))\z",
                                RegexOptions.CultureInvariant);
        if (!match.Success || !DateTime.TryParseExact(match.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                                      DateTimeStyles.None, out _))
            return null;
        var normalized = match.Groups[2].Success ? value[..match.Groups[2].Index] + match.Groups[2].Value + ":" + match.Groups[3].Value : value;
        if (!DateTimeOffset.TryParse(normalized, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)) return null;
        var at = parsed.ToUnixTimeMilliseconds();
        return PolicyTimeline.Instant(at) ? at : null;
    }

    // ChargePoint signs the original JSON. A surrounding CTR can supply different
    // station or time fields, so only use the signed claims as authorization inputs.
    private static (String Subject, Int64 At)? SessionScope(ChargingSession source)
    {
        try
        {
            var raw = ChargyLib.ParseJSONWithoutDuplicateKeys(ChargePointCrypt01.WithoutByteOrderMark(ChargePointCrypt01.SignedText(source.Original ?? "")));
            var info = raw["additional_info"] as JObject ?? raw;
            if (info["station_mac"] is not JValue { Type: JTokenType.String } mac || (String?)mac is not { Length: > 0 } macText ||
                info["outlet"] is not JValue { Type: JTokenType.Integer } outlet)
                return null;
            var subject = macText + "-" + ((Int64)outlet).ToString(CultureInfo.InvariantCulture);
            var at = Time(source.End);
            if (at is null || subject != source.EVSEId) return null;
            Boolean Matches(JToken? t) => t is JValue v && v.Type is JTokenType.Integer or JTokenType.Float &&
                                           (Decimal)v * 1000 == at.Value;
            if (ReferenceEquals(info, raw)) return Matches(raw["end_time"]) ? (subject, at.Value) : null;
            foreach (var list in new[] { raw["energy"], raw["parking"] })
                if (list is JArray items && items.Any(item => Matches((item as JObject)?["end_time_utc"])))
                    return (subject, at.Value);
        }
        catch (Exception) { /* No unambiguous signed identity and time. */ }
        return null;
    }

    private Timeline Assess(String algorithm, String? key, Int64? at, Int64? revoked = null)
        => new(at is null ? null : policy.Assess(algorithm, key, at.Value, revoked),
               proof is null ? null : policy.Assess(algorithm, key, proof.Value, revoked),
               policy.Assess(algorithm, key, now, revoked));

    private static String StatusOf(Timeline history)
    {
        if (history.AtEvent is not { } atEvent) return "unproven";
        if (atEvent.At > (history.AtProof ?? history.AtEvaluation).At) return "chronologyConflict";
        if (new[] { atEvent, history.AtProof }.Any(p => p is not null && p.Invalid)) return "rejected";
        return atEvent.Algorithm == "acceptable" && atEvent.Key == "valid" &&
               history.AtProof is { Algorithm: "acceptable", Key: "valid" } ? "supported" : "unproven";
    }

    private String Add(Claim claim, Int64? at, IReadOnlyList<String>? primary = null)
    {
        var timeline = Assess(claim.Algorithm, claim.KeyId, at);
        Int32? binding = null;
        if (windows.TryGetValue(BindingKey(claim.Profile, claim.Role, claim.Subject, claim.KeyId), out var list))
            foreach (var (index, row) in list)
                if (at is { } t && t >= row.ValidFrom && t < row.ValidUntil) { binding = index; break; }
        var status = StatusOf(timeline);
        var reason = status;
        if (claim.Signature is "unknownPublicKey" or "unsupportedAlgorithm")
        {
            status = "unproven";
            reason = claim.Signature;
        }
        else if (claim.Signature != "validSignature" || claim.Authorization == "rejected")
        {
            status = "rejected";
            reason = claim.Signature != "validSignature" ? "signature-failed" : "role-rejected";
        }
        else if (primary?.Any(s => s is "rejected" or "chronologyConflict") == true)
        {
            status = "rejected";
            reason = "primary-rejected";
        }
        else if (status == "supported")
        {
            if (claim.Authorization != "authorized") reason = "role-unproven";
            else if (binding is null) reason = "missing-binding";
            else if (primary is not null && (primary.Count == 0 || primary.Any(s => s != "supported"))) reason = "primary-unproven";
            if (reason != "supported") status = "unproven";
        }
        else if (status == "unproven")
            reason = at is null ? "missing-time" : proof is null ? "missing-proof" : "incomplete-history";
        else if (status == "rejected") reason = "invalid-history";
        var authorization = binding is null && claim.Authorization == "authorized" ? "unproven" : claim.Authorization;
        var json = new JObject {
            ["session"] = claim.Session, ["path"] = claim.Path, ["profile"] = claim.Profile, ["role"] = claim.Role,
            ["subject"] = claim.Subject, ["keyId"] = claim.KeyId, ["algorithm"] = claim.Algorithm, ["payloadSha256"] = claim.PayloadSha256,
            ["signature"] = claim.Signature, ["authorization"] = authorization
        };
        timeline.Write(json);
        json["binding"] = binding;
        json["historicalStatus"] = status;
        json["reason"] = reason;
        Signatures.Add(json);
        return status;
    }

    private void Receipts(Int32 session, String path, EVSignaturesResult signatureVerification, EVSignaturesResult? countersignatureVerification)
    {
        List<String> Assess(EVSignaturesResult verification, IReadOnlyList<String>? primary)
        {
            var result = new List<String>();
            for (var i = 0; i < verification.Signatures.Count; i++)
            {
                var math = verification.Signatures[i];
                if (!ReplayFacts.Receipts.TryGetValue(math, out var scope)) { result.Add("unproven"); continue; }
                ReplayFacts.Material.TryGetValue(math, out var material);
                result.Add(Add(new(session, path + (primary is not null ? "/stationCountersignatures/" : "/signatures/") + i,
                                   scope.Profile, scope.Role, scope.Subject, material?.KeyId, math.Algorithm ?? "", material?.PayloadSha256,
                                   math.Status.AsText(),
                                   verification.Assessments.ElementAtOrDefault(i)?.Authorization.AsText() ?? "unproven"),
                               Time(scope.Timestamp), primary));
            }
            return result;
        }
        var primary = Assess(signatureVerification, null);
        if (countersignatureVerification is not null) Assess(countersignatureVerification, primary);
    }

    private void Checkpoints(Int32 session, JArray? checks)
    {
        if (checks is null) return;
        for (var check = 0; check < checks.Count; check++)
        {
            var row = (JObject)checks[check];
            ReplayFacts.CheckpointReaders.TryGetValue(row, out var read);
            var publications = row["publications"] as JArray ?? [];
            for (var i = 0; i < publications.Count; i++)
            {
                var publication = publications[i];
                var reader = read?.Invoke(i);
                var eligible = new HashSet<Int32>();
                var possible = new HashSet<Int32>();
                var candidates = new JArray();
                var j = 0;
                foreach (var s in reader?.Candidates ?? [])
                {
                    var timeline = Assess(s.Algorithm, s.KeyId, s.SignedAt, s.RevokedFrom);
                    var eligibility = StatusOf(timeline);
                    if (eligibility == "supported") eligible.Add(j);
                    if (eligibility is "unproven" or "supported") possible.Add(j);
                    var candidate = new JObject { ["role"] = s.Role, ["signer"] = s.Signer, ["signedAt"] = s.SignedAt, ["keyId"] = s.KeyId,
                                                  ["algorithm"] = s.Algorithm, ["revokedFrom"] = s.RevokedFrom };
                    timeline.Write(candidate);
                    candidate["eligibility"] = eligibility;
                    candidates.Add(candidate);
                    j++;
                }
                var quorum = reader?.Verify(eligible);
                var status = quorum is not null ? "supported" : reader is null || reader.Verify(possible) is not null ? "unproven" : "rejected";
                Publications.Add(new JObject {
                    ["session"] = session, ["check"] = check, ["commitId"] = publication["commitId"]?.DeepClone(),
                    ["checkpointId"] = publication["checkpointId"]?.DeepClone(), ["requiredWitnesses"] = reader?.RequiredWitnesses,
                    ["candidates"] = candidates, ["signedBy"] = new JArray(quorum?.SignedBy ?? []),
                    ["witnessedBy"] = new JArray(quorum?.WitnessedBy ?? []), ["historicalStatus"] = status
                });
            }
        }
    }

    internal void Collect(IReadOnlyList<Source> sessions)
    {
        for (var session = 0; session < sessions.Count; session++)
        {
            var source = sessions[session].Session;
            Checkpoints(session, sessions[session].ProofChecks);
            if (ReplayFacts.Material.TryGetValue(source, out var material) &&
                source.VerificationResult?.Status == SessionVerificationResult.ValidSignature)
            {
                var scope = SessionScope(source);
                Add(new(session, "/signature", material.Profile, "stationSession", scope?.Subject, material.KeyId, material.Algorithm,
                        material.PayloadSha256, "validSignature", "authorized"), scope?.At);
            }
            for (var m = 0; m < source.Measurements.Count; m++)
            {
                var measurement = source.Measurements[m];
                for (var r = 0; r < measurement.Values.Count; r++)
                {
                    var value = measurement.Values[r];
                    if (value.Result?.Status != VerificationResult.ValidSignature) continue;
                    if (!ReplayFacts.Material.TryGetValue(value.Result, out var signed)) continue;
                    ReplayFacts.Scopes.TryGetValue(value.Result, out var scope);
                    var at = Time(value.Timestamp);
                    var matches = scope is null || (scope.Subject == measurement.EnergyMeterId && (scope.At is null || scope.At == at));
                    AssessedReadings++;
                    Add(new(session, "/measurements/" + m + "/values/" + r, signed.Profile, "meter", scope?.Subject ?? measurement.EnergyMeterId,
                            signed.KeyId, signed.Algorithm, signed.PayloadSha256, "validSignature", matches ? "authorized" : "rejected"), at);
                }
            }
            if (source.EVVerificationResult is not { } ev) continue;
            for (var i = 0; i < ev.EVMeasurementResults.Count; i++)
                foreach (var v in ev.EVMeasurementResults[i].ValueResults)
                    Receipts(session, "/evMeasurements/" + i + "/values/" + v.Index, v.SignatureVerification, v.CountersignatureVerification);
            for (var i = 0; i < ev.ClockComparisonResults.Count; i++)
                foreach (var v in ev.ClockComparisonResults[i].ValueResults)
                    Receipts(session, "/clockComparisons/" + i + "/values/" + v.Index, v.SignatureVerification, v.CountersignatureVerification);
            foreach (var v in ev.EVConfirmationResults ?? [])
                Receipts(session, "/evConfirmations/" + v.Index, v.SignatureVerification, v.CountersignatureVerification);
            foreach (var v in ev.ScheduledReadingResults ?? [])
                Receipts(session, "/scheduledReadingRequests/" + v.Index, v.SignatureVerification, null);
            for (var i = 0; i < (ev.ControlPilotResult?.Events.Count ?? 0); i++)
                Receipts(session, "/controlPilotResult/events/" + i, ev.ControlPilotResult!.Events[i].SignatureVerification, null);
        }
    }
}
