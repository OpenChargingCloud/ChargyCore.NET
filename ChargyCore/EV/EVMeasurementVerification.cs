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

using org.GraphDefined.Vanaheimr.Illias;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

using cloud.charging.open.chargy.Crypto;

using static cloud.charging.open.chargy.EV.EVMetrologicalCBOR;

#endregion

namespace cloud.charging.open.chargy.EV
{

    /// <summary>
    /// CTR-EV measurement verification, and the verification of all CTR-EV
    /// evidence of a charging session.
    /// </summary>
    public static partial class EVMeasurementVerification
    {

        #region Data

        private static readonly HashSet<String> cumulativeCounterDirections = new (StringComparer.Ordinal) {
            "charge", "discharge", "auxiliary", "reactiveCapacitive", "reactiveInductive"
        };

        private const UInt16 WattId                    = 3;
        private const UInt16 VoltAmpereReactiveHourId  = 13;

        [GeneratedRegex(@"^EV_ENERGY_(CHARGED|DISCHARGED|AUXILIARY)$")]
        private static partial Regex EnergyRegisterName();

        [GeneratedRegex(@"(?:^|:)[12]\.8\.0(?:\*|$)")]
        private static partial Regex EnergyRegisterOBIS();

        #endregion


        #region VerifyEVMeasurementSeries(Series, Document, Session = null, PublicKeys = null)

