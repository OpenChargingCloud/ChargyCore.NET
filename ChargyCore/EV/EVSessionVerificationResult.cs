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

#endregion

namespace cloud.charging.open.chargy.EV
{

    /// <summary>
    /// The verification of all CTR-EV evidence of one charging session,
    /// published as "evVerificationResult" on the session.
    /// </summary>
    /// <param name="Status">The overall verdict.</param>
    /// <param name="ClockComparisonResults">The verification of every clock comparison series.</param>
    /// <param name="EVMeasurementResults">The verification of every EV measurement series.</param>
    /// <param name="Findings">What was found about the session as a whole.</param>
    /// <param name="ElectricVehicleId">The EV of the session, as written.</param>
    /// <param name="VehicleResolved">Whether that EV was found uniquely.</param>
    /// <param name="StationToMeterOffset">The offset between station controller and energy meter clock.</param>
    /// <param name="EVConfirmationResults">The verification of every EV confirmation.</param>
    /// <param name="ScheduledReadingResults">The verification of every scheduled reading request.</param>
    /// <param name="ControlPilotResult">The verification of the Control Pilot events.</param>
    /// <param name="ReconciliationResult">The energy balance.</param>
    /// <param name="DCCVerification">The verification of the calibration certificates of the energy meters.</param>
    public sealed class EVSessionVerificationResult(EVVerificationStatus                                  Status,
                                                    IEnumerable<ClockComparisonSeriesVerificationResult>  ClockComparisonResults,
                                                    IEnumerable<EVMeasurementSeriesVerificationResult>    EVMeasurementResults,
                                                    IEnumerable<EVFinding>                                Findings,
                                                    JToken?                                               ElectricVehicleId         = null,
                                                    Boolean?                                              VehicleResolved           = null,
                                                    String?                                               StationToMeterOffset      = null,
                                                    IEnumerable<EVConfirmationVerificationResult>?        EVConfirmationResults     = null,
                                                    IEnumerable<ScheduledReadingVerificationResult>?      ScheduledReadingResults   = null,
                                                    CPSessionEventsVerificationResult?                    ControlPilotResult        = null,
                                                    EVReconciliationVerificationResult?                   ReconciliationResult      = null,
                                                    SessionDCCVerification?                               DCCVerification           = null)
    {

        #region Properties

        /// <summary>
        /// The overall verdict.
        /// </summary>
        public EVVerificationStatus                                   Status                     { get; } = Status;

        /// <summary>
        /// The EV of the session, as written.
        /// </summary>
        public JToken?                                                ElectricVehicleId          { get; } = ElectricVehicleId;

        /// <summary>
        /// Whether that EV was found uniquely.
        /// </summary>
        public Boolean?                                               VehicleResolved            { get; } = VehicleResolved;

        /// <summary>
        /// The verification of every clock comparison series.
        /// </summary>
        public IReadOnlyList<ClockComparisonSeriesVerificationResult> ClockComparisonResults     { get; } = [ .. ClockComparisonResults ];

        /// <summary>
        /// The offset between station controller and energy meter clock.
        /// </summary>
        public String?                                                StationToMeterOffset       { get; } = StationToMeterOffset;

        /// <summary>
        /// The verification of every EV measurement series.
        /// </summary>
        public IReadOnlyList<EVMeasurementSeriesVerificationResult>   EVMeasurementResults       { get; } = [ .. EVMeasurementResults ];

        /// <summary>
        /// The verification of every EV confirmation.
        /// </summary>
        public IReadOnlyList<EVConfirmationVerificationResult>?       EVConfirmationResults      { get; } = EVConfirmationResults?.ToArray();

        /// <summary>
        /// The verification of every scheduled reading request.
        /// </summary>
        public IReadOnlyList<ScheduledReadingVerificationResult>?     ScheduledReadingResults    { get; } = ScheduledReadingResults?.ToArray();

        /// <summary>
        /// The verification of the Control Pilot events.
        /// </summary>
        public CPSessionEventsVerificationResult?                     ControlPilotResult         { get; } = ControlPilotResult;

        /// <summary>
        /// The energy balance.
        /// </summary>
        public EVReconciliationVerificationResult?                    ReconciliationResult       { get; } = ReconciliationResult;

        /// <summary>
        /// The verification of the calibration certificates of the energy meters.
        /// </summary>
        public SessionDCCVerification?                                DCCVerification            { get; } = DCCVerification;

        /// <summary>
        /// What was found about the session as a whole.
        /// </summary>
        public IReadOnlyList<EVFinding>                               Findings                   { get; } = [ .. Findings ];

        #endregion

        #region ToJSON()

        /// <summary>
        /// The JSON representation upstream uses.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(new JProperty("status", Status.AsText()));

            EVJSON.AddDefined(json, "electricVehicleId", ElectricVehicleId);

            if (VehicleResolved.HasValue)
                json.Add("vehicleResolved", VehicleResolved.Value);

            json.Add("clockComparisonResults", new JArray(ClockComparisonResults.Select(result => result.ToJSON())));

            if (StationToMeterOffset is not null)
                json.Add("stationToMeterOffset", StationToMeterOffset);

            json.Add("evMeasurementResults", new JArray(EVMeasurementResults.Select(result => result.ToJSON())));

            if (EVConfirmationResults   is not null) json.Add("evConfirmationResults",   new JArray(EVConfirmationResults.  Select(result => result.ToJSON())));
            if (ScheduledReadingResults is not null) json.Add("scheduledReadingResults", new JArray(ScheduledReadingResults.Select(result => result.ToJSON())));
            if (ControlPilotResult      is not null) json.Add("controlPilotResult",      ControlPilotResult.  ToJSON());
            if (ReconciliationResult    is not null) json.Add("reconciliationResult",    ReconciliationResult.ToJSON());
            if (DCCVerification         is not null) json.Add("dccVerification",         DCCVerification.ToJSON());

            json.Add("findings", new JArray(Findings.Select(finding => finding.ToJSON())));

            return json;

        }

        #endregion

    }

}
