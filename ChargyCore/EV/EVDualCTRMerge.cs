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

#endregion

namespace cloud.charging.open.chargy.EV
{

    /// <summary>
    /// The reconciliation of an operator/invoice charge transparency record
    /// against a vehicle-exported one.
    /// </summary>
    public static class EVDualCTRMerge
    {
        // An annotation never enters the signed JSON. A copied signature can
        // have a different source from its enclosing receipt.
        private sealed record Source(JObject Document);

        internal static JObject SourceOf(JToken item, JObject fallback)
            => item.AncestorsAndSelf().Select(node => node.Annotation<Source>()).FirstOrDefault(source => source is not null)?.Document ?? fallback;

        private static JToken CopyFrom(JToken item)
        {
            var copy = item.DeepClone();
            copy.AddAnnotation(new Source((JObject) item.Root));
            return copy;
        }


        #region ReconcileDualCTRs(StationCTR, VehicleCTR, PublicKeys = null)

        /// <summary>
        /// Reconcile a station charge transparency record against a
        /// vehicle-exported one: find EV confirmations the station record omits,
        /// above all omitted rejections; find station readings that contradict
        /// what the vehicle signed; and merge both evidence sets into a new
        /// record whose sessions are verified again. Neither record is modified.
        /// </summary>
        /// <param name="StationCTR">The station charge transparency record, as JSON.</param>
        /// <param name="VehicleCTR">The vehicle charge transparency record, as JSON.</param>
        /// <param name="PublicKeys">Caller-supplied trusted keys; null to fall back to the keys the documents list.</param>
        public static DualCTRMergeResult ReconcileDualCTRs(JObject                            StationCTR,
                                                           JObject                            VehicleCTR,
                                                           IReadOnlyList<DocumentPublicKey>?  PublicKeys   = null)
        {

            DualCTROriginal Inspect(JObject Original)

                => new (PublicKeys is null
                            ? DocumentSignatures.VerifyDocumentSignatures(Original)
                            : DocumentSignatures.VerifyDocumentSignaturesWithKeys(Original, PublicKeys),
                        EVJSON.Objects(Original["chargingSessions"]).
                               Select(session => new DualCTRSessionInspection(
                                                     session.Property("@id")?.Value,
                                                     EVMeasurementVerification.VerifySessionEVData(session, Original, PublicKeys)
                                                 )));

            var station             = Inspect(StationCTR);
            var vehicle             = Inspect(VehicleCTR);
            var merged              = (JObject) StationCTR.DeepClone();
            merged.Remove("signatures");
            if (!JToken.DeepEquals(StationCTR["keyIdGeneration"], VehicleCTR["keyIdGeneration"]))
                merged.Remove("keyIdGeneration");
            foreach (var session in EVJSON.Objects(merged["chargingSessions"]))
                session.AddAnnotation(new Source(StationCTR));

            var topFindings         = new List<EVFinding>();
            var sessionComparisons  = new List<DualCTRSessionComparison>();

            #region Merge electricVehicles and publicKeys without duplicates

            if (VehicleCTR["electricVehicles"] is JArray vehicleEVs)
            {

                if (EVJSON.IsNullish(merged["electricVehicles"]))
                    merged["electricVehicles"] = new JArray();

                if (merged["electricVehicles"] is JArray mergedEVs)
                    foreach (var electricVehicle in vehicleEVs)
                        if (!mergedEVs.Any(existing => EVJSON.StrictEquals(existing["@id"], electricVehicle["@id"])))
                            mergedEVs.Add(electricVehicle.DeepClone());

            }

            if (VehicleCTR["publicKeys"] is JArray vehicleKeys)
            {

                if (EVJSON.IsNullish(merged["publicKeys"]))
                    merged["publicKeys"] = new JArray();

                if (merged["publicKeys"] is JArray mergedKeys)
                    foreach (var publicKey in vehicleKeys)
                    {
                        var publicKeyId = publicKey["@id"];
                        if (publicKeyId is null || !mergedKeys.Any(existing => EVJSON.StrictEquals(existing["@id"], publicKeyId)))
                            mergedKeys.Add(publicKey.DeepClone());
                    }

            }

            #endregion

            if (EVJSON.IsNullish(merged["chargingSessions"]))
                merged["chargingSessions"] = new JArray();

            var mergedSessionArray  = merged["chargingSessions"] as JArray ?? [];
            var mergedSessions      = mergedSessionArray.OfType<JObject>().ToArray();

            var overallStatus       = EVVerificationStatus.Valid;

            var documentStatus = EVVerificationStatus.Valid;
            foreach (var source in new[] { station, vehicle })
            {

                documentStatus = documentStatus.Worst(source.Document.Status switch {
                                    DocumentSignaturesStatus.Unsigned  => EVVerificationStatus.Unsigned,
                                    DocumentSignaturesStatus.AllValid  => PublicKeys is null ? EVVerificationStatus.Warning : EVVerificationStatus.Valid,
                                    _                                  => EVVerificationStatus.Invalid
                                });

                if (source.Document.Signatures.Any(sig => sig.ExcludedProperties?.Contains("chargingSessions") == true))
                {
                    documentStatus = documentStatus.Worst(EVVerificationStatus.Warning);
                    topFindings.Add(EVFinding.Warning("DUAL_CTR_SESSIONS_EXCLUDED",
                        ReferenceEquals(source, station) ? "Station signature excludes chargingSessions." : "Vehicle signature excludes chargingSessions."));
                }
                overallStatus = overallStatus.Worst(documentStatus);
                foreach (var item in source.Sessions)
                    overallStatus = overallStatus.Worst(item.Verification?.Status ?? EVVerificationStatus.Unsigned);

            }

            var vehicles            = EVJSON.Objects(VehicleCTR["chargingSessions"]).ToArray();
            var candidates          = vehicles.Select(session => FindMatchingSessions(session, mergedSessions)).ToArray();
            var assigned            = new HashSet<JObject>(ReferenceEqualityComparer.Instance);

            for (var index = 0; index < vehicles.Length; index++)
            {

                var vehicleSession              = vehicles[index];
                var sessionFindings             = new List<EVFinding>();
                var omittedConfirmationIds      = new List<JToken?>();
                var omittedRejectionIds         = new List<JToken?>();
                var conflictingStationReadings  = new List<JToken?>();

                var matches                     = candidates[index];
                var matchedStationSession       = matches.Length == 1 ? matches[0] : null;
                var ambiguous                   = matches.Length > 1 ||
                                                  (matchedStationSession is not null &&
                                                   candidates.Count(list => list.Any(candidate => ReferenceEquals(candidate, matchedStationSession))) > 1);

                var inconsistent = matchedStationSession is not null && !ambiguous &&
                    new[] { "EVSEId", "chargingStationId", "electricVehicleId" }.Any(field =>
                        vehicleSession[field] is not null && matchedStationSession[field] is not null &&
                        !EVJSON.StrictEquals(vehicleSession[field], matchedStationSession[field]));

                if (matchedStationSession is null || ambiguous || inconsistent)
                {

                    var unmatched = documentStatus.Worst(ElementAtOrNull(vehicle.Sessions, index)?.Verification?.Status ?? EVVerificationStatus.Unsigned)
                                                  .Worst(inconsistent ? EVVerificationStatus.Invalid : EVVerificationStatus.Warning);
                    overallStatus = overallStatus.Worst(unmatched);

                    sessionFindings.Add(inconsistent
                        ? EVFinding.Error("DUAL_CTR_SESSION_IDENTITY_CONFLICT", "Station, EVSE or vehicle identities disagree.")
                        : EVFinding.Warning(ambiguous ? "DUAL_CTR_SESSION_AMBIGUOUS" : "DUAL_CTR_SESSION_MISSING_IN_STATION_CTR",
                                                          $"Vehicle session '{EVJSON.JSString(vehicleSession["@id"])}' has no unique station counterpart."));

                    sessionComparisons.Add(new DualCTRSessionComparison(
                                               vehicleSession["@id"],
                                               false,
                                               unmatched,
                                               omittedConfirmationIds,
                                               omittedRejectionIds,
                                               conflictingStationReadings,
                                               sessionFindings
                                           ));

                    continue;

                }

                assigned.Add(matchedStationSession);

                var confirmationConflicts  = new List<DualCTRConfirmationConflict>();
                var stationIndex           = mergedSessionArray.IndexOf(matchedStationSession);
                var status                 = EVVerificationStatusExtensions.Worst(
                                                 ElementAtOrNull(vehicle.Sessions, index)?.       Verification?.Status ?? EVVerificationStatus.Unsigned,
                                                 ElementAtOrNull(station.Sessions, stationIndex)?.Verification?.Status ?? EVVerificationStatus.Unsigned
                                             );
                status = status.Worst(documentStatus);
                var stationOriginal        = (StationCTR["chargingSessions"] as JArray)?.ElementAtOrDefault(stationIndex) as JObject;
                var vehicleResults         = ElementAtOrNull(vehicle.Sessions, index)?.Verification?.EVConfirmationResults;

                #region Find omitted confirmations, especially omitted rejections!

                var stationConfirmIds      = EVJSON.Objects(matchedStationSession["evConfirmations"]).Select(confirmation => confirmation["@id"]).ToArray();
                var vehicleConfirmations   = EVJSON.Objects(vehicleSession["evConfirmations"]).ToArray();

                for (var receiptIndex = 0; receiptIndex < vehicleConfirmations.Length; receiptIndex++)
                {

                    var evConfirm = vehicleConfirmations[receiptIndex];
                    var id        = EVJSON.JSString(evConfirm["@id"]);

                    if (!stationConfirmIds.Any(stationId => EVJSON.StrictEquals(stationId, evConfirm["@id"])))
                    {

                        omittedConfirmationIds.Add(evConfirm["@id"]);

                        if (EVJSON.Str(evConfirm["decision"]) == "rejected")
                        {

                            omittedRejectionIds.Add(evConfirm["@id"]);

                            var signed      = ElementAtOrNull(vehicleResults, receiptIndex)?.SignatureVerification;
                            var authorized  = signed?.Status == DocumentSignaturesStatus.AllValid &&
                                              signed.Assessments.Any(assessment => assessment.Authorization == EVSignatureAuthorization.Authorized);
                            var details     = $"Vehicle CTR contains a 'rejected' confirmation ('{id}', errorCode='{(EVJSON.IsNullish(evConfirm["errorCode"]) ? "" : EVJSON.JSString(evConfirm["errorCode"]))}') that is absent from the station CTR.";

                            sessionFindings.Add(authorized
                                                    ? EVFinding.Error  ("DUAL_CTR_OMITTED_REJECTION",         details)
                                                    : EVFinding.Warning("DUAL_CTR_OMITTED_REJECTION_UNPROVEN", details));

                        }
                        else
                        {

                            overallStatus = overallStatus.Worst(EVVerificationStatus.Warning);

                            sessionFindings.Add(EVFinding.Warning("DUAL_CTR_OMITTED_CONFIRMATION",
                                                                  $"Vehicle confirmation '{id}' ({EVJSON.JSString(evConfirm["decision"])}) is absent from the station CTR."));

                        }

                    }

                    if (stationOriginal?["measurements"] is JArray { Count: > 0 })
                    {

                        var reference = EVConfirmationVerification.VerifyEVConfirmations([ evConfirm ], stationOriginal, StationCTR, PublicKeys)[0];

                        if (reference.StationReadingMatched == false)
                        {
                            conflictingStationReadings.Add((evConfirm["stationReadingRef"] as JObject)?["energyMeterId"]);
                            sessionFindings.Add(EVFinding.Error("DUAL_CTR_STATION_READING_CONFLICT",
                                                                $"Station evidence contradicts confirmation '{id}'."));
                        }

                    }

                }

                #endregion

                #region Merge the EV evidence into the matched session, leaving the station evidence untouched

                if (matchedStationSession.Property("electricVehicleId") is null && vehicleSession.Property("electricVehicleId") is JProperty electricVehicleId)
                    matchedStationSession["electricVehicleId"] = electricVehicleId.Value.DeepClone();

                MergeById(matchedStationSession, vehicleSession, "clockComparisons",
                          (existing, series) => EVJSON.StrictEquals(existing["@id"], series["@id"]));

                MergeById(matchedStationSession, vehicleSession, "evMeasurements",
                          (existing, series) => EVJSON.StrictEquals(existing["energyMeterId"], series["energyMeterId"]) &&
                                                EVJSON.StrictEquals(existing["name"],          series["name"]));

                if (vehicleSession["evConfirmations"] is JArray { Count: > 0 } vehicleConfirmationArray)
                {

                    if (EVJSON.IsNullish(matchedStationSession["evConfirmations"]))
                        matchedStationSession["evConfirmations"] = new JArray();

                    var stationConfirmations  = matchedStationSession["evConfirmations"] as JArray ?? [];
                    var vehicleConfirmIds     = new List<JToken?>();

                    foreach (var confirmation in vehicleConfirmationArray)
                        if (!vehicleConfirmIds.Any(known => EVJSON.StrictEquals(known, confirmation["@id"])))
                            vehicleConfirmIds.Add(confirmation["@id"]);

                    static String Digest(JObject Confirmation)
                        => DocumentSignatures.ComputeCanonicalObjectHash(Confirmation, [ "stationCountersignatures", "verificationResult" ]);

                    foreach (var confirmationId in vehicleConfirmIds)
                    {

                        var fromVehicle = vehicleConfirmationArray.OfType<JObject>().Where(confirmation => EVJSON.StrictEquals(confirmation["@id"], confirmationId)).ToArray();
                        var fromStation = stationConfirmations.    OfType<JObject>().Where(confirmation => EVJSON.StrictEquals(confirmation["@id"], confirmationId)).ToArray();
                        var v           = fromVehicle.FirstOrDefault();
                        var st          = fromStation.FirstOrDefault();

                        if (v is null)
                            continue;

                        if (fromVehicle.Length > 1 || fromStation.Length > 1 || (st is not null && Digest(v) != Digest(st)))
                        {
                            confirmationConflicts.Add(new DualCTRConfirmationConflict(confirmationId, fromStation, fromVehicle));
                            sessionFindings.Add(EVFinding.Error("DUAL_CTR_CONFIRMATION_CONFLICT",
                                                                $"Conflicting or duplicated confirmation '{EVJSON.JSString(confirmationId)}'."));
                        }

                        else if (st is null)
                            stationConfirmations.Add(CopyFrom(v));

                        else if (v["stationCountersignatures"] is JArray { Count: > 0 } countersignatures)
                        {

                            if (EVJSON.IsNullish(st["stationCountersignatures"]))
                                st["stationCountersignatures"] = new JArray();

                            if (st["stationCountersignatures"] is JArray stationCountersignatures)
                                foreach (var signature in countersignatures)
                                {
                                    var hash = DocumentSignatures.ComputeCanonicalObjectHash(signature as JObject ?? [], []);
                                    if (!stationCountersignatures.Any(other => DocumentSignatures.ComputeCanonicalObjectHash(other as JObject ?? [], []) == hash))
                                        stationCountersignatures.Add(CopyFrom(signature));
                                }

                        }

                    }

                }

                MergeById(matchedStationSession, vehicleSession, "scheduledReadingRequests",
                          (existing, request) => EVJSON.StrictEquals(existing["@id"], request["@id"]));

                MergeById(matchedStationSession, vehicleSession, "legallyRelevantLogMessages",
                          (existing, message) => message["@id"] is JValue { Type: JTokenType.String } &&
                                                 EVJSON.StrictEquals(existing["@id"], message["@id"]));

                if (matchedStationSession.Property("evReconciliation") is null && vehicleSession.Property("evReconciliation") is JProperty evReconciliation)
                    matchedStationSession["evReconciliation"] = evReconciliation.Value.DeepClone();

                #endregion

                var verifiedEV = EVMeasurementVerification.VerifySessionEVData(matchedStationSession, merged, PublicKeys);

                if (verifiedEV is not null)
                {
                    EVSessionPublication.Publish(matchedStationSession, verifiedEV);
                    status = status.Worst(verifiedEV.Status);
                }

                foreach (var finding in sessionFindings)
                    status = status.Worst(finding.Severity == EVFindingSeverity.Error ? EVVerificationStatus.Invalid : EVVerificationStatus.Warning);

                overallStatus = overallStatus.Worst(status);

                sessionComparisons.Add(new DualCTRSessionComparison(
                                           matchedStationSession["@id"],
                                           true,
                                           status,
                                           omittedConfirmationIds,
                                           omittedRejectionIds,
                                           conflictingStationReadings,
                                           sessionFindings,
                                           confirmationConflicts
                                       ));

            }

            foreach (var session in mergedSessions)
            {

                if (assigned.Contains(session))
                    continue;

                topFindings.Add(EVFinding.Warning("DUAL_CTR_SESSION_MISSING_IN_VEHICLE_CTR",
                                                  $"Station session '{EVJSON.JSString(session["@id"])}' has no unique vehicle counterpart."));

                overallStatus = overallStatus.Worst(EVVerificationStatus.Warning);

            }

            if (vehicles.Length == 0 && mergedSessions.Length == 0)
                overallStatus = overallStatus.Worst(EVVerificationStatus.Warning);

            return new DualCTRMergeResult(
                       overallStatus,
                       merged,
                       station,
                       vehicle,
                       sessionComparisons,
                       topFindings
                   );

        }

