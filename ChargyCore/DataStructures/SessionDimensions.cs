using System.Globalization;
using System.Text.RegularExpressions;
using cloud.charging.open.chargy.Audit;
using Newtonsoft.Json.Linq;
using cloud.charging.open.chargy.EV;
using cloud.charging.open.chargy.Formats.EDL40;
using cloud.charging.open.chargy.Formats.OCMF;
using S = cloud.charging.open.chargy.SessionVerificationResult;
using R = cloud.charging.open.chargy.VerificationResult;

namespace cloud.charging.open.chargy;

/// <summary>Register position, directed energy and independent exclusion rule.</summary>
public sealed record RegisterAssessment(Int32 Index, String Direction, EnergyResult Delta, EnergyDecision Decision);

/// <summary>Per-reading position and native status. An absent result remains null.</summary>
public sealed record ReadingAssessment(Int32 Measurement, Int32 Index, VerificationResult? Status, String Outcome);

/// <summary>Independent outcomes. Use VerifierStatus for the original cryptographic result.</summary>
public sealed record SessionDimensions(
    SessionVerificationResult VerifierStatus, String Format, String Completeness, String TimestampOrder,
    String SignatureScope, String Signature, IReadOnlyList<ReadingAssessment> Readings,
    String PublicKey, String KeyTrust, String TotalEnergyPlausibility, IReadOnlyList<RegisterAssessment> Registers,
    EVVerificationStatus? EV, String Charge, String Discharge)
{
    internal static SessionDimensions Evaluate(ChargingSession session, S status, IReadOnlyCollection<String> conflicts,
                                               IReadOnlyList<RegisterAssessment> energy)
    {
        const String prefix = "https://open.charging.cloud/contexts/SessionSignatureFormats/";
        const String skipped = "not-evaluated";
        var ocmf = session.JSONLDContext.Contains(prefix + "OCMFv1.0+json");
        var format = status switch { S.UnknownSessionFormat => "unknown", S.InvalidSessionFormat => "invalid", _ => "recognized" };
        var scope = session.JSONLDContext.Contains(prefix + "ChargePointCrypt01+json") ? "session" :
                    format == "unknown" ? "unknown" : "readings";
        var readings = new List<ReadingAssessment>();
        var order = session.Measurements.Count == 0 ? skipped : "increasing";
        var completeness = status == S.AtLeastTwoMeasurementsRequired ? "incomplete" :
                           ocmf && session.Measurements.Count != 0 ? "complete" : skipped;
        var supplementary = ocmf ? OCMFSeries.Supplementary(session.Measurements) : null;
        for (var i = 0; i < session.Measurements.Count; i++)
        {
            var values = session.Measurements[i].Values;
            // The document of a single further reading states the begin and the end itself.
            var single = supplementary?.Contains(session.Measurements[i]) == true;
            if (ocmf && !single && completeness != "incomplete")
            {
                // The series as the record shows it. Whether that is what was signed, is the verdict on the signature.
                var shown = (session.SourceJSON?["measurements"] as JArray)?.ElementAtOrDefault(i)?["values"] as JArray;
                var tx = values.Select((v, j) => (v as OCMFMeasurementValue ?? v.ReverifiedOCMF)?.Transaction
                                                     ?? (shown?.ElementAtOrDefault(j) as JObject)?["transaction"]?.Value<String>()).ToArray();
                if (tx.Length < 2)
                    completeness = "incomplete";
                else if (tx.All(t => t is null))
                    completeness = skipped;
                else if (tx[0] != "B" || !OCMFSeries.IsStopCode(tx[^1]) || tx[1..^1].Any(t => t == "B" || OCMFSeries.IsStopCode(t)))
                    completeness = "incomplete";
                else if (tx.Contains(null))
                    completeness = skipped;
            }
            DateTimeOffset? previous = null;
            for (var j = 0; j < values.Count; j++)
            {
                var value = values[j];
                var stamp = value.Timestamp.Replace(',', '.');
                if (single)
                {
                    // One reading has no order.
                }
                else if (values.Count < 2 || !Regex.IsMatch(stamp, @"\A\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d{1,3})?(?:Z|[+-]\d\d:?\d\d)\z") ||
                    !DateTimeOffset.TryParse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
                {
                    if (order != "non-increasing") order = skipped;
                }
                else
                {
                    if (time <= previous) order = "non-increasing";
                    previous = time;
                }
                var native = value.Result?.Status;
                readings.Add(new(i, j, native, native switch {
                    R.ValidSignature or R.ValidStartValue or R.ValidIntermediateValue or R.ValidStopValue => "valid",
                    R.InvalidSignature or R.InvalidStartValue or R.InvalidIntermediateValue or R.InvalidStopValue => "invalid",
                    _ => skipped
                }));
            }
            if (values.Count == 0 && order != "non-increasing") order = skipped;
        }

        // A signed document is missing. The signatures of the others stay valid.
        if (ocmf && OCMFSeries.HasPaginationGap(session.Measurements)) completeness = "incomplete";

        var valid = readings.Any(r => r.Outcome == "valid");
        var signature = scope switch {
            "session" => status switch { S.ValidSignature => "valid", S.InvalidSignature => "invalid", _ => skipped },
            "unknown" => skipped,
            _ => readings.Any(r => r.Outcome == "invalid") ? "invalid" : !valid ? skipped :
                 readings.Any(r => r.Outcome == skipped) || status == S.InvalidSignature ? "partial" : "valid"
        };
        var key = session.Measurements.Any(m => conflicts.Contains(m.EnergyMeterId)) ? "conflict" :
                  status == S.InvalidPublicKey || readings.Any(r => r.Status == R.InvalidPublicKey) ? "invalid" :
                  status == S.UnknownPublicKeyFormat || readings.Any(r => r.Status == R.UnknownPublicKeyFormat) ? "unsupported" :
                  status == S.PublicKeyNotFound || readings.Any(r => r.Status == R.PublicKeyNotFound) ? "missing" :
                  valid || status == S.ValidSignature ? "used" : skipped;
        var imports = energy.Where(e => e.Direction == "charge").ToArray();
        var plausibility = status != S.ValidSignature ? skipped : imports.Any(e => e.Decision.Result == "implausible") ? "implausible" :
                           imports.Length > 0 && imports.All(e => e.Decision.Result == "plausible") ? "plausible" : skipped;
        var ev = session.EVVerificationResult;
        // A certificate nobody could evaluate says nothing about the EV.
        var onlyUnevaluatedDCC = ev is { DCCVerification.Status: skipped, ClockComparisonResults.Count: 0, EVMeasurementResults.Count: 0,
                                         ControlPilotResult: null, ReconciliationResult: null } &&
                                 ev.EVConfirmationResults is not { Count: > 0 } && ev.ScheduledReadingResults is not { Count: > 0 };
        return new(status, format, completeness, order, scope, signature, readings, key, skipped, plausibility, energy,
                   onlyUnevaluatedDCC ? null : ev?.Status, ev?.ReconciliationResult?.Charge?.Verdict ?? skipped, ev?.ReconciliationResult?.Discharge?.Verdict ?? skipped);
    }

    /// <summary>
    /// Algorithms of valid signatures of this session whose curve has less than the
    /// security level recommended today: the 192 and 224 bit curves of older meters.
    /// </summary>
    internal static IReadOnlyList<String> OutdatedSignatureAlgorithms(ChargingSession session)
    {
        static String? Algorithm(Object signed) => ReplayFacts.Material.TryGetValue(signed, out var material) ? material.Algorithm : null;

        // ChargePoint signs the session, the other formats sign readings. The document
        // of a valid OCMF reading is the one it was verified with, never one a file states.
        return [.. session.Measurements.SelectMany(measurement => measurement.Values).
                                        Where     (value => value.Result?.Status == R.ValidSignature).
                                        Select    (value => Algorithm(value.Result!) ?? OCMFSeries.ReadingOf(value)?.Document.SignatureAlgorithmName).
                                        Append    (Algorithm(session)).
                                        OfType<String>().
                                        Where     (name => name.StartsWith("ECDSA-secp192", StringComparison.Ordinal) ||
                                                           name.StartsWith("ECDSA-secp224", StringComparison.Ordinal)).
                                        Distinct  (StringComparer.Ordinal).
                                        Order     (StringComparer.Ordinal)];
    }

    /// <summary>
    /// An ISA-EDL40 meter signs in the list name whether a document is from the
    /// start, the course or the end of a transaction. States what the last document
    /// of a validly signed session is, when none of them is from the end. A list name
    /// Chargy does not know says nothing about the transaction.
    /// </summary>
    internal static String? UnfinishedISATransaction(ChargingSession session)
    {
        var names = new HashSet<String>(StringComparer.Ordinal);

        foreach (var value in session.Measurements.SelectMany(measurement => measurement.Values))
        {
            // The signed data of a valid reading is the one read again from the original.
            if (value.Result is not { Status: R.ValidSignature } result                     ||
                !ReplayFacts.Material.TryGetValue(result, out var material)                 ||
                material.Profile != nameof(EDL40Variant.ISA_EDL_40_P)                       ||
                ((value as EDL40MeasurementValue)?.Document.SignedData ??
                 value.FormatProperties?["edl40Document"]?.Value<String>("signedData")) is not { Length: 640 } signedData)
            {
                return null;
            }

            names.Add(signedData[(2 * 268)..(2 * 274)]);
        }

        var started = names.Remove("8180816200ff");
        var updated = names.Remove("8180816201ff");

        return names.Count > 0 ? null : updated ? "UPDATE" : started ? "START" : null;
    }
}
