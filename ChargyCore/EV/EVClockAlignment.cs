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

using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.Crypto;

using static cloud.charging.open.chargy.EV.EVMetrologicalCBOR;

#endregion

namespace cloud.charging.open.chargy.EV
{

    /// <summary>
    /// CTR-EV clock alignment: verification of clock comparison series
    /// between the EV clock and a peer clock, interpolation of the offset at
    /// any EV timestamp, and the offset between station controller and meter.
    /// </summary>
    public static class EVClockAlignment
    {

        #region VerifyClockComparisonSeries(Series, Document, Session = null, PublicKeys = null, ArithmeticTolerance = null, ClockStepThreshold = null)

        /// <summary>
        /// Verify a clock comparison series: the signatures and station
        /// countersignatures of every sample, the hash chain, the arithmetic
        /// against t1..t4 or the peer timestamp, the tolerance, the drift and
        /// mid-session clock steps detected through the monotonic uptimes.
        /// </summary>
        /// <param name="Series">A clock comparison series.</param>
        /// <param name="Document">The charge transparency record it is part of.</param>
        /// <param name="Session">The charging session, to bind the signatures to; null when unknown.</param>
        /// <param name="PublicKeys">Caller-supplied trusted keys; null to fall back to the keys the document lists.</param>
        /// <param name="ArithmeticTolerance">The allowed arithmetic discrepancy (default "2 ms").</param>
        /// <param name="ClockStepThreshold">The smallest unexplained offset jump that counts as a clock step (default "500 ms").</param>
        public static ClockComparisonSeriesVerificationResult VerifyClockComparisonSeries(JObject                            Series,
                                                                                          JObject                            Document,
                                                                                          JObject?                           Session               = null,
                                                                                          IReadOnlyList<DocumentPublicKey>?  PublicKeys            = null,
                                                                                          String?                            ArithmeticTolerance   = null,
                                                                                          String?                            ClockStepThreshold    = null)
        {

            var arithmeticToleranceMs  = ParseMetrologicalDurationToMs(ArithmeticTolerance ?? "2 ms")   ?? 2;
            var clockStepThresholdMs   = ParseMetrologicalDurationToMs(ClockStepThreshold  ?? "500 ms") ?? 500;
            var seriesFindings         = new List<EVFinding>();
            var valueResults           = new List<ClockComparisonValueVerificationResult>();
            var clockStepsDetected     = new List<ClockStepDetection>();
            var values                 = EVJSON.Arr(Series["values"]) ?? [];

            var hasTolerance           = EVJSON.Has(Series, "tolerance");
            var toleranceMs            = hasTolerance ? ParseMetrologicalDurationToMs(EVJSON.Str(Series["tolerance"])) : null;

            if (hasTolerance && (!toleranceMs.HasValue || toleranceMs.Value.IsNegative))
                seriesFindings.Add(EVFinding.Warning("CLOCK_SERIES_INVALID_TOLERANCE",
                                                     $"Could not parse metrological tolerance '{EVJSON.JSString(Series["tolerance"])}'."));

            var verifyChain                    = EVJSON.IsTrue(Series["verifyChain"]);
            Boolean?       chainValid          = verifyChain ? true : null;
            String?        previousEntryHash   = null;
            Int64?         previousTimestamp   = null;
            ExactDecimal?  previousOffsetMs    = null;
            ExactDecimal?  previousEVUptime    = null;
            ExactDecimal?  previousPeerUptime  = null;

            Int64?         firstTimestamp      = null;
            Int64?         lastTimestamp       = null;
            ExactDecimal?  initialOffsetMs     = null;
            ExactDecimal?  finalOffsetMs       = null;

            var policy                 = new EVReceiptPolicy(
                                             EVReceipt.ClockComparison,
                                             "electricVehicle",
                                             Session is not null
                                                 ? EVSignaturePolicy.CreateEVSignatureContext(EVReceipt.ClockComparison, Session, Series)
                                                 : null
                                         );

            for (var index = 0; index < values.Count; index++)
            {

                var sample       = values[index] as JObject ?? [];
                var findings     = new List<EVFinding>();
                var hasError     = false;
                var hasWarning   = false;
                var timestampMs  = ParseTimestamp(sample["timestamp"]);

                if (!timestampMs.HasValue)
                {
                    hasError = true;
                    findings.Add(EVFinding.Error("CLOCK_SAMPLE_INVALID_TIMESTAMP",
                                                 $"Sample {index} has invalid RFC 3339 timestamp '{EVJSON.JSString(sample["timestamp"])}'."));
                }
                else
                {

                    if (previousTimestamp.HasValue && timestampMs < previousTimestamp)
                    {
                        hasWarning = true;
                        findings.Add(EVFinding.Warning("CLOCK_SAMPLE_NON_MONOTONIC_TIMESTAMP",
                                                       $"Sample {index} timestamp '{EVJSON.JSString(sample["timestamp"])}' precedes the previous sample."));
                    }

                    firstTimestamp ??= timestampMs;
                    lastTimestamp    = timestampMs;

                }

                var offsetMs = ParseMetrologicalDurationToMs(EVJSON.Str(sample["offset"]));

                if (!offsetMs.HasValue)
                {
                    hasError = true;
                    findings.Add(EVFinding.Error("CLOCK_SAMPLE_INVALID_OFFSET",
                                                 $"Sample {index} has invalid Metrological Text offset '{EVJSON.JSString(sample["offset"])}'."));
                }
                else
                {
                    initialOffsetMs ??= offsetMs;
                    finalOffsetMs     = offsetMs;
                }

                #region Arithmetic consistency

                ExactDecimal? computedOffsetMs         = null;
                ExactDecimal? computedRoundTripDelayMs = null;

                if (EVJSON.Has(sample, "timestamps"))
                {

                    var timestamps = sample["timestamps"] as JObject ?? [];
                    var t1         = ParseTimestamp(timestamps["t1_evRequestSentAt"]);
                    var t2         = ParseTimestamp(timestamps["t2_stationRequestReceivedAt"]);
                    var t3         = ParseTimestamp(timestamps["t3_stationResponseSentAt"]);
                    var t4         = ParseTimestamp(timestamps["t4_evResponseReceivedAt"]);

                    if (t1.HasValue && t2.HasValue && t3.HasValue && t4.HasValue)
                    {

                        computedOffsetMs         = ExactDecimal.From(t2.Value - t1.Value).Plus(t3.Value - t4.Value).DividedBy(2);
                        computedRoundTripDelayMs = ExactDecimal.From(t4.Value - t1.Value).Minus(t3.Value - t2.Value);

                        if (offsetMs.HasValue && offsetMs.Value.Minus(computedOffsetMs.Value).Abs() > arithmeticToleranceMs)
                        {
                            hasError = true;
                            findings.Add(EVFinding.Error("CLOCK_OFFSET_ARITHMETIC_MISMATCH",
                                                         $"Declared offset ({FormatMsAsMetrologicalText(offsetMs.Value)}) disagrees with t1..t4 computed offset ({FormatMsAsMetrologicalText(computedOffsetMs.Value)})."));
                        }

                        if (EVJSON.Has(sample, "roundTripDelay"))
                        {

                            var declaredRoundTripDelayMs = ParseMetrologicalDurationToMs(EVJSON.Str(sample["roundTripDelay"]));

                            if (declaredRoundTripDelayMs.HasValue && declaredRoundTripDelayMs.Value.Minus(computedRoundTripDelayMs.Value).Abs() > arithmeticToleranceMs)
                            {
                                hasError = true;
                                findings.Add(EVFinding.Error("CLOCK_RTT_ARITHMETIC_MISMATCH",
                                                             $"Declared RTT ({EVJSON.JSString(sample["roundTripDelay"])}) disagrees with t1..t4 computed RTT ({FormatMsAsMetrologicalText(computedRoundTripDelayMs.Value)})."));
                            }

                        }

                    }

                }
                else if (EVJSON.Has(sample, "peerTimestamp") && timestampMs.HasValue)
                {

                    var peerMs = ParseTimestamp(sample["peerTimestamp"]);

                    if (peerMs.HasValue)
                    {

                        computedOffsetMs = ExactDecimal.From(peerMs.Value - timestampMs.Value);

                        if (offsetMs.HasValue && offsetMs.Value.Minus(computedOffsetMs.Value).Abs() > arithmeticToleranceMs)
                        {
                            hasError = true;
                            findings.Add(EVFinding.Error("CLOCK_OFFSET_ARITHMETIC_MISMATCH",
                                                         $"Declared offset ({FormatMsAsMetrologicalText(offsetMs.Value)}) disagrees with peerTimestamp - timestamp ({FormatMsAsMetrologicalText(computedOffsetMs.Value)})."));
                        }

                    }

                }

                #endregion

                #region Tolerance

                Boolean? withinTolerance = null;

                if (offsetMs.HasValue && toleranceMs.HasValue && !toleranceMs.Value.IsNegative)
                {

                    var explicitMs       = ExplicitUncertaintyMs(sample);
                    var inlineMs         = OffsetUncertaintyMs(EVJSON.Str(sample["offset"]));
                    ExactDecimal? bound  = inlineMs.HasValue && explicitMs.HasValue && !explicitMs.Value.IsNegative
                                               ? ExactDecimal.Max(inlineMs.Value, explicitMs.Value)
                                               : null;

                    Boolean? computedWithin = !bound.HasValue
                                                  ? null
                                                  : offsetMs.Value.Abs().Plus(bound.Value) <= toleranceMs.Value
                                                        ? true
                                                        : offsetMs.Value.Abs().Minus(bound.Value) > toleranceMs.Value
                                                              ? false
                                                              : null;

                    if (!computedWithin.HasValue)
                    {
                        hasWarning = true;
                        findings.Add(EVFinding.Warning("CLOCK_TOLERANCE_UNRESOLVED", "Clock uncertainty prevents a tolerance verdict."));
                    }

                    withinTolerance = computedWithin;

                    if (computedWithin == false)
                    {
                        hasWarning = true;
                        findings.Add(EVFinding.Warning("CLOCK_OFFSET_EXCEEDED",
                                                       $"Clock offset ({FormatMsAsMetrologicalText(offsetMs.Value)}) exceeds tolerance (±{FormatMsAsMetrologicalText(toleranceMs.Value)})."));
                    }

                    if (computedWithin.HasValue && EVJSON.Has(sample, "withinTolerance") && EVJSON.Bool(sample["withinTolerance"]) != computedWithin)
                    {
                        hasError = true;
                        findings.Add(EVFinding.Error("CLOCK_TOLERANCE_CLAIM_MISMATCH",
                                                     $"Sample claims withinTolerance={EVJSON.JSString(sample["withinTolerance"])}, but offset {FormatMsAsMetrologicalText(offsetMs.Value)} vs tolerance {FormatMsAsMetrologicalText(toleranceMs.Value)} yields {(computedWithin.Value ? "true" : "false")}."));
                    }

                }

                #endregion

                #region Hash chain

                Boolean? sampleChainValid = null;

                if (verifyChain)
                {

                    if (index == 0)
                    {

                        sampleChainValid = EVJSON.IsNullish(sample["previousValueHash"]);

                        if (sampleChainValid == false)
                        {
                            hasError   = true;
                            chainValid = false;
                            findings.Add(EVFinding.Error("CLOCK_CHAIN_INVALID_GENESIS",
                                                         "First clock comparison sample must have previousValueHash = null or omitted."));
                        }

                    }
                    else
                    {

                        var expectedHash = previousEntryHash;
                        var actualHash   = EVJSON.Str(sample["previousValueHash"])?.ToLowerInvariant();
                        sampleChainValid = expectedHash is not null && actualHash == expectedHash;

                        if (sampleChainValid == false)
                        {
                            hasError   = true;
                            chainValid = false;
                            findings.Add(EVFinding.Error("CLOCK_CHAIN_BROKEN",
                                                         $"Sample {index} previousValueHash '{EVJSON.JSString(sample["previousValueHash"])}' does not match previous sample hash '{expectedHash ?? "null"}'."));
                        }

                    }

                    previousEntryHash = DocumentSignatures.ComputeCanonicalObjectHash(sample);

                }

                #endregion

                #region Clock steps

                var evUptime   = EVJSON.Has(sample, "evSystemUptime")   ? ParseMetrologicalDurationToMs(EVJSON.Str(sample["evSystemUptime"]))   : null;
                var peerUptime = EVJSON.Has(sample, "peerSystemUptime") ? ParseMetrologicalDurationToMs(EVJSON.Str(sample["peerSystemUptime"])) : null;

                if (index > 0 &&
                    offsetMs.HasValue && previousOffsetMs.HasValue &&
                    timestampMs.HasValue && previousTimestamp.HasValue &&
                    evUptime.HasValue && previousEVUptime.HasValue &&
                    peerUptime.HasValue && previousPeerUptime.HasValue)
                {

                    var offsetDeltaMs        = offsetMs.Value.Minus(previousOffsetMs.Value);
                    var evUptimeDelta        = evUptime.Value.Minus(previousEVUptime.Value);
                    var peerUptimeDelta      = peerUptime.Value.Minus(previousPeerUptime.Value);
                    var expectedOffsetDelta  = peerUptimeDelta.Minus(evUptimeDelta);
                    var discrepancyMs        = offsetDeltaMs.Minus(expectedOffsetDelta);

                    if (discrepancyMs.Abs() >= clockStepThresholdMs)
                    {

                        hasWarning = true;

                        clockStepsDetected.Add(new ClockStepDetection(
                                                   index - 1,
                                                   index,
                                                   EVJSON.Str((values[index - 1] as JObject)?["timestamp"]) ?? "",
                                                   EVJSON.Str(sample["timestamp"]) ?? "",
                                                   FormatMsAsMetrologicalText(offsetDeltaMs),
                                                   FormatMsAsMetrologicalText(discrepancyMs)
                                               ));

                        findings.Add(EVFinding.Warning("CLOCK_STEP_DETECTED",
                                                       $"Discontinuous clock step of {FormatMsAsMetrologicalText(discrepancyMs)} detected between samples {index - 1} and {index}."));

                    }

                }

                previousTimestamp   = timestampMs;
                previousOffsetMs    = offsetMs;
                previousEVUptime    = evUptime;
                previousPeerUptime  = peerUptime;

                #endregion

                #region Signatures and station countersignatures

                var signatureVerification = EVSignaturePolicy.VerifyEVSignatures(sample, Document, "signatures", PublicKeys, policy);

                if (signatureVerification.Status is DocumentSignaturesStatus.NoneValid or DocumentSignaturesStatus.SomeValid)
                {
                    hasError = true;
                    findings.Add(EVFinding.Error("CLOCK_SIGNATURE_INVALID",
                                                 $"Clock comparison sample {index} signature verification returned '{signatureVerification.Status.AsText()}'."));
                }

                var countersignatureVerification = sample["stationCountersignatures"] is JArray { Count: > 0 }
                                                       ? EVSignaturePolicy.VerifyEVSignatures(sample, Document, "stationCountersignatures", PublicKeys, policy, signatureVerification)
                                                       : null;

                if (countersignatureVerification?.Status is DocumentSignaturesStatus.NoneValid or DocumentSignaturesStatus.SomeValid)
                {
                    hasWarning = true;
                    findings.Add(EVFinding.Warning("CLOCK_COUNTERSIGNATURE_INVALID",
                                                   $"Clock comparison sample {index} station countersignature returned '{countersignatureVerification.Status.AsText()}'."));
                }

                EVSignaturePolicy.RecordEVSignatureFindings(findings, signatureVerification, countersignatureVerification);

                hasError   |= findings.Any(finding => finding.Severity == EVFindingSeverity.Error);
                hasWarning |= findings.Any(finding => finding.Severity == EVFindingSeverity.Warning);

                #endregion

                valueResults.Add(new ClockComparisonValueVerificationResult(
                                     index,
                                     SampleStatus(hasError, hasWarning, signatureVerification.Status),
                                     signatureVerification,
                                     findings,
                                     offsetMs.HasValue                 ? FormatMsAsMetrologicalText(offsetMs.Value)                 : null,
                                     computedOffsetMs.HasValue         ? FormatMsAsMetrologicalText(computedOffsetMs.Value)         : null,
                                     computedRoundTripDelayMs.HasValue ? FormatMsAsMetrologicalText(computedRoundTripDelayMs.Value) : null,
                                     withinTolerance,
                                     sampleChainValid,
                                     countersignatureVerification
                                 ));

            }

            #region Drift

            String? observedDrift = null;
            String? driftRate     = null;

            if (initialOffsetMs.HasValue && finalOffsetMs.HasValue && values.Count >= 2)
            {

                var driftMs   = finalOffsetMs.Value.Minus(initialOffsetMs.Value);
                observedDrift = FormatMsAsMetrologicalText(driftMs);

                if (firstTimestamp.HasValue && lastTimestamp.HasValue && lastTimestamp > firstTimestamp)
                {
                    var ppm   = driftMs.DividedBy(lastTimestamp.Value - firstTimestamp.Value).Times(1000000).ToDecimalPlaces(3);
                    driftRate = $"{ppm} ppm";
                }

            }

            #endregion

            var overallStatus = valueResults.Count == 0 ? EVVerificationStatus.Unsigned : EVVerificationStatus.Valid;

            foreach (var valueResult in valueResults)
                overallStatus = overallStatus.Worst(valueResult.Status);

            if (seriesFindings.Any(finding => finding.Severity == EVFindingSeverity.Error))
                overallStatus = EVVerificationStatus.Invalid;

            else if (seriesFindings.Any(finding => finding.Severity == EVFindingSeverity.Warning))
                overallStatus = overallStatus.Worst(EVVerificationStatus.Warning);

            return new ClockComparisonSeriesVerificationResult(
                       Series["@id"],
                       Series["peerRole"],
                       Series["peerClockId"],
                       (Series["evClock"] as JObject)?["clockId"],
                       overallStatus,
                       values.Count,
                       clockStepsDetected,
                       valueResults,
                       seriesFindings,
                       initialOffsetMs.HasValue ? FormatMsAsMetrologicalText(initialOffsetMs.Value) : null,
                       finalOffsetMs.  HasValue ? FormatMsAsMetrologicalText(finalOffsetMs.  Value) : null,
                       observedDrift,
                       driftRate,
                       chainValid
                   );

        }

