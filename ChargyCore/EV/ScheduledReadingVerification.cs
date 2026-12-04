/*
 * Copyright (c) 2018-2026 GraphDefined GmbH <achim.friedland@graphdefined.com>
 * This file is part of ChargyCore <https://github.com/OpenChargingCloud/ChargyCore.NET>
 *
 * Licensed under the Affero GPL license, Version 3.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *     http://www.gnu.org/licenses/agpl.html
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

#region Usings

using System.Text.RegularExpressions;

using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.Crypto;

using static cloud.charging.open.chargy.EV.EVMetrologicalCBOR;

#endregion

namespace cloud.charging.open.chargy.EV
{

    /// <summary>
    /// The verification of bidirectional scheduled signed meter reading
    /// requests, e.g. for tariff changes, Smart Charging, grid power
    /// constraints and settlement boundaries.
    /// </summary>
    public static partial class ScheduledReadingVerification
    {

        #region Data

        private static readonly String[] clockReferences = [ "utc", "ev", "evse", "meter" ];

        [GeneratedRegex(@"\.(\d+)")]
        private static partial Regex Fraction();

        private sealed record Candidate(JObject Reading, ExactDecimal Deviation, Boolean Within);

        private sealed record SideResult(Boolean Fulfilled, Boolean Ambiguous, Boolean Unresolved, ExactDecimal? Deviation);

        #endregion


        #region VerifyScheduledReadingRequests(Requests, Session, Document, PublicKeys = null, ClockStepThreshold = null)

        /// <summary>
        /// Verify the scheduled reading requests of a charging session: their
        /// signatures, whether the station and the EV each captured exactly one
        /// matching reading within the allowed time deviation (aligned through
        /// the clock comparison series), and whether a missed reading is
        /// documented by a SCHEDULED_READING_MISSED log message.
        /// </summary>
        /// <param name="Requests">The scheduled reading requests.</param>
        /// <param name="Session">The charging session, as JSON.</param>
        /// <param name="Document">The charge transparency record it is part of, as JSON.</param>
        /// <param name="PublicKeys">Caller-supplied trusted keys; null to fall back to the keys the document lists.</param>
        /// <param name="ClockStepThreshold">The smallest unexplained offset jump that counts as a clock step (default "500 ms").</param>
        public static IReadOnlyList<ScheduledReadingVerificationResult> VerifyScheduledReadingRequests(JArray                             Requests,
                                                                                                       JObject                            Session,
                                                                                                       JObject                            Document,
                                                                                                       IReadOnlyList<DocumentPublicKey>?  PublicKeys           = null,
                                                                                                       String?                            ClockStepThreshold   = null)
        {

            var results    = new List<ScheduledReadingVerificationResult>();
            var requests   = Requests.Select(request => request as JObject ?? []).ToArray();

            var threshold  = ParseMetrologicalDurationToMs(ClockStepThreshold ?? "500 ms") ?? 500;

            var invalid    = new HashSet<JObject>(
                                 EVJSON.Objects(Session["clockComparisons"]).
                                        Where(series => EVClockAlignment.VerifyClockComparisonSeries(series, Document, Session, PublicKeys, null, ClockStepThreshold).Status == EVVerificationStatus.Invalid),
                                 ReferenceEqualityComparer.Instance
                             );

            var station    = ResolveSide(requests, Session, "station", threshold, invalid);
            var ev         = ResolveSide(requests, Session, "ev",      threshold, invalid);

            for (var index = 0; index < requests.Length; index++)
            {

                var request     = requests[index];
                var findings    = new List<EVFinding>();
                var hasError    = false;
                var hasWarning  = false;
                var id          = EVJSON.JSString(request["@id"]);

                if (!EVJSON.ParseTimestampMs(EVJSON.JSString(request["targetTimestamp"])).HasValue)
                {
                    hasError = true;
                    findings.Add(EVFinding.Error("SCHEDULED_READING_INVALID_TARGET_TIMESTAMP",
                                                 $"Scheduled reading request '{id}' has invalid targetTimestamp '{EVJSON.JSString(request["targetTimestamp"])}'."));
                }

                var maxDeviationMs = ParseMetrologicalDurationToMs(EVJSON.Str(request["maxTimeDeviation"]));

                if (!maxDeviationMs.HasValue || maxDeviationMs.Value.IsNegative)
                {
                    hasError = true;
                    findings.Add(EVFinding.Error("SCHEDULED_READING_INVALID_TOLERANCE",
                                                 $"Scheduled reading request '{id}' has invalid maxTimeDeviation '{EVJSON.JSString(request["maxTimeDeviation"])}'."));
                }

                var stationMatch  = station[index];
                var evMatch       = ev[index];
                var uniqueId      = request["@id"] is JValue { Type: JTokenType.String } requestId &&
                                    requestId.Value<String>()!.Length > 0 &&
                                    requests.Count(other => EVJSON.StrictEquals(other["@id"], requestId)) == 1;

                if (!uniqueId)
                    findings.Add(EVFinding.Error("SCHEDULED_READING_REQUEST_ID_AMBIGUOUS",
                                                 "Request ID is missing or duplicated."));

                var stationFulfilled = uniqueId && stationMatch.Fulfilled;
                var evFulfilled      = uniqueId && evMatch.     Fulfilled;

                if (stationMatch.Unresolved || evMatch.Unresolved)
                    findings.Add(EVFinding.Warning("SCHEDULED_READING_TIME_UNRESOLVED",
                                                   "Clock identity, coverage or uncertainty prevents a timing verdict."));

                if (stationMatch.Ambiguous || evMatch.Ambiguous)
                    findings.Add(EVFinding.Warning("SCHEDULED_READING_AMBIGUOUS",
                                                   "More than one reading or request qualifies for the same assignment."));

                var missedLogEventFound = uniqueId && FindMissedLogEvent(request["@id"]!, Session);

                var acknowledgementStatus = EVJSON.Str((request["acknowledgement"] as JObject)?["status"]);
                var wasScheduled          = request.Property("acknowledgement") is null ||
                                            acknowledgementStatus is "Scheduled" or "Accepted";

                if (wasScheduled && (!stationFulfilled || !evFulfilled))
                {

                    hasWarning = true;

                    if (missedLogEventFound)
                        findings.Add(EVFinding.Warning("SCHEDULED_READING_MISSED_DOCUMENTED",
                                                       $"Scheduled reading '{id}' was not captured on both sides within ±{maxDeviationMs?.ToString() ?? "?"} ms, documented by SCHEDULED_READING_MISSED."));

                    else
                        findings.Add(EVFinding.Warning("SCHEDULED_READING_UNFULFILLED",
                                                       $"Scheduled reading '{id}' missing timely capture (stationFulfilled={(stationFulfilled ? "true" : "false")}, evFulfilled={(evFulfilled ? "true" : "false")}) without SCHEDULED_READING_MISSED log event."));

                }

                var policy                 = new EVReceiptPolicy(
                                                 EVReceipt.ScheduledReading,
                                                 EVJSON.JSString(request["issuerRole"]),
                                                 EVSignaturePolicy.CreateEVSignatureContext(EVReceipt.ScheduledReading, Session)
                                             );

                var signatureVerification  = EVSignaturePolicy.VerifyEVSignatures(request, Document, "signatures", PublicKeys, policy);

                if (signatureVerification.Status is DocumentSignaturesStatus.NoneValid or DocumentSignaturesStatus.SomeValid)
                {
                    hasError = true;
                    findings.Add(EVFinding.Error("SCHEDULED_READING_SIGNATURE_INVALID",
                                                 $"Scheduled reading request '{id}' signature verification returned '{signatureVerification.Status.AsText()}'."));
                }

                EVSignaturePolicy.RecordEVSignatureFindings(findings, signatureVerification);

                hasError   |= findings.Any(finding => finding.Severity == EVFindingSeverity.Error);
                hasWarning |= findings.Any(finding => finding.Severity == EVFindingSeverity.Warning);

                results.Add(new ScheduledReadingVerificationResult(
                                request["@id"],
                                index,
                                request["reason"],
                                request["targetTimestamp"],
                                hasError
                                    ? EVVerificationStatus.Invalid
                                    : hasWarning
                                          ? EVVerificationStatus.Warning
                                          : signatureVerification.Status == DocumentSignaturesStatus.AllValid
                                                ? EVVerificationStatus.Valid
                                                : EVVerificationStatus.Unsigned,
                                stationFulfilled,
                                evFulfilled,
                                missedLogEventFound,
                                signatureVerification,
                                findings,
                                request["triggerCode"],
                                maxDeviationMs.HasValue                ? FormatMsAsMetrologicalText(maxDeviationMs.Value)                : null,
                                stationMatch.Deviation is ExactDecimal stationDeviation ? FormatMsAsMetrologicalText(stationDeviation) : null,
                                evMatch.     Deviation is ExactDecimal evDeviation      ? FormatMsAsMetrologicalText(evDeviation)      : null
                            ));

            }

            return results;

        }

        #endregion


        #region (private) Timing(Request, Side, Reading, ClockId, Series, StepThreshold, Invalid)

        /// <summary>
        /// How far a reading lies from the target of a request, on the clock
        /// axis the request names, and the bound of that deviation.
        /// </summary>
        private static (ExactDecimal Deviation, ExactDecimal Bound)? Timing(JObject                Request,
                                                                             String                 Side,
                                                                             JObject                Reading,
                                                                             JToken?                ClockId,
                                                                             IReadOnlyList<JObject> Series,
                                                                             ExactDecimal           StepThreshold,
                                                                             HashSet<JObject>       Invalid)
        {

            var targetText      = EVJSON.JSString(Request["targetTimestamp"]);
            var readingText     = EVJSON.JSString(Reading["timestamp"]);
            var target          = EVJSON.ParseTimestampMs(targetText);
            var sample          = EVJSON.ParseTimestampMs(readingText);
            var clockReference  = EVJSON.Str(Request["clockReference"]);

            if (!target.HasValue || !sample.HasValue || clockReference is null || !clockReferences.Contains(clockReference))
                return null;

            static ExactDecimal SubMillisecond(String Time)
            {
                var digits = Fraction().Match(Time) is { Success: true } match ? match.Groups[1].Value : "";
                var below  = digits.Length > 3 ? digits[3..] : "";
                return ExactDecimal.Parse("0." + (below.Length > 0 ? below : "0"));
            }

            var raw             = new ExactDecimal(sample.Value - target.Value).
                                      Plus (SubMillisecond(readingText)).
                                      Minus(SubMillisecond(targetText));

            var peerRole        = clockReference == "evse" ? "stationController" : "energyMeter";
            var hasSeriesId     = EVJSON.Has(Request, "clockComparisonSeriesId");

            var clocks          = Series.Where(series => (!hasSeriesId || EVJSON.StrictEquals(series["@id"], Request["clockComparisonSeriesId"])) &&
                                                         (clockReference is "ev" or "utc" || EVJSON.Str(series["peerRole"]) == peerRole) &&
                                                         (ClockId is null || EVJSON.StrictEquals(Side == "ev"
                                                                                                    ? (series["evClock"] as JObject)?["clockId"]
                                                                                                    : series["peerClockId"],
                                                                                                ClockId))).
                                         ToArray();

            var clock           = clocks.Length == 1 ? clocks[0] : null;

            if (hasSeriesId &&
                (Series.Count(series => EVJSON.StrictEquals(series["@id"], Request["clockComparisonSeriesId"])) != 1 || clock is null))
                return null;

            if (clocks.Length > 1 || (clock is not null && Invalid.Contains(clock)))
                return null;

            var clockIsUTC      = EVJSON.Str(ClockId) == "utc";

            var sameAxis        = (clockReference == "utc"   && clockIsUTC) ||
                                  (clockReference == "ev"    && Side == "ev") ||
                                  (clockReference == "meter" && Side == "station") ||
                                  (clockReference == "evse"  && Side == "station" && clock is not null && EVJSON.StrictEquals(ClockId, clock["peerClockId"]));

            if (sameAxis && (ClockId is null || (clockReference == "utc" && clockIsUTC) || clock is not null))
                return (raw.Abs(), ExactDecimal.Zero);

            if (clock is null || ClockId is null)
                return null;

            var utc             = clockReference == "utc";
            var evClock         = clock["evClock"] as JObject;

            if (utc && !EVJSON.IsTrue(evClock?["synchronized"]))
                return null;

            var utcBound        = utc
                                      ? ParseMetrologicalDurationToMs(EVJSON.IsNullish(evClock?["estimatedUncertainty"]) ? "" : EVJSON.Str(evClock!["estimatedUncertainty"]))
                                      : ExactDecimal.Zero;

            if (!utcBound.HasValue || utcBound.Value.IsNegative)
                return null;

            if (utc && Side == "ev")
            {

                if (EVClockAlignment.InterpolateClockOffset(clock, readingText, StepThreshold) is null ||
                    EVClockAlignment.InterpolateClockOffset(clock, targetText,  StepThreshold) is null)
                    return null;

                return (raw.Abs(), utcBound.Value);

            }

            // The offset is peer minus EV. Evaluate it at the timestamp on the EV axis.
            var evTime          = Side == "ev" ? readingText : targetText;
            var estimate        = EVClockAlignment.InterpolateClockOffset(clock, evTime, StepThreshold, Side == "ev" ? targetText : readingText);

            if (estimate is null)
                return null;

            return ((Side == "ev" ? raw.Plus(estimate.OffsetMs) : raw.Minus(estimate.OffsetMs)).Abs(),
                    estimate.UncertaintyMs.Plus(utcBound.Value));

        }

        #endregion

        #region (private) ResolveSide(Requests, Session, Side, StepThreshold, Invalid)

        /// <summary>
        /// Assign to every request the reading of one side that fulfils it.
        /// </summary>
        private static SideResult[] ResolveSide(JObject[]         Requests,
                                                JObject           Session,
                                                String            Side,
                                                ExactDecimal      StepThreshold,
                                                HashSet<JObject>  Invalid)
        {

            var series         = (Side == "ev" ? Session["evMeasurements"] : Session["measurements"]) as JArray;
            var groups         = series?.OfType<JObject>().ToArray() ?? [];
            var clockSeries    = EVJSON.Objects(Session["clockComparisons"]).ToArray();
            var claims         = new Dictionary<JObject, Int32>(ReferenceEqualityComparer.Instance);
            var reserved       = new Dictionary<String, HashSet<JObject>>(StringComparer.Ordinal);
            var paginationKey  = Side == "ev" ? "evMeasurementPaginationId" : "stationMeasurementPaginationId";

            foreach (var request in Requests)
            {

                var id = (request["fulfillment"] as JObject)?[paginationKey];

                if (id is null)
                    continue;

                var key = EVJSON.JSString(id);

                if (!reserved.TryGetValue(key, out var owners))
                    reserved[key] = owners = new HashSet<JObject>(ReferenceEqualityComparer.Instance);

                owners.Add(request);

            }

            var matches = Requests.Select(request => {

                var tolerance   = ParseMetrologicalDurationToMs(EVJSON.Str(request["maxTimeDeviation"]));
                var pagination  = (request["fulfillment"] as JObject)?[paginationKey];
                var candidates  = new List<Candidate>();
                var linked      = groups.Any(group => EVJSON.Objects(group["values"]).Any(value => EVJSON.StrictEquals(value["scheduledRequestId"], request["@id"])));
                var unresolved  = false;

                foreach (var group in groups)
                {
                    foreach (var reading in EVJSON.Objects(group["values"]))
                    {

                        if ((linked || reading["scheduledRequestId"] is not null) && !EVJSON.StrictEquals(reading["scheduledRequestId"], request["@id"]))
                            continue;

                        if (pagination is not null && (reading["paginationId"] is null || EVJSON.JSString(reading["paginationId"]) != EVJSON.JSString(pagination)))
                            continue;

                        var owners = reading["paginationId"] is null
                                         ? null
                                         : reserved.GetValueOrDefault(EVJSON.JSString(reading["paginationId"]));

                        if (owners is not null && !owners.Contains(request))
                            continue;

                        if (request["triggerCode"] is not null && reading["trigger"] is not null && !EVJSON.StrictEquals(request["triggerCode"], reading["trigger"]))
                            continue;

                        var observation = Timing(request, Side, reading, group["clockId"], clockSeries, StepThreshold, Invalid);

                        if (!observation.HasValue || !tolerance.HasValue)
                        {
                            unresolved = true;
                            continue;
                        }

                        var (deviation, bound) = observation.Value;
                        var within             = deviation.Plus(bound) <= tolerance.Value;

                        if (!within && deviation.Minus(bound) <= tolerance.Value)
                            unresolved = true;

                        if (within || linked || pagination is not null)
                        {
                            candidates.Add(new Candidate(reading, deviation, within));
                            claims[reading] = claims.GetValueOrDefault(reading) + 1;
                        }

                    }
                }

                return (Candidates: candidates, Unresolved: unresolved);

            }).ToArray();

            return [.. matches.Select(match => {

                var candidate = match.Candidates.FirstOrDefault();
                var ambiguous = match.Candidates.Count > 1 || (candidate is not null && claims.GetValueOrDefault(candidate.Reading) != 1);

                return new SideResult(
                           candidate?.Within == true && !ambiguous && !match.Unresolved,
                           ambiguous,
                           match.Unresolved,
                           ambiguous ? null : candidate?.Deviation
                       );

            })];

        }

        #endregion

        #region (private) FindMissedLogEvent(RequestId, Session)

        private static Boolean FindMissedLogEvent(JToken RequestId, JObject Session)

            => EVJSON.Objects(Session["legallyRelevantLogMessages"]).
                      Any(message => EVJSON.Str(message["code"]) == "SCHEDULED_READING_MISSED" &&
                                     EVJSON.StrictEquals((message["data"] as JObject)?["requestId"], RequestId));

        #endregion

    }

}
