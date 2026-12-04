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
    /// One verified CP_STATE_CHANGED Control Pilot event.
    /// </summary>
    /// <param name="IssuerRole">"electricVehicle", "chargingStation" or "unknown".</param>
    /// <param name="Timestamp">When it happened, as written.</param>
    /// <param name="SignatureVerification">The verification of its signatures.</param>
    /// <param name="EventId">The "@id" of the log message.</param>
    /// <param name="AlignedTimestamp">An EV event's timestamp on the station clock.</param>
    /// <param name="PeerClockId">The peer clock the aligned timestamp is on.</param>
    /// <param name="PreviousState">The previous Control Pilot state.</param>
    /// <param name="CurrentState">The new Control Pilot state.</param>
    /// <param name="Milestone">The milestone, e.g. "plugIn".</param>
    /// <param name="ClockId">The clock the event was timed with.</param>
    public sealed class CPStateEventRecord(String              IssuerRole,
                                           JToken?             Timestamp,
                                           EVSignaturesResult  SignatureVerification,
                                           String?             EventId           = null,
                                           String?             AlignedTimestamp  = null,
                                           JToken?             PeerClockId       = null,
                                           String?             PreviousState     = null,
                                           String?             CurrentState      = null,
                                           String?             Milestone         = null,
                                           String?             ClockId           = null)
    {

        #region Properties

        /// <summary>
        /// The "@id" of the log message.
        /// </summary>
        public String?             EventId                  { get; } = EventId;

        /// <summary>
        /// "electricVehicle", "chargingStation" or "unknown".
        /// </summary>
        public String              IssuerRole               { get; } = IssuerRole;

        /// <summary>
        /// When it happened, as written.
        /// </summary>
        public JToken?             Timestamp                { get; } = Timestamp;

        /// <summary>
        /// An EV event's timestamp on the station clock.
        /// </summary>
        public String?             AlignedTimestamp         { get; } = AlignedTimestamp;

        /// <summary>
        /// The peer clock the aligned timestamp is on.
        /// </summary>
        public JToken?             PeerClockId              { get; } = PeerClockId;

        /// <summary>
        /// The previous Control Pilot state.
        /// </summary>
        public String?             PreviousState            { get; } = PreviousState;

        /// <summary>
        /// The new Control Pilot state.
        /// </summary>
        public String?             CurrentState             { get; } = CurrentState;

        /// <summary>
        /// The milestone, e.g. "plugIn".
        /// </summary>
        public String?             Milestone                { get; } = Milestone;

        /// <summary>
        /// The clock the event was timed with.
        /// </summary>
        public String?             ClockId                  { get; } = ClockId;

        /// <summary>
        /// The verification of its signatures.
        /// </summary>
        public EVSignaturesResult  SignatureVerification    { get; } = SignatureVerification;

        #endregion

        #region ToJSON()

        /// <summary>
        /// The JSON representation upstream uses.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            if (EventId is not null)
                json.Add("eventId", EventId);

            json.Add("issuerRole", IssuerRole);
            EVJSON.AddDefined(json, "timestamp", Timestamp);

            if (AlignedTimestamp is not null)
            {
                json.Add("alignedTimestamp", AlignedTimestamp);
                EVJSON.AddDefined(json, "peerClockId", PeerClockId);
            }

            if (PreviousState is not null) json.Add("previousState", PreviousState);
            if (CurrentState  is not null) json.Add("currentState",  CurrentState);
            if (Milestone     is not null) json.Add("milestone",     Milestone);
            if (ClockId       is not null) json.Add("clockId",       ClockId);

            json.Add("signatureVerification", SignatureVerification.ToJSON());

            return json;

        }

        #endregion

    }

}