        /// <summary>
        /// Verify one EV measurement series: resolve its EV energy meter,
        /// enforce the ISO 15118-20 sign and monotonicity rules of cumulative
        /// registers, verify the signatures, station countersignatures and the
        /// hash chain of every value, and report a missing independence of the
        /// charging station.
        /// </summary>
        /// <param name="Series">An EV measurement series.</param>
        /// <param name="Document">The charge transparency record it is part of.</param>
        /// <param name="Session">The charging session, to bind the signatures to; null when unknown.</param>
        /// <param name="PublicKeys">Caller-supplied trusted keys; null to fall back to the keys the document lists.</param>
        public static EVMeasurementSeriesVerificationResult VerifyEVMeasurementSeries(JObject                            Series,
                                                                                      JObject                            Document,
                                                                                      JObject?                           Session      = null,
                                                                                      IReadOnlyList<DocumentPublicKey>?  PublicKeys   = null)
        {

            var seriesFindings   = new List<EVFinding>();
            var valueResults     = new List<EVMeasurementValueVerificationResult>();
            var values           = EVJSON.Arr(Series["values"]) ?? [];
            var name             = EVJSON.JSString(Series["name"]);
            var direction        = EVJSON.Str(Series["direction"]);

            var vehicleId        = EVJSON.IsNullish(Series["electricVehicleId"]) ? Session?["electricVehicleId"] : Series["electricVehicleId"];
            var resolvedMeter    = FindEVMeter(EVDualCTRMerge.SourceOf(Series, Document), Series["energyMeterId"], vehicleId);
            var meterResolved    = resolvedMeter is not null;

            if (!meterResolved)
                seriesFindings.Add(EVFinding.Warning("EV_METER_NOT_RESOLVED",
                                                     $"EV energyMeterId '{EVJSON.JSString(Series["energyMeterId"])}' could not be resolved in electricVehicles[].energyMeters[]."));

            if (!EVJSON.IsTruthy(Series["independentOfEVSE"]))
                seriesFindings.Add(EVFinding.Warning("EV_MEASUREMENT_NOT_INDEPENDENT",
                                                     $"EV measurement series '{name}' is not fully independent of the charging station (independentOfEVSE=false)."));

            var cumulative       = IsCumulativeCounterSeries(Series);
            var verifyChain      = EVJSON.IsTrue(Series["verifyChain"]);
            Boolean? chainValid      = verifyChain ? true : null;
            Boolean? monotonicValid  = cumulative  ? true : null;

            String?        previousEntryHash   = null;
            ExactDecimal?  previousComparable  = null;
            Int64?         previousTimestamp   = null;
            ExactDecimal?  firstComparable     = null;
            ExactDecimal?  lastComparable      = null;

            var energyRegister   = EnergyRegisterName().IsMatch(name) ||
                                   EnergyRegisterOBIS().IsMatch(EVJSON.JSString(Series["obis"])) ||
                                   (cumulative && direction is "charge" or "discharge" or "auxiliary");
            var reactiveRegister = cumulative && direction is "reactiveCapacitive" or "reactiveInductive";

            UnitExpression? seriesUnit       = null;
            Boolean?        seriesIsEnergy   = null;
            String?         seriesUnitSymbol = null;

            var meterKeyIds      = resolvedMeter?["publicKeyIds"] is JArray keyIds
                                       ? keyIds.Select(EVJSON.Str).Where(id => id is not null).Select(id => id!)
                                       : null;

            var policy           = new EVReceiptPolicy(
                                       EVReceipt.Measurement,
                                       "electricVehicle",
                                       Session is not null ? EVSignaturePolicy.CreateEVSignatureContext(EVReceipt.Measurement, Session, Series) : null,
                                       EVJSON.Str(Series["energyMeterId"]),
                                       meterKeyIds,
                                       meterResolved &&
                                       (!EVJSON.Has(Series, "electricVehicleId") ||
                                        Session is null || !EVJSON.Has(Session, "electricVehicleId") ||
                                        EVJSON.StrictEquals(Series["electricVehicleId"], Session["electricVehicleId"]))
                                   );

            for (var index = 0; index < values.Count; index++)
            {

                var entry       = values[index] as JObject ?? [];
                var findings    = new List<EVFinding>();
                var hasError    = false;
                var hasWarning  = false;

                var timestamp   = EVJSON.ParseTimestampMs(EVJSON.Str(entry["timestamp"]));

                if (!timestamp.HasValue)
                {
                    hasError = true;
                    findings.Add(EVFinding.Error("EV_VALUE_INVALID_TIMESTAMP",
                                                 $"EV measurement value {index} has invalid timestamp '{EVJSON.JSString(entry["timestamp"])}'."));
                }
                else
                {

                    if (previousTimestamp.HasValue && timestamp < previousTimestamp)
                    {
                        hasWarning = true;
                        findings.Add(EVFinding.Warning("EV_VALUE_NON_MONOTONIC_TIMESTAMP",
                                                       $"EV measurement value {index} timestamp '{EVJSON.JSString(entry["timestamp"])}' precedes the previous sample."));
                    }

                    previousTimestamp = timestamp;

                }

                var parsed               = ParseMetrologicalMeasurement(EVJSON.Str(entry["value"]));
                Boolean? entryMonotonic  = cumulative ? true : null;

                if (parsed is null)
                {

                    hasError = true;

                    if (cumulative)
                    {
                        entryMonotonic = false;
                        monotonicValid = false;
                    }

                    findings.Add(EVFinding.Error("EV_VALUE_INVALID_METROLOGICAL_TEXT",
                                                 $"EV measurement value {index} ('{EVJSON.JSString(entry["value"])}') is not valid Metrological Text."));

                }
                else if ((energyRegister   && !parsed.EnergyJoules.HasValue) ||
                         (reactiveRegister && parsed.UnitId != VoltAmpereReactiveHourId) ||
                         (name == "EV_POWER_ACTIVE" && parsed.UnitId != WattId) ||
                         (seriesUnit.HasValue &&
                          !(seriesIsEnergy == true && parsed.EnergyJoules.HasValue) &&
                          !SameUnitQuantity(seriesUnit.Value, parsed.MetrologicalValue.Unit)))
                {

                    hasError = true;

                    if (cumulative)
                    {
                        entryMonotonic = false;
                        monotonicValid = false;
                    }

                    findings.Add(EVFinding.Error("EV_VALUE_DIMENSION_MISMATCH",
                                                 $"Reading '{EVJSON.JSString(entry["value"])}' has an incompatible unit for series '{name}'."));

                }
                else
                {

                    var comparable = parsed.EnergyJoules ?? parsed.MagnitudeBase;

                    seriesIsEnergy ??= parsed.EnergyJoules.HasValue;
                    seriesUnit     ??= parsed.MetrologicalValue.Unit;

                    seriesUnitSymbol ??= parsed.UnitSymbol;

                    if (cumulative)
                    {

                        if (comparable.IsNegative)
                        {
                            hasError       = true;
                            entryMonotonic = false;
                            monotonicValid = false;
                            findings.Add(EVFinding.Error("EV_COUNTER_NEGATIVE",
                                                         $"Cumulative EV counter '{name}' at index {index} has negative value '{EVJSON.JSString(entry["value"])}'."));
                        }

                        if (previousComparable.HasValue && comparable < previousComparable.Value)
                        {
                            hasError       = true;
                            entryMonotonic = false;
                            monotonicValid = false;
                            findings.Add(EVFinding.Error("EV_COUNTER_NON_MONOTONIC",
                                                         $"Cumulative EV counter '{name}' decreased at index {index} ('{EVJSON.JSString(entry["value"])}')."));
                        }

                    }

                    firstComparable    ??= comparable;
                    lastComparable       = comparable;
                    previousComparable   = comparable;

                }

                #region Hash chain

                Boolean? entryChainValid = null;

                if (verifyChain)
                {

                    if (index == 0)
                    {

                        entryChainValid = EVJSON.IsNullish(entry["previousValueHash"]);

                        if (entryChainValid == false)
                        {
                            hasError   = true;
                            chainValid = false;
                            findings.Add(EVFinding.Error("EV_CHAIN_INVALID_GENESIS",
                                                         "First EV measurement value must have previousValueHash = null or omitted."));
                        }

                    }
                    else
                    {

                        var actualHash  = EVJSON.Str(entry["previousValueHash"])?.ToLowerInvariant();
                        entryChainValid = previousEntryHash is not null && actualHash == previousEntryHash;

                        if (entryChainValid == false)
                        {
                            hasError   = true;
                            chainValid = false;
                            findings.Add(EVFinding.Error("EV_CHAIN_BROKEN",
                                                         $"EV measurement value {index} previousValueHash '{EVJSON.JSString(entry["previousValueHash"])}' does not match previous value hash '{previousEntryHash ?? "null"}'."));
                        }

                    }

                    previousEntryHash = DocumentSignatures.ComputeCanonicalObjectHash(entry);

                }

                #endregion

                #region Signatures and station countersignatures

                var signatureVerification = EVSignaturePolicy.VerifyEVSignatures(entry, Document, "signatures", PublicKeys, policy);

                if (signatureVerification.Status is DocumentSignaturesStatus.NoneValid or DocumentSignaturesStatus.SomeValid)
                {
                    hasError = true;
                    findings.Add(EVFinding.Error("EV_VALUE_SIGNATURE_INVALID",
                                                 $"EV measurement value {index} signature verification returned '{signatureVerification.Status.AsText()}'."));
                }

                var countersignatureVerification = entry["stationCountersignatures"] is JArray { Count: > 0 }
                                                       ? EVSignaturePolicy.VerifyEVSignatures(entry, Document, "stationCountersignatures", PublicKeys, policy, signatureVerification)
                                                       : null;

                if (countersignatureVerification?.Status is DocumentSignaturesStatus.NoneValid or DocumentSignaturesStatus.SomeValid)
                {
                    hasWarning = true;
                    findings.Add(EVFinding.Warning("EV_VALUE_COUNTERSIGNATURE_INVALID",
                                                   $"EV measurement value {index} station countersignature returned '{countersignatureVerification.Status.AsText()}'."));
                }

                EVSignaturePolicy.RecordEVSignatureFindings(findings, signatureVerification, countersignatureVerification);

                hasError   |= findings.Any(finding => finding.Severity == EVFindingSeverity.Error);
                hasWarning |= findings.Any(finding => finding.Severity == EVFindingSeverity.Warning);

                #endregion

                valueResults.Add(new EVMeasurementValueVerificationResult(
                                     index,
                                     hasError
                                         ? EVVerificationStatus.Invalid
                                         : hasWarning
                                               ? EVVerificationStatus.Warning
                                               : signatureVerification.Status == DocumentSignaturesStatus.AllValid
                                                     ? EVVerificationStatus.Valid
                                                     : EVVerificationStatus.Unsigned,
                                     signatureVerification,
                                     findings,
                                     parsed is not null ? entry["value"] : null,
                                     entryChainValid,
                                     entryMonotonic,
                                     countersignatureVerification
                                 ));

            }

            #region Delta

            String? deltaText   = null;
            String? deltaJoules = null;

            if (monotonicValid == true && firstComparable.HasValue && lastComparable.HasValue && values.Count >= 2)
            {

                var delta = EnergyQuantities.SubtractQuantities(lastComparable.Value, firstComparable.Value);

                if (seriesIsEnergy == true)
                {
                    deltaJoules = delta.ToString();
                    deltaText   = FormatKWhAsMetrologicalText(EnergyQuantities.JoulesToKWh(delta));
                }

                else if (seriesUnitSymbol is not null)
                    deltaText = $"{delta} {seriesUnitSymbol}";

                else
                    deltaText = delta.ToString();

            }

            #endregion

            var overallStatus = valueResults.Count == 0 ? EVVerificationStatus.Unsigned : EVVerificationStatus.Valid;

            foreach (var valueResult in valueResults)
                overallStatus = overallStatus.Worst(valueResult.Status);

            if (seriesFindings.Any(finding => finding.Severity == EVFindingSeverity.Error))
                overallStatus = EVVerificationStatus.Invalid;

            else if (seriesFindings.Any(finding => finding.Severity == EVFindingSeverity.Warning))
                overallStatus = overallStatus.Worst(EVVerificationStatus.Warning);

            return new EVMeasurementSeriesVerificationResult(
                       Series["energyMeterId"],
                       Series["name"],
                       Series["measuringPoint"],
                       Series["direction"],
                       Series["independentOfEVSE"],
                       meterResolved,
                       overallStatus,
                       values.Count,
                       valueResults,
                       seriesFindings,
                       resolvedMeter?["calibrated"],
                       deltaText,
                       deltaJoules,
                       chainValid,
                       monotonicValid
                   ) {
                       DccHash = EVJSON.Str(resolvedMeter?["dccHash"]),
                       DccUrl  = EVJSON.Str(resolvedMeter?["dccUrl"])
                   };

        }

