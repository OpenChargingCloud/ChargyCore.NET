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
    /// The verification of one scheduled reading request.
    /// </summary>
    /// <param name="RequestId">The "@id" of the request, as written.</param>
    /// <param name="Index">The position of the request.</param>
    /// <param name="Reason">Why the reading was scheduled, as written.</param>
    /// <param name="TargetTimestamp">When the reading was due, as written.</param>
    /// <param name="Status">The verdict.</param>
    /// <param name="StationFulfilled">Whether the station took the reading in time.</param>
    /// <param name="EVFulfilled">Whether the EV took the reading in time.</param>
    /// <param name="MissedLogEventFound">Whether a SCHEDULED_READING_MISSED log event documents a miss.</param>
    /// <param name="SignatureVerification">The verification of its signatures.</param>
    /// <param name="Findings">What was found.</param>
    /// <param name="TriggerCode">The trigger code, as written.</param>
    /// <param name="MaxTimeDeviation">The allowed deviation, normalized to milliseconds.</param>
    /// <param name="StationObservedDeviation">How far the station reading was off.</param>
    /// <param name="EVObservedDeviation">How far the EV reading was off.</param>
    public sealed class ScheduledReadingVerificationResult(JToken?                 RequestId,
                                                           Int32                   Index,
                                                           JToken?                 Reason,
                                                           JToken?                 TargetTimestamp,
                                                           EVVerificationStatus    Status,
                                                           Boolean                 StationFulfilled,
                                                           Boolean                 EVFulfilled,
                                                           Boolean                 MissedLogEventFound,
                                                           EVSignaturesResult      SignatureVerification,
                                                           IEnumerable<EVFinding>  Findings,
                                                           JToken?                 TriggerCode                = null,
                                                           String?                 MaxTimeDeviation           = null,
                                                           String?                 StationObservedDeviation   = null,
                                                           String?                 EVObservedDeviation        = null)
    {

        #region Properties

        /// <summary>
        /// The "@id" of the request, as written.
        /// </summary>
        public JToken?                   RequestId                   { get; } = RequestId;

        /// <summary>
        /// The position of the request.
        /// </summary>
        public Int32                     Index                       { get; } = Index;

        /// <summary>
        /// Why the reading was scheduled, as written.
        /// </summary>
        public JToken?                   Reason                      { get; } = Reason;

        /// <summary>
        /// The trigger code, as written.
        /// </summary>
        public JToken?                   TriggerCode                 { get; } = TriggerCode;

        /// <summary>
        /// When the reading was due, as written.
        /// </summary>
        public JToken?                   TargetTimestamp             { get; } = TargetTimestamp;

        /// <summary>
        /// The allowed deviation, normalized to milliseconds.
        /// </summary>
        public String?                   MaxTimeDeviation            { get; } = MaxTimeDeviation;

        /// <summary>
        /// The verdict.
        /// </summary>
        public EVVerificationStatus      Status                      { get; } = Status;

        /// <summary>
        /// Whether the station took the reading in time.
        /// </summary>
        public Boolean                   StationFulfilled            { get; } = StationFulfilled;

        /// <summary>
        /// Whether the EV took the reading in time.
        /// </summary>
        public Boolean                   EVFulfilled                 { get; } = EVFulfilled;

        /// <summary>
        /// How far the station reading was off.
        /// </summary>
        public String?                   StationObservedDeviation    { get; } = StationObservedDeviation;

        /// <summary>
        /// How far the EV reading was off.
        /// </summary>
        public String?                   EVObservedDeviation         { get; } = EVObservedDeviation;

        /// <summary>
        /// Whether a SCHEDULED_READING_MISSED log event documents a miss.
        /// </summary>
        public Boolean                   MissedLogEventFound         { get; } = MissedLogEventFound;

        /// <summary>
        /// The verification of its signatures.
        /// </summary>
        public EVSignaturesResult        SignatureVerification       { get; } = SignatureVerification;

        /// <summary>
        /// What was found.
        /// </summary>
        public IReadOnlyList<EVFinding>  Findings                    { get; } = [ .. Findings ];

        #endregion

        #region ToJSON()

        /// <summary>
        /// The JSON representation upstream uses.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            EVJSON.AddDefined(json, "requestId",        RequestId);
            json.Add("index", Index);
            EVJSON.AddDefined(json, "reason",           Reason);
            EVJSON.AddDefined(json, "triggerCode",      TriggerCode);
            EVJSON.AddDefined(json, "targetTimestamp",  TargetTimestamp);

            if (MaxTimeDeviation is not null)
                json.Add("maxTimeDeviation", MaxTimeDeviation);

            json.Add("status",            Status.AsText());
            json.Add("stationFulfilled",  StationFulfilled);
            json.Add("evFulfilled",       EVFulfilled);

            if (StationObservedDeviation is not null) json.Add("stationObservedDeviation", StationObservedDeviation);
            if (EVObservedDeviation      is not null) json.Add("evObservedDeviation",      EVObservedDeviation);

            json.Add("missedLogEventFound",    MissedLogEventFound);
            json.Add("signatureVerification", SignatureVerification.ToJSON());
            json.Add("findings",               new JArray(Findings.Select(finding => finding.ToJSON())));

            return json;

        }

        #endregion

    }

}
