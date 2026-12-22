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
    /// The energy balance between station and EV registers, and the
    /// verification of the Control Pilot lifecycle events of a session.
    /// </summary>
    public static partial class EVReconciliation
    {

        #region Data

        private static readonly String[] milestones = [
            "plugIn",
            "chargingStart",
            "chargingPaused",
            "chargingEnd",
            "unplug",
            "fault"
        ];

        private static readonly ExactDecimal maxDateMs = new (864, 13);

        [GeneratedRegex(@"(Z|[+-]\d{2}:?\d{2})$", RegexOptions.IgnoreCase)]
        private static partial Regex TimeZoneSuffix();

        [GeneratedRegex(@"\.\d{3}\d*[1-9]\d*")]
        private static partial Regex SubMillisecondDigits();

        private sealed record EnergyPoint(String Time, ExactDecimal? Energy, ExactDecimal? Uncertainty, String? Source, Boolean Snapped = false);

        private sealed record EnergyDifference(ExactDecimal Energy, ExactDecimal? Uncertainty);

        #endregion


        #region VerifyEVReconciliation(Session, EVResults)

        /// <summary>
        /// Reconcile the cumulative station, EV primary and optional EV
        /// auxiliary energy registers over their common observed interval.
        /// The physical balance is (E_station - E_ev) - E_aux (BMS only) - E_cableLoss
        /// (unless referenceMeter) - E_obcLoss (BMS only) for charging, with the first
        /// two terms swapped for discharge. The loss estimates exist only in the unsigned
        /// evReconciliation summary and never enter it, so a residual is computed only for
        /// a reference meter: residual = E_station - E_ev (charge) or E_ev - E_station
        /// (discharge), in exact joules before display rounding. Every other measuring
        /// point reports the signed difference and the open loss terms.
        /// "withinTolerance" requires |residual| &lt;= the sum of the stated endpoint
        /// uncertainties, "deviation" is reported beyond, and "unknown" whenever a
        /// register, the common interval, a loss term or an uncertainty is missing.
        /// No station meter signature covers a reading's measurementUncertainty, so the
        /// station endpoints never contribute an uncertainty and the verdict stays
        /// "unknown" until a signed source exists (ChargyCore.TS 0.23.0).
        /// Null when there is nothing to reconcile.
        /// </summary>
        /// <param name="Session">The charging session, as JSON.</param>
        /// <param name="EVResults">The verification of its EV measurement series.</param>
        public static EVReconciliationVerificationResult? VerifyEVReconciliation(JObject                                             Session,
                                                                                 IReadOnlyList<EVMeasurementSeriesVerificationResult>  EVResults)
            => VerifyEVReconciliation(Session, EVResults, EVJSON.Objects(Session["clockComparisons"])
                .Where(clock => EVClockAlignment.VerifyClockComparisonSeries(clock, new JObject(), Session, null).Status == EVVerificationStatus.Invalid).ToArray());

        internal static EVReconciliationVerificationResult? VerifyEVReconciliation(
            JObject Session, IReadOnlyList<EVMeasurementSeriesVerificationResult> EVResults, JObject[] InvalidClocks,
            SessionDCCVerification? DCC = null)
        {

            var model         = EVJSON.IsTruthy(Session["evReconciliation"]) ? Session["evReconciliation"] as JObject ?? [] : null;
            var measurements  = EVJSON.Objects(Session["measurements"]).ToArray();

            if (model is null && (EVResults.Count == 0 || (Session["measurements"] as JArray)?.Count is null or 0))
                return null;

            var series        = EVJSON.Objects(Session["evMeasurements"]).ToArray();

            EVMeasurementSeriesVerificationResult? Select(String Direction, JToken? Id)

                => Unique(EVResults.Where(result => EVJSON.Str(result.Direction) == Direction &&
                                                    (Id is null || EVJSON.StrictEquals(result.EnergyMeterId, Id))).ToArray());

            var aux           = Select("auxiliary", model?["evAuxiliaryEnergyMeterId"]);
            var auxTotal      = aux?.Delta is not null ? ParseMetrologicalEnergyToKWh(aux.Delta) : null;

            EVDirectionReconciliationVerification? Build(String Direction)
            {

                var declared  = (model?["directions"] as JObject)?[Direction] as JObject;

                if (!EVJSON.IsTruthy(declared) && !EVResults.Any(result => EVJSON.Str(result.Direction) == Direction))
                    return null;

                var ev        = Select(Direction, model?["evPrimaryEnergyMeterId"]);

                var station   = Unique(measurements.Where(measurement => {

                                    if (model is not null && !EVJSON.StrictEquals(measurement["energyMeterId"], model["stationEnergyMeterId"]))
                                        return false;

                                    return EnergyQuantities.StationEnergyDirection(measurement) == Direction;
                                }).ToArray());

                var result    = new EVDirectionReconciliationVerification(Direction);
                var findings  = result.Findings;

                void Unresolved(String Details)
                    => findings.Add(EVFinding.Warning("RECONCILIATION_UNRESOLVED", Details));

                var independent           = EVJSON.IsTrue(ev?.IndependentOfEVSE);

                result.Status             = EVVerificationStatus.Unsigned.Worst(ev?.Status ?? EVVerificationStatus.Warning);
                result.IndependentOfEVSE  = independent;

                // A certificate that was checked decides; the declared flag only counts without one.
                result.Calibrated         = EVJSON.Str(ev?.EnergyMeterId) is { } evMeterId && DCC?.EVMeters.GetValueOrDefault(evMeterId) is { } evDCC
                                                ? evDCC.Trusted
                                                : EVJSON.IsTrue(ev?.Calibrated);

                if (EVJSON.IsTruthy(declared?["verdict"]))
                    result.DeclaredVerdict = declared!["verdict"];

                if (declared?.Property("residual") is JProperty declaredResidual)
                    result.DeclaredResidual = declaredResidual.Value;

                if (!independent)
                    Unresolved("EV measurement independence is unproven.");

                if (!result.Calibrated)
                    findings.Add(EVFinding.Info("RECONCILIATION_EV_UNCALIBRATED", "EV calibration is unproven."));

                if (station is null)
                    Unresolved("Station register missing or ambiguous: " + (EVJSON.IsNullish(model?["stationEnergyMeterId"])   ? Direction : EVJSON.JSString(model!["stationEnergyMeterId"])));

                if (ev is null)
                    Unresolved("EV primary register missing or ambiguous: " + (EVJSON.IsNullish(model?["evPrimaryEnergyMeterId"]) ? Direction : EVJSON.JSString(model!["evPrimaryEnergyMeterId"])));

                var fullStation = station is not null ? EnergyQuantities.StationDeltaJoules(Session, station) : null;

                if (fullStation.HasValue)
                    result.StationEnergy = EnergyText(fullStation.Value);

                if (ev?.Delta is not null)
                    result.EVEnergy = ev.Delta;

                // Station meter signatures cover the register value, never measurementUncertainty.
                // An unsigned uncertainty could widen or narrow the tolerance at will, so it
                // never enters a verdict or an energy budget.
                if (EVJSON.Objects(station?["values"]).Any(value => value.Property("measurementUncertainty") is not null))
                    findings.Add(EVFinding.Info("RECONCILIATION_STATION_UNCERTAINTY_UNSIGNED",
                                                "The station reading uncertainty is not covered by the meter signature and is ignored."));

                var stationPoints = OrderedPoints(EVJSON.Objects(station?["values"]).Select(value => new EnergyPoint(
                                                      EVJSON.JSString(value["timestamp"]),
                                                      station is not null ? EnergyQuantities.StationReadingJoules(Session, station, value) : null,
                                                      null,
                                                      null
                                                  )));

                Dictionary<Int64, EnergyPoint> VehiclePoints(EVMeasurementSeriesVerificationResult? Result)
                {

                    if (Result is null)
                        return [];

                    var measurement = Unique(series.Where(candidate => EVJSON.StrictEquals(candidate["direction"],     Result.Direction) &&
                                                                       EVJSON.StrictEquals(candidate["energyMeterId"], Result.EnergyMeterId) &&
                                                                       EVJSON.StrictEquals(candidate["name"],          Result.Name)).ToArray());

                    if (measurement is null || Result.Status == EVVerificationStatus.Invalid || Result.MonotonicValid != true)
                        return [];

                    var clockIds = model?["clockComparisonSeriesIds"];
                    var clock    = Unique(EVJSON.Objects(Session["clockComparisons"]).
                                              Where(candidate => EVJSON.Str(candidate["peerRole"]) == "energyMeter" &&
                                                                 EVJSON.StrictEquals((candidate["evClock"] as JObject)?["clockId"], measurement["clockId"]) &&
                                                                 EVJSON.StrictEquals(candidate["peerClockId"], station?["clockId"]) &&
                                                                 (clockIds is null || (clockIds is JArray ids && ids.Any(id => EVJSON.StrictEquals(id, candidate["@id"]))))).
                                              ToArray());

                    var realign  = !EVJSON.StrictEquals(measurement["clockId"], station?["clockId"]) || (clockIds as JArray)?.Count > 0;

                    if (realign && clock is not null && InvalidClocks.Any(item => ReferenceEquals(item, clock)))
                    {
                        findings.Add(EVFinding.Error("RECONCILIATION_CLOCK_INVALID", "Invalid clock comparison."));
                        result.Status = EVVerificationStatus.Invalid;
                        return [];
                    }

                    return OrderedPoints(EVJSON.Objects(measurement["values"]).Select(value => {

                        var time = EVJSON.JSString(value["timestamp"]);

                        var snapped = false;
                        if (realign)
                        {

                            var offset   = clock is not null ? EVClockAlignment.InterpolateClockOffset(clock, time) : null;
                            var parsed   = EVJSON.ParseTimestampMs(time);
                            var aligned  = offset is not null && parsed.HasValue ? offset.OffsetMs.Plus(new ExactDecimal(parsed.Value)) : (ExactDecimal?) null;

                            if (offset is not null && aligned.HasValue && aligned.Value.Abs() <= maxDateMs)
                            {

                                if (offset.UncertaintyMs.IsZero && aligned.Value.IsInteger)
                                    time = EVJSON.ToISOString((Int64) aligned.Value.ToDouble()) ?? "";

                                else
                                {
                                    // With a non-zero clock uncertainty, snap to a unique station endpoint inside ±uncertaintyMs.
                                    snapped = !offset.UncertaintyMs.IsZero;
                                    var matchingStationTimes = stationPoints.Keys.Where(stationMs => aligned.Value.Minus(new ExactDecimal(stationMs)).Abs() <= offset.UncertaintyMs).ToArray();
                                    time = matchingStationTimes.Length == 1
                                               ? EVJSON.ToISOString(matchingStationTimes[0]) ?? ""
                                               : "";
                                }

                            }
                            else
                                time = "";

                        }

                        return new EnergyPoint(time,
                                               ParseMetrologicalEnergyToJoules(EVJSON.Str(value["value"])),
                                               EnergyUncertaintyJoules(EVJSON.Str(value["value"])),
                                               EVJSON.Str(value["value"]), snapped);

                    }));

                }

                var primary    = VehiclePoints(ev);
                var needsAux   = EVJSON.Str(ev?.MeasuringPoint) == "bms";
                var auxiliary  = needsAux ? VehiclePoints(aux) : null;
                var common     = stationPoints.Keys.Order().Where(time => primary.ContainsKey(time) && (auxiliary is null || auxiliary.ContainsKey(time))).ToArray();

                if (common.Length == 0 || common[^1] <= common[0])
                    Unresolved(needsAux && aux is null
                                   ? "BMS balance requires a unique auxiliary register."
                                   : "No common pair of observed, clock-aligned register endpoints.");

                else
                {

                    var begin  = common[0];
                    var end    = common[^1];
                    var st     = Difference(stationPoints, begin, end);
                    var car    = Difference(primary,       begin, end);
                    var load   = auxiliary is not null ? Difference(auxiliary, begin, end) : null;

                    if (st is not null && car is not null)
                    {

                        result.IntervalBegin  = EVJSON.ToISOString(begin);
                        result.IntervalEnd    = EVJSON.ToISOString(end);
                        result.StationEnergy  = EnergyText(st.Energy);
                        result.EVEnergy       = EnergyText(car.Energy);

                        var diff              = EnergyQuantities.SubtractQuantities(st.Energy, car.Energy);
                        result.Difference     = EnergyText(diff);

                        var residual          = Direction == "charge" ? diff : -diff;
                        var bound             = st.Uncertainty.HasValue && car.Uncertainty.HasValue
                                                    ? EnergyQuantities.SubtractQuantities(st.Uncertainty.Value, -car.Uncertainty.Value)
                                                    : (ExactDecimal?) null;

                        if (load is not null)
                        {
                            result.EVAuxiliaryEnergy  = EnergyText(load.Energy);
                            result.Status             = result.Status.Worst(aux?.Status ?? EVVerificationStatus.Warning);
                        }

                        // Loss estimates exist only in the unsigned evReconciliation summary. A declared
                        // loss could absorb any overbilling, so a balance that needs one stays open.
                        var losses = new List<String>();

                        if (EVJSON.Str(ev?.MeasuringPoint) != "referenceMeter")
                            losses.Add("estimatedCableLoss");

                        if (needsAux)
                            losses.Add("estimatedObcLoss");

                        foreach (var term in losses)
                            Unresolved((declared?.Property(term) is null ? "Missing" : "Unsigned") + " interval estimate: " + term);

                        if (losses.Count == 0)
                        {

                            result.Residual = EnergyText(residual);

                            var snapped = false;
                            void Endpoints(String id, Dictionary<Int64, EnergyPoint> points, Boolean positive)
                            {
                                foreach (var time in new[] { begin, end })
                                {
                                    var point = points[time];
                                    var name = id + (time == begin ? ".begin" : ".end");
                                    var sign = (time == end) == positive ? "+" : "-";
                                    snapped |= point.Snapped;
                                    result.Contributions.Add(id == "station"
                                        ? new BalanceTerm(name,sign,point.Energy!.Value.ToFixed()+" J",null,"1",null)
                                        : MeasurementUncertainty.FromSource(name,sign,point.Source!));
                                }
                            }
                            Endpoints("station", stationPoints, Direction == "charge");
                            Endpoints("vehicle", primary, Direction == "discharge");
                            if (snapped) result.Contributions.Add(new("alignment","+","0 J",null));

                            if (bound.HasValue)
                            {

                                result.UncertaintyBound  = EnergyText(bound.Value);
                                result.Verdict           = residual.Abs() <= bound.Value ? "withinTolerance" : "deviation";

                                if (result.Verdict == "deviation")
                                    findings.Add(EVFinding.Warning("RECONCILIATION_DEVIATION",
                                                                   "Residual exceeds the sum of stated endpoint uncertainties."));

                            }
                            else
                                Unresolved("Absolute uncertainty missing for an interval endpoint.");

                        }

                    }

                }

                result.Provenance = new JObject {
                    ["interval"] = result.IntervalBegin is null ? null : new JObject {
                        ["begin"] = result.IntervalBegin, ["end"] = result.IntervalEnd
                    },
                    ["stationMeterId"] = station?["energyMeterId"]?.DeepClone(),
                    ["vehicleMeterId"] = ev?.EnergyMeterId?.DeepClone(),
                    ["auxiliaryMeterId"] = needsAux ? aux?.EnergyMeterId?.DeepClone() : null,
                    ["calibration"] = new JObject {
                        ["declared"] = ev?.Calibrated?.Type == JTokenType.Boolean ? ev.Calibrated.DeepClone() : null,
                        ["dccHash"] = ev?.DccHash, ["dccUrl"] = ev?.DccUrl, ["verification"] = "notEvaluated"
                    }
                };

                if ((Direction == "charge" ? DCC?.ChargeBalance : DCC?.DischargeBalance) is { } dccBalance)
                {
                    result.DCCBalance = dccBalance;
                    EVFinding.AddNew(findings, dccBalance.Findings);
                }

                if (declared?["verdict"] is JToken declaredVerdict && !EVJSON.StrictEquals(declaredVerdict, new JValue(result.Verdict)))
                {

                    var verdict              = EVJSON.Str(declaredVerdict);
                    var directContradiction  = (verdict == "withinTolerance" && result.Verdict == "deviation") ||
                                               (verdict == "deviation"       && result.Verdict == "withinTolerance");

                    findings.Add(new EVFinding("RECONCILIATION_VERDICT_MISMATCH",
                                               directContradiction ? EVFindingSeverity.Error : EVFindingSeverity.Warning,
                                               $"Declared {EVJSON.JSString(declaredVerdict)}, calculated {result.Verdict}."));

                }

                if (findings.Any(finding => finding.Severity == EVFindingSeverity.Error))
                    result.Status = result.Status.Worst(EVVerificationStatus.Invalid);

                else if (findings.Any(finding => finding.Severity == EVFindingSeverity.Warning))
                    result.Status = result.Status.Worst(EVVerificationStatus.Warning);

                return result;

            }

            var charge     = Build("charge");
            var discharge  = Build("discharge");

            if (charge is null && discharge is null && aux is null && model is null)
                return null;

            return new EVReconciliationVerificationResult(
                       EVVerificationStatusExtensions.Worst(
                           charge?.   Status ?? EVVerificationStatus.Valid,
                           discharge?.Status ?? EVVerificationStatus.Valid,
                           aux?.      Status ?? EVVerificationStatus.Valid,
                           charge is null && discharge is null && aux is null ? EVVerificationStatus.Warning : EVVerificationStatus.Valid
                       ),
                       charge,
                       discharge,
                       auxTotal.HasValue ? FormatKWhAsMetrologicalText(auxTotal.Value) : null
                   );

        }

        #endregion

        #region VerifyControlPilotEvents(Session, Document, PublicKeys = null)

        /// <summary>
        /// Extract and verify the CP_STATE_CHANGED Control Pilot lifecycle events
        /// of the EV and the station from the legally relevant log messages, align
        /// the EV timestamps onto the station clock, and compare the milestones
        /// both sides reported. Null without such events.
        /// </summary>
        /// <param name="Session">The charging session, as JSON.</param>
        /// <param name="Document">The charge transparency record it is part of, as JSON.</param>
        /// <param name="PublicKeys">Caller-supplied trusted keys; null to fall back to the keys the document lists.</param>
        public static CPSessionEventsVerificationResult? VerifyControlPilotEvents(JObject                            Session,
                                                                                  JObject                            Document,
                                                                                  IReadOnlyList<DocumentPublicKey>?  PublicKeys   = null)
        {

            var cpMessages     = EVJSON.Objects(Session["legallyRelevantLogMessages"]).
                                        Where(message => EVJSON.Str(message["code"]) == "CP_STATE_CHANGED").
                                        ToArray();

            if (cpMessages.Length == 0)
                return null;

            var clockSeries    = EVJSON.Objects(Session["clockComparisons"]).ToArray();
            var invalidClocks  = new HashSet<JObject>(
                                     clockSeries.Where(series => EVClockAlignment.VerifyClockComparisonSeries(series, Document, Session, PublicKeys).Status == EVVerificationStatus.Invalid),
                                     ReferenceEqualityComparer.Instance
                                 );

            var events         = new List<CPStateEventRecord>();
            var findings       = new List<EVFinding>();
            var overallStatus  = EVVerificationStatus.Valid;

            foreach (var message in cpMessages)
            {

                var data          = message["data"] as JObject ?? [];
                var rawRole       = EVJSON.Str(data["issuerRole"]);
                var issuerRole    = rawRole is "electricVehicle" or "chargingStation" ? rawRole : "unknown";
                var rawMilestone  = EVJSON.Str(data["milestone"]);
                var milestone     = rawMilestone is not null && milestones.Contains(rawMilestone) ? rawMilestone : null;

                var policy        = new EVReceiptPolicy(
                                        EVReceipt.ControlPilot,
                                        issuerRole,
                                        EVSignaturePolicy.CreateEVSignatureContext(EVReceipt.ControlPilot, Session)
                                    );

                var signatureVerification = EVSignaturePolicy.VerifyEVSignatures(message, Document, "signatures", PublicKeys, policy);

                if (signatureVerification.Status is DocumentSignaturesStatus.NoneValid or DocumentSignaturesStatus.SomeValid)
                {
                    overallStatus = EVVerificationStatus.Invalid;
                    findings.Add(EVFinding.Error("CP_EVENT_SIGNATURE_INVALID",
                                                 $"CP_STATE_CHANGED event at '{EVJSON.JSString(message["timestamp"])}' failed signature verification ('{signatureVerification.Status.AsText()}')."));
                }

                else if (signatureVerification.Status == DocumentSignaturesStatus.Unsigned)
                    overallStatus = overallStatus.Worst(EVVerificationStatus.Unsigned);

                EVSignaturePolicy.RecordEVSignatureFindings(findings, signatureVerification);

                foreach (var assessment in signatureVerification.Assessments)
                {

                    if (assessment.Authorization == EVSignatureAuthorization.Rejected)
                        overallStatus = EVVerificationStatus.Invalid;

                    if (assessment.Authorization == EVSignatureAuthorization.Unproven)
                        overallStatus = overallStatus.Worst(EVVerificationStatus.Warning);

                }

                var clocks            = clockSeries.Where(series => EVJSON.Str(series["peerRole"]) == "stationController" &&
                                                                    (data["clockComparisonSeriesId"] is null || EVJSON.StrictEquals(series["@id"], data["clockComparisonSeriesId"])) &&
                                                                    (data["clockId"]                 is null || EVJSON.StrictEquals((series["evClock"] as JObject)?["clockId"], data["clockId"]))).
                                                    ToArray();

                var clock             = clocks.Length == 1 ? clocks[0] : null;

                var alignedTimestamp  = issuerRole == "electricVehicle" && clock is not null && !invalidClocks.Contains(clock)
                                            ? EVClockAlignment.AlignEVTimestampToPeer(EVJSON.JSString(message["timestamp"]), clock)
                                            : null;

                if (issuerRole == "electricVehicle" && alignedTimestamp is null)
                {
                    findings.Add(EVFinding.Warning("CP_CLOCK_UNRESOLVED", "No unambiguous clock comparison covers the EV event."));
                    overallStatus = overallStatus.Worst(EVVerificationStatus.Warning);
                }

                events.Add(new CPStateEventRecord(
                               issuerRole,
                               message["timestamp"],
                               signatureVerification,
                               EVJSON.Str(message["@id"]),
                               alignedTimestamp,
                               clock?["peerClockId"],
                               EVJSON.Str(data["previousState"]),
                               EVJSON.Str(data["currentState"]),
                               milestone,
                               EVJSON.Str(data["clockId"])
                           ));

            }

            #region Pair the station and EV milestones

            var milestoneComparisons = new List<CPMilestoneComparison>();

            foreach (var milestone in milestones)
            {

                var stationEvent  = events.FirstOrDefault(cpEvent => cpEvent.Milestone == milestone && cpEvent.IssuerRole == "chargingStation");
                var evEvent       = events.FirstOrDefault(cpEvent => cpEvent.Milestone == milestone && cpEvent.IssuerRole == "electricVehicle");

                if (stationEvent is null && evEvent is null)
                    continue;

                String? difference = null;

                if (stationEvent is not null && evEvent?.AlignedTimestamp is not null &&
                    (stationEvent.ClockId is null || EVJSON.StrictEquals(new JValue(stationEvent.ClockId), evEvent.PeerClockId)))
                {

                    var stationMs = EVJSON.ParseTimestampMs(EVJSON.JSString(stationEvent.Timestamp));
                    var evMs      = EVJSON.ParseTimestampMs(evEvent.AlignedTimestamp);

                    if (stationMs.HasValue && evMs.HasValue)
                        difference = FormatMsAsMetrologicalText(new ExactDecimal(stationMs.Value - evMs.Value));

                }

                else if (stationEvent is not null && evEvent?.AlignedTimestamp is not null)
                {
                    overallStatus = overallStatus.Worst(EVVerificationStatus.Warning);
                    findings.Add(EVFinding.Warning("CP_CLOCK_UNRESOLVED", "The station event uses a different peer clock."));
                }

                milestoneComparisons.Add(new CPMilestoneComparison(
                                             milestone,
                                             stationEvent?.Timestamp,
                                             evEvent?.     Timestamp,
                                             evEvent?.     AlignedTimestamp,
                                             difference
                                         ));

            }

            #endregion

            return new CPSessionEventsVerificationResult(
                       overallStatus,
                       events,
                       milestoneComparisons,
                       findings
                   );

        }

        #endregion


        #region (private) OrderedPoints(Points)

        /// <summary>
        /// The points by their millisecond, or none at all, unless every point
        /// carries an explicit offset, no digits below the millisecond, a
        /// strictly increasing time and a non-negative, non-decreasing energy.
        /// </summary>
        private static Dictionary<Int64, EnergyPoint> OrderedPoints(IEnumerable<EnergyPoint> Points)
        {

            var indexed    = new Dictionary<Int64, EnergyPoint>();
            Int64? lastTime  = null;
            ExactDecimal? lastValue = null;

            foreach (var point in Points)
            {

                var time = EVJSON.ParseTimestampMs(point.Time);

                // Millisecond alignment must not collapse distinct sub-millisecond instants.
                if (!TimeZoneSuffix().IsMatch(point.Time) || SubMillisecondDigits().IsMatch(point.Time) ||
                    !time.HasValue || (lastTime.HasValue && time.Value <= lastTime.Value) ||
                    !point.Energy.HasValue || point.Energy.Value.IsNegative ||
                    (lastValue.HasValue && point.Energy.Value < lastValue.Value))
                    return [];

                indexed[time.Value] = point;
                lastTime            = time.Value;
                lastValue           = point.Energy.Value;

            }

            return indexed;

        }

        #endregion

        #region (private) Unique(Items)

        private static T? Unique<T>(IReadOnlyList<T> Items) where T : class

            => Items.Count == 1 ? Items[0] : null;

        #endregion

        #region (private) Difference(Points, Begin, End)

        private static EnergyDifference? Difference(Dictionary<Int64, EnergyPoint> Points, Int64 Begin, Int64 End)
        {

            if (!Points.TryGetValue(Begin, out var a) || !Points.TryGetValue(End, out var b) ||
                !a.Energy.HasValue || !b.Energy.HasValue)
                return null;

            return new EnergyDifference(
                       EnergyQuantities.SubtractQuantities(b.Energy.Value, a.Energy.Value),
                       a.Uncertainty.HasValue && b.Uncertainty.HasValue && !a.Uncertainty.Value.IsNegative && !b.Uncertainty.Value.IsNegative
                           ? EnergyQuantities.SubtractQuantities(a.Uncertainty.Value, -b.Uncertainty.Value)
                           : null
                   );

        }

        #endregion

        #region (private) EnergyText(Joules)

        private static String EnergyText(ExactDecimal Joules)

            => FormatKWhAsMetrologicalText(EnergyQuantities.JoulesToKWh(Joules));

        #endregion

    }

}