        #endregion

        #region InterpolateClockOffset(Series, TargetTimestamp, ClockStepThresholdMs = null, PeerTimestamp = null)

        /// <summary>
        /// The clock offset (peer minus EV) at an EV timestamp, interpolated
        /// piecewise linearly between the samples of a clock comparison series;
        /// null when the series cannot say it. A segment ends at every clock
        /// step. With a peer timestamp, the peer time has to fall into the very
        /// same segment.
        /// </summary>
        /// <param name="Series">A clock comparison series.</param>
        /// <param name="TargetTimestamp">An EV timestamp.</param>
        /// <param name="ClockStepThresholdMs">The smallest unexplained offset jump that counts as a clock step (default 500 ms).</param>
        /// <param name="PeerTimestamp">The peer timestamp that has to lie in the same segment.</param>
        public static ClockOffsetEstimate? InterpolateClockOffset(JObject        Series,
                                                                  String?        TargetTimestamp,
                                                                  ExactDecimal?  ClockStepThresholdMs   = null,
                                                                  String?        PeerTimestamp          = null)
        {

            var threshold                      = ClockStepThresholdMs ?? 500;
            var target                         = EVJSON.ParseTimestampMs(TargetTimestamp);
            var hasPeerTarget                  = PeerTimestamp is not null;
            var peerTarget                     = hasPeerTarget ? EVJSON.ParseTimestampMs(PeerTimestamp) : null;

            Int64                 previousTime         = 0;
            ExactDecimal          previousOffset       = ExactDecimal.Zero;
            ExactDecimal          previousUncertainty  = ExactDecimal.Zero;
            JObject?              previousSample       = null;
            var                   segment              = 0;
            Int32?                evSegment            = null;
            var                   peerSegments         = new HashSet<Int32>();
            ClockOffsetEstimate?  result               = null;

            foreach (var item in EVJSON.Arr(Series["values"]) ?? [])
            {

                var sample      = item as JObject ?? [];
                var time        = EVJSON.ParseTimestampMs(EVJSON.Str(sample["timestamp"]));
                var offset      = ParseMetrologicalDurationToMs(EVJSON.Str(sample["offset"]));
                var inline      = OffsetUncertaintyMs(EVJSON.Str(sample["offset"]));
                var explicitMs  = ExplicitUncertaintyMs(sample);

                if (!time.HasValue ||
                    (previousSample is not null && time.Value <= previousTime) ||
                    !offset.HasValue || !inline.HasValue || !explicitMs.HasValue || explicitMs.Value.IsNegative)
                {
                    return null;
                }

                var uncertainty = ExactDecimal.Max(inline.Value, explicitMs.Value);
                var peerTime    = offset.Value.Plus(time.Value);

                if (previousSample is not null)
                {

                    var ev0           = ParseMetrologicalDurationToMs(EVJSON.Str(previousSample["evSystemUptime"]));
                    var ev1           = ParseMetrologicalDurationToMs(EVJSON.Str(sample        ["evSystemUptime"]));
                    var peer0         = ParseMetrologicalDurationToMs(EVJSON.Str(previousSample["peerSystemUptime"]));
                    var peer1         = ParseMetrologicalDurationToMs(EVJSON.Str(sample        ["peerSystemUptime"]));
                    var change        = offset.Value.Minus(previousOffset);
                    var previousPeer  = previousOffset.Plus(previousTime);

                    if (peerTime <= previousPeer ||
                        (ev0.HasValue && ev1.HasValue && peer0.HasValue && peer1.HasValue &&
                         (ev1.Value < ev0.Value ||
                          peer1.Value < peer0.Value ||
                          change.Minus(peer1.Value.Minus(peer0.Value)).Plus(ev1.Value.Minus(ev0.Value)).Abs() >= threshold)))
                    {
                        segment++;
                    }
                    else
                    {

                        if (peerTarget.HasValue && previousPeer < peerTarget.Value && peerTime > peerTarget.Value)
                            peerSegments.Add(segment);

                        if (target.HasValue && previousTime < target.Value && target.Value < time.Value)
                        {
                            var aligned = previousOffset.Plus(change.Times(target.Value - previousTime).DividedBy(time.Value - previousTime));
                            evSegment   = segment;
                            result      = new ClockOffsetEstimate(FormatMsAsMetrologicalText(aligned),
                                                                  aligned,
                                                                  ExactDecimal.Max(previousUncertainty, uncertainty),
                                                                  true);
                        }

                    }

                }

                if (target.HasValue && time.Value == target.Value)
                {
                    evSegment = segment;
                    result    = new ClockOffsetEstimate(FormatMsAsMetrologicalText(offset.Value), offset.Value, uncertainty, false);
                }

                if (peerTarget.HasValue && peerTime == peerTarget.Value)
                    peerSegments.Add(segment);

                previousTime         = time.Value;
                previousOffset       = offset.Value;
                previousUncertainty  = uncertainty;
                previousSample       = sample;

            }

            if (hasPeerTarget && (!evSegment.HasValue || peerSegments.Count != 1 || !peerSegments.Contains(evSegment.Value)))
                return null;

            return result;

        }