        #endregion

        #region VerifySessionEVData(Session, Document, PublicKeys = null, ArithmeticTolerance = null, ClockStepThreshold = null, DCC = null)

        /// <summary>
        /// Verify all CTR-EV evidence of a charging session: clock comparison
        /// series, EV measurement series, EV confirmations, scheduled reading
        /// requests, Control Pilot events and the energy balance. Null when the
        /// session carries no CTR-EV evidence at all, so that a plain charge
        /// transparency record stays untouched. The session is not modified.
        /// </summary>
        /// <param name="Session">The charging session, as JSON.</param>
        /// <param name="Document">The charge transparency record it is part of, as JSON.</param>
        /// <param name="PublicKeys">Caller-supplied trusted keys; null to fall back to the keys the document lists.</param>
        /// <param name="ArithmeticTolerance">The allowed clock arithmetic discrepancy (default "2 ms").</param>
        /// <param name="ClockStepThreshold">The smallest unexplained offset jump that counts as a clock step (default "500 ms").</param>
        /// <param name="DCC">The verification of the calibration certificates of the energy meters.</param>
        public static EVSessionVerificationResult? VerifySessionEVData(JObject                            Session,
                                                                       JObject                            Document,
                                                                       IReadOnlyList<DocumentPublicKey>?  PublicKeys            = null,
                                                                       String?                            ArithmeticTolerance   = null,
                                                                       String?                            ClockStepThreshold    = null,
                                                                       SessionDCCVerification?            DCC                   = null)
        {

            var clockSeries    = EVJSON.Objects(Session["clockComparisons"]).        ToArray();
            var evSeries       = EVJSON.Objects(Session["evMeasurements"]).          ToArray();
            var confirmations  = EVJSON.Arr    (Session["evConfirmations"]);
            var requests       = EVJSON.Arr    (Session["scheduledReadingRequests"]);

            var hasClock       = Session["clockComparisons"] is JArray { Count: > 0 };
            var hasEV          = Session["evMeasurements"]   is JArray { Count: > 0 };
            var hasConfirm     = confirmations is { Count: > 0 };
            var hasScheduled   = requests      is { Count: > 0 };
            var hasCP          = EVJSON.Objects(Session["legallyRelevantLogMessages"]).Any(message => EVJSON.Str(message["code"]) == "CP_STATE_CHANGED");
            var hasRecon       = EVJSON.Has(Session, "evReconciliation");

            var hasDCC         = DCC?.HasEvidence == true;

            if (!hasClock && !hasEV && !hasConfirm && !hasScheduled && !hasCP && !hasRecon && !hasDCC)
                return null;

            var findings       = new List<EVFinding>();

            Boolean? vehicleResolved = null;

            if (EVJSON.Has(Session, "electricVehicleId"))
            {

                vehicleResolved = FindVehicle(Document, Session["electricVehicleId"]) is not null;

                if (vehicleResolved == false)
                    findings.Add(EVFinding.Warning("EV_VEHICLE_NOT_RESOLVED",
                                                   $"electricVehicleId '{EVJSON.JSString(Session["electricVehicleId"])}' could not be resolved in electricVehicles[]."));

            }

            var clockComparisonResults  = clockSeries.Select(series => EVClockAlignment.VerifyClockComparisonSeries(series, Document, Session, PublicKeys, ArithmeticTolerance, ClockStepThreshold)).ToArray();

            var controllers             = clockSeries.Where(series => EVJSON.Str(series["peerRole"]) == "stationController").ToArray();
            var meters                  = clockSeries.Where(series => EVJSON.Str(series["peerRole"]) == "energyMeter").      ToArray();
            var stationToMeterOffset    = controllers.Length == 1 && meters.Length == 1
                                              ? EVClockAlignment.ComputeStationToMeterOffset(controllers[0], meters[0])
                                              : null;

            var evMeasurementResults    = evSeries.Select(series => VerifyEVMeasurementSeries(series, Document, Session, PublicKeys)).ToArray();

            var evConfirmationResults   = hasConfirm
                                              ? EVConfirmationVerification.VerifyEVConfirmations(confirmations!, Session, Document, PublicKeys)
                                              : null;

            var scheduledReadingResults = hasScheduled
                                              ? ScheduledReadingVerification.VerifyScheduledReadingRequests(requests!, Session, Document, PublicKeys, ClockStepThreshold)
                                              : null;

            var controlPilotResult      = hasCP
                                              ? EVReconciliation.VerifyControlPilotEvents(Session, Document, PublicKeys)
                                              : null;

            var reconciliationResult    = EVReconciliation.VerifyEVReconciliation(Session, evMeasurementResults,
                clockSeries.Where((_, i) => clockComparisonResults[i].Status == EVVerificationStatus.Invalid).ToArray(), DCC);

            if (hasDCC)
                EVFinding.AddNew(findings, DCC!.Findings);

            var overallStatus           = EVVerificationStatus.Valid;

            foreach (var result in clockComparisonResults)
                overallStatus = overallStatus.Worst(result.Status);

            foreach (var result in evMeasurementResults)
                overallStatus = overallStatus.Worst(result.Status);

            foreach (var result in evConfirmationResults ?? [])
                overallStatus = overallStatus.Worst(result.Status);

            foreach (var result in scheduledReadingResults ?? [])
                overallStatus = overallStatus.Worst(result.Status);

            if (controlPilotResult is not null)
                overallStatus = overallStatus.Worst(controlPilotResult.Status);

            if (reconciliationResult is not null)
                overallStatus = overallStatus.Worst(reconciliationResult.Status);

            if (findings.Any(finding => finding.Severity == EVFindingSeverity.Error))
                overallStatus = EVVerificationStatus.Invalid;

            else if (findings.Any(finding => finding.Severity == EVFindingSeverity.Warning))
                overallStatus = overallStatus.Worst(EVVerificationStatus.Warning);

            return new EVSessionVerificationResult(
                       overallStatus,
                       clockComparisonResults,
                       evMeasurementResults,
                       findings,
                       Session.Property("electricVehicleId")?.Value,
                       vehicleResolved,
                       stationToMeterOffset,
                       evConfirmationResults,
                       scheduledReadingResults,
                       controlPilotResult,
                       reconciliationResult,
                       hasDCC ? DCC : null
                   );

        }