        #endregion


        #region (private) FindMatchingSessions(VehicleSession, StationSessions)

        private static JObject[] FindMatchingSessions(JObject                 VehicleSession,
                                                      IReadOnlyList<JObject>  StationSessions)
        {

            // 1. The very same "@id"
            var byId = StationSessions.Where(session => EVJSON.Str(VehicleSession["@id"]) != "" &&
                                                        EVJSON.StrictEquals(session["@id"], VehicleSession["@id"])).
                                       ToArray();

            if (byId.Length > 0)
                return byId;

            // 2. Otherwise the same EVSE and overlapping intervals
            if (VehicleSession["EVSEId"] is null)
                return [];

            var vBegin = TimeOf(VehicleSession, "begin");
            var vEnd   = TimeOf(VehicleSession, "end");

            return [.. StationSessions.Where(session => {

                if (!EVJSON.StrictEquals(session["EVSEId"], VehicleSession["EVSEId"]))
                    return false;

                var sBegin = TimeOf(session, "begin");
                var sEnd   = TimeOf(session, "end");

                return vBegin.HasValue && sBegin.HasValue && vEnd.HasValue && sEnd.HasValue &&
                       sBegin <= sEnd && vBegin <= vEnd && sBegin <= vEnd && vBegin <= sEnd;

            })];

        }