        #endregion

        #region AlignEVTimestampToPeer(EVTimestamp, Series)

        /// <summary>
        /// An EV timestamp on the peer clock's time axis, t_ev + offset(t_ev),
        /// as an RFC 3339 UTC timestamp; null when the series cannot align it.
        /// </summary>
        /// <param name="EVTimestamp">An EV timestamp.</param>
        /// <param name="Series">A clock comparison series.</param>
        public static String? AlignEVTimestampToPeer(String?  EVTimestamp,
                                                     JObject  Series)
        {

            var evMs = EVJSON.ParseTimestampMs(EVTimestamp);

            if (!evMs.HasValue)
                return null;

            var estimate = InterpolateClockOffset(Series, EVTimestamp);

            if (estimate is null)
                return null;

            // JavaScript's Math.round() rounds halves towards +infinity.
            var aligned = Math.Floor(evMs.Value + estimate.OffsetMs.ToDouble() + 0.5);

            return Math.Abs(aligned) <= 8.64e15
                       ? EVJSON.ToISOString((Int64) aligned)
                       : null;

        }

        #endregion

        #region ComputeStationToMeterOffset(ControllerSeries, MeterSeries, AtTimestamp = null)

        /// <summary>
        /// The offset between the station controller clock and its energy meter
        /// clock (offset_controller - offset_meter), e.g. "430 ms"; null when
        /// the two series do not share the EV clock or cannot say it.
        /// </summary>
        /// <param name="ControllerSeries">The clock comparison with the station controller.</param>
        /// <param name="MeterSeries">The clock comparison with the energy meter.</param>
        /// <param name="AtTimestamp">The EV timestamp to compare at (default: the first sample).</param>
        public static String? ComputeStationToMeterOffset(JObject  ControllerSeries,
                                                          JObject  MeterSeries,
                                                          String?  AtTimestamp   = null)
        {

            if (!EVJSON.StrictEquals((ControllerSeries["evClock"] as JObject)?["clockId"], (MeterSeries["evClock"] as JObject)?["clockId"]) ||
                EVJSON.Str(ControllerSeries["peerRole"]) != "stationController" ||
                EVJSON.Str(MeterSeries     ["peerRole"]) != "energyMeter")
            {
                return null;
            }

            var reference = AtTimestamp
                                ?? EVJSON.Str((EVJSON.Arr(ControllerSeries["values"])?.FirstOrDefault() as JObject)?["timestamp"])
                                ?? EVJSON.Str((EVJSON.Arr(MeterSeries     ["values"])?.FirstOrDefault() as JObject)?["timestamp"]);

            if (reference is null)
                return null;

            var controller = InterpolateClockOffset(ControllerSeries, reference);
            var meter      = InterpolateClockOffset(MeterSeries,      reference);

            return controller is not null && meter is not null
                       ? FormatMsAsMetrologicalText(controller.OffsetMs.Minus(meter.OffsetMs))
                       : null;

        }