        #endregion

        #region BuildEVSessionDetailSummary(Result)

        /// <summary>
        /// A presentation summary of the CTR-EV verification of a charging session.
        /// </summary>
        /// <param name="Result">The CTR-EV verification of a charging session.</param>
        public static EVSessionDetailSummary BuildEVSessionDetailSummary(EVSessionVerificationResult Result)
        {

            var confirmations = Result.EVConfirmationResults ?? [];
            var findingCodes  = new List<String>();

            void Add(IEnumerable<EVFinding> Findings)
            {
                foreach (var finding in Findings)
                    if (!findingCodes.Contains(finding.Code))
                        findingCodes.Add(finding.Code);
            }

            Add(Result.Findings);

            foreach (var clockResult in Result.ClockComparisonResults)
            {
                Add(clockResult.Findings);
                foreach (var valueResult in clockResult.ValueResults)
                    Add(valueResult.Findings);
            }

            foreach (var measurementResult in Result.EVMeasurementResults)
            {
                Add(measurementResult.Findings);
                foreach (var valueResult in measurementResult.ValueResults)
                    Add(valueResult.Findings);
            }

            foreach (var confirmation in confirmations)
                Add(confirmation.Findings);

            foreach (var scheduledReading in Result.ScheduledReadingResults ?? [])
                Add(scheduledReading.Findings);

            Add(Result.ControlPilotResult?.Findings              ?? []);
            Add(Result.ReconciliationResult?.Findings            ?? []);
            Add(Result.ReconciliationResult?.Charge?.Findings    ?? []);
            Add(Result.ReconciliationResult?.Discharge?.Findings ?? []);

            var dcc = Result.DCCVerification is not null ? DCCVerification.BuildSummary(Result.DCCVerification) : null;

            foreach (var code in dcc?["findingCodes"]?.Values<String>() ?? [])
                if (!findingCodes.Contains(code!))
                    findingCodes.Add(code!);

            return new EVSessionDetailSummary(
                       Result.Status,
                       Result.ClockComparisonResults.Count,
                       Result.EVMeasurementResults.Count,
                       confirmations.Count,
                       confirmations.Count(confirmation => EVJSON.Str(confirmation.Decision) == "accepted"),
                       confirmations.Count(confirmation => EVJSON.Str(confirmation.Decision) == "rejected"),
                       confirmations.Count(confirmation => EVJSON.Str(confirmation.Decision) == "acknowledged"),
                       Result.ScheduledReadingResults?.Count ?? 0,
                       Result.ControlPilotResult?.Events.Count ?? 0,
                       findingCodes,
                       Result.ElectricVehicleId,
                       Result.StationToMeterOffset,
                       dcc
                   );

        }

