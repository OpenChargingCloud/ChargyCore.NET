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
    /// A presentation summary of the CTR-EV verification of a charging session.
    /// </summary>
    /// <param name="Status">The overall verdict.</param>
    /// <param name="ClockSeriesCount">How many clock comparison series were verified.</param>
    /// <param name="EVSeriesCount">How many EV measurement series were verified.</param>
    /// <param name="ConfirmationsCount">How many EV confirmations were verified.</param>
    /// <param name="AcceptedConfirmations">How many of them accepted.</param>
    /// <param name="RejectedConfirmations">How many of them rejected.</param>
    /// <param name="AcknowledgedConfirmations">How many of them only acknowledged receipt.</param>
    /// <param name="ScheduledReadingsCount">How many scheduled reading requests were verified.</param>
    /// <param name="ControlPilotEventsCount">How many Control Pilot events were verified.</param>
    /// <param name="FindingCodes">Every distinct finding code, in the order first found.</param>
    /// <param name="ElectricVehicleId">The EV of the session, as written.</param>
    /// <param name="StationToMeterOffset">The offset between station controller and energy meter clock.</param>
    /// <param name="DCC">The summary of the calibration certificates.</param>
    public sealed class EVSessionDetailSummary(EVVerificationStatus  Status,
                                               Int32                 ClockSeriesCount,
                                               Int32                 EVSeriesCount,
                                               Int32                 ConfirmationsCount,
                                               Int32                 AcceptedConfirmations,
                                               Int32                 RejectedConfirmations,
                                               Int32                 AcknowledgedConfirmations,
                                               Int32                 ScheduledReadingsCount,
                                               Int32                 ControlPilotEventsCount,
                                               IEnumerable<String>   FindingCodes,
                                               JToken?               ElectricVehicleId      = null,
                                               String?               StationToMeterOffset   = null,
                                               JObject?              DCC                    = null)
    {

        #region Properties

        /// <summary>
        /// The overall verdict.
        /// </summary>
        public EVVerificationStatus   Status                       { get; } = Status;

        /// <summary>
        /// The EV of the session, as written.
        /// </summary>
        public JToken?                ElectricVehicleId            { get; } = ElectricVehicleId;

        /// <summary>
        /// How many clock comparison series were verified.
        /// </summary>
        public Int32                  ClockSeriesCount             { get; } = ClockSeriesCount;

        /// <summary>
        /// The offset between station controller and energy meter clock.
        /// </summary>
        public String?                StationToMeterOffset         { get; } = StationToMeterOffset;

        /// <summary>
        /// How many EV measurement series were verified.
        /// </summary>
        public Int32                  EVSeriesCount                { get; } = EVSeriesCount;

        /// <summary>
        /// How many EV confirmations were verified.
        /// </summary>
        public Int32                  ConfirmationsCount           { get; } = ConfirmationsCount;

        /// <summary>
        /// How many of them accepted.
        /// </summary>
        public Int32                  AcceptedConfirmations        { get; } = AcceptedConfirmations;

        /// <summary>
        /// How many of them rejected.
        /// </summary>
        public Int32                  RejectedConfirmations        { get; } = RejectedConfirmations;

        /// <summary>
        /// How many of them only acknowledged receipt.
        /// </summary>
        public Int32                  AcknowledgedConfirmations    { get; } = AcknowledgedConfirmations;

        /// <summary>
        /// How many scheduled reading requests were verified.
        /// </summary>
        public Int32                  ScheduledReadingsCount       { get; } = ScheduledReadingsCount;

        /// <summary>
        /// How many Control Pilot events were verified.
        /// </summary>
        public Int32                  ControlPilotEventsCount      { get; } = ControlPilotEventsCount;

        /// <summary>
        /// The summary of the calibration certificates.
        /// </summary>
        public JObject?               DCC                          { get; } = DCC;

        /// <summary>
        /// Every distinct finding code, in the order first found.
        /// </summary>
        public IReadOnlyList<String>  FindingCodes                 { get; } = [ .. FindingCodes ];

        #endregion

        #region ToJSON()

        /// <summary>
        /// The JSON representation upstream uses.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(new JProperty("status", Status.AsText()));

            EVJSON.AddDefined(json, "electricVehicleId", ElectricVehicleId);
            json.Add("clockSeriesCount", ClockSeriesCount);

            if (StationToMeterOffset is not null)
                json.Add("stationToMeterOffset", StationToMeterOffset);

            json.Add("evSeriesCount",              EVSeriesCount);
            json.Add("confirmationsCount",         ConfirmationsCount);
            json.Add("acceptedConfirmations",      AcceptedConfirmations);
            json.Add("rejectedConfirmations",      RejectedConfirmations);
            json.Add("acknowledgedConfirmations",  AcknowledgedConfirmations);
            json.Add("scheduledReadingsCount",     ScheduledReadingsCount);
            json.Add("controlPilotEventsCount",    ControlPilotEventsCount);
            if (DCC is not null)
                json.Add("dcc", DCC);

            json.Add("findingCodes",               new JArray(FindingCodes));

            return json;

        }

        #endregion

    }

}