        #endregion

        #region (private) TimeOf(Session, Property)

        private static Int64? TimeOf(JObject Session, String Property)

            => Session[Property] is JToken timestamp
                   ? EVJSON.ParseTimestampMs(EVJSON.JSString(timestamp))
                   : null;

        #endregion

        #region (private) MergeById(Target, Source, Property, Exists)

        /// <summary>
        /// Append a copy of every entry of Source[Property] the target does not
        /// already carry.
        /// </summary>
        private static void MergeById(JObject                         Target,
                                      JObject                         Source,
                                      String                          Property,
                                      Func<JObject, JObject, Boolean> Exists)
        {

            if (Source[Property] is not JArray { Count: > 0 } entries)
                return;

            if (EVJSON.IsNullish(Target[Property]))
                Target[Property] = new JArray();

            if (Target[Property] is not JArray targetEntries)
                return;

            foreach (var entry in entries)
                if (!targetEntries.Any(existing => Exists(existing as JObject ?? [], entry as JObject ?? [])))
                    targetEntries.Add(CopyFrom(entry));

        }

        #endregion

        #region (private) ElementAtOrNull(Items, Index)

        private static T? ElementAtOrNull<T>(IReadOnlyList<T>? Items, Int32 Index) where T : class

            => Items is not null && Index >= 0 && Index < Items.Count ? Items[Index] : null;

        #endregion

    }

}