        #endregion


        #region (internal) VehiclesIn (Document)

        /// <summary>
        /// Every electric vehicle the document describes: electricVehicles[]
        /// and electricVehicle.
        /// </summary>
        internal static IEnumerable<JObject> VehiclesIn(JObject Document)
        {

            var entries = new List<JToken>();

            if (Document["electricVehicles"] is JArray vehicles)
                entries.AddRange(vehicles);

            if (EVJSON.Has(Document, "electricVehicle"))
                entries.Add(Document["electricVehicle"]!);

            return entries.OfType<JObject>().Where(vehicle => vehicle.Property("@id") is not null);

        }

        #endregion

        #region (internal) FindVehicle(Document, ElectricVehicleId)

        /// <summary>
        /// The electric vehicle with the given "@id", when it is unique.
        /// </summary>
        internal static JObject? FindVehicle(JObject Document, JToken? ElectricVehicleId)
        {

            var matches = VehiclesIn(Document).Where(vehicle => EVJSON.StrictEquals(vehicle["@id"], ElectricVehicleId)).ToArray();

            return matches.Length == 1 ? matches[0] : null;

        }

        #endregion

        #region (private)  FindEVMeter(Document, EnergyMeterId, ElectricVehicleId)

        private static JObject? FindEVMeter(JObject Document, JToken? EnergyMeterId, JToken? ElectricVehicleId)
        {

            var vehicles = ElectricVehicleId is null
                               ? VehiclesIn(Document)
                               : FindVehicle(Document, ElectricVehicleId) is JObject vehicle ? [ vehicle ] : [];

            var meters   = vehicles.SelectMany(vehicle => EVJSON.Objects(vehicle["energyMeters"])).
                                    Where     (meter   => EVJSON.StrictEquals(meter["@id"], EnergyMeterId)).
                                    ToArray();

            return meters.Length == 1 ? meters[0] : null;

        }

        #endregion

        #region (private)  IsCumulativeCounterSeries(Series)

        private static Boolean IsCumulativeCounterSeries(JObject Series)
        {

            var valueType = EVJSON.Str(Series["valueType"]);
            var direction = EVJSON.Str(Series["direction"]);

            if (valueType == "counter")
                return true;

            if (valueType == "gauge" || direction == "bidirectional")
                return false;

            return direction is not null && cumulativeCounterDirections.Contains(direction);

        }

        #endregion

    }

}