        #endregion


        #region (internal) ParseTimestamp       (Timestamp)

        /// <summary>
        /// A timestamp the way upstream's clock verification reads it: a
        /// non-empty string that Date.parse() understands.
        /// </summary>
        /// <param name="Timestamp">A JSON value.</param>
        internal static Int64? ParseTimestamp(JToken? Timestamp)

            => EVJSON.ParseTimestampMs(EVJSON.Str(Timestamp));

        #endregion

        #region (internal) ExplicitUncertaintyMs(Sample)

        /// <summary>
        /// The explicit "measurementUncertainty" of a clock sample in
        /// milliseconds, "0 ms" when it is missing.
        /// </summary>
        /// <param name="Sample">A clock comparison sample.</param>
        internal static ExactDecimal? ExplicitUncertaintyMs(JObject Sample)

            => EVJSON.IsNullish(Sample["measurementUncertainty"])
                   ? ExactDecimal.Zero
                   : ParseMetrologicalDurationToMs(EVJSON.Str(Sample["measurementUncertainty"]));

        #endregion

        #region (private)  SampleStatus         (HasError, HasWarning, SignatureStatus)

        private static EVVerificationStatus SampleStatus(Boolean                   HasError,
                                                         Boolean                   HasWarning,
                                                         DocumentSignaturesStatus  SignatureStatus)
        {

            if (HasError || SignatureStatus is DocumentSignaturesStatus.NoneValid or DocumentSignaturesStatus.SomeValid)
                return EVVerificationStatus.Invalid;

            if (HasWarning)
                return EVVerificationStatus.Warning;

            return SignatureStatus == DocumentSignaturesStatus.AllValid
                       ? EVVerificationStatus.Valid
                       : EVVerificationStatus.Unsigned;

        }

        #endregion

    }

}
