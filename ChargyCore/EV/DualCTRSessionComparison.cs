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
    /// How a session of the vehicle charge transparency record compares to
    /// its counterpart in the station charge transparency record.
    /// </summary>
    /// <param name="SessionId">The "@id" of the session, as written.</param>
    /// <param name="MatchedInBoth">Whether a unique station counterpart was found.</param>
    /// <param name="Status">The verdict.</param>
    /// <param name="OmittedConfirmationIds">The vehicle confirmations the station record lacks.</param>
    /// <param name="OmittedRejectionIds">The vehicle rejections the station record lacks.</param>
    /// <param name="ConflictingStationReadings">The meters whose station readings contradict a vehicle confirmation.</param>
    /// <param name="Findings">What was found.</param>
    /// <param name="ConfirmationConflicts">The confirmations both records disagree about; null without a counterpart.</param>
    public sealed class DualCTRSessionComparison(JToken?                                    SessionId,
                                                 Boolean                                    MatchedInBoth,
                                                 EVVerificationStatus                       Status,
                                                 IEnumerable<JToken?>                       OmittedConfirmationIds,
                                                 IEnumerable<JToken?>                       OmittedRejectionIds,
                                                 IEnumerable<JToken?>                       ConflictingStationReadings,
                                                 IEnumerable<EVFinding>                     Findings,
                                                 IEnumerable<DualCTRConfirmationConflict>?  ConfirmationConflicts   = null)
    {

        #region Properties

        /// <summary>
        /// The "@id" of the session, as written.
        /// </summary>
        public JToken?                                     SessionId                     { get; } = SessionId;

        /// <summary>
        /// Whether a unique station counterpart was found.
        /// </summary>
        public Boolean                                     MatchedInBoth                 { get; } = MatchedInBoth;

        /// <summary>
        /// The verdict.
        /// </summary>
        public EVVerificationStatus                        Status                        { get; } = Status;

        /// <summary>
        /// The confirmations both records disagree about; null without a counterpart.
        /// </summary>
        public IReadOnlyList<DualCTRConfirmationConflict>? ConfirmationConflicts         { get; } = ConfirmationConflicts?.ToArray();

        /// <summary>
        /// The vehicle confirmations the station record lacks.
        /// </summary>
        public IReadOnlyList<JToken?>                      OmittedConfirmationIds        { get; } = [ .. OmittedConfirmationIds ];

        /// <summary>
        /// The vehicle rejections the station record lacks.
        /// </summary>
        public IReadOnlyList<JToken?>                      OmittedRejectionIds           { get; } = [ .. OmittedRejectionIds ];

        /// <summary>
        /// The meters whose station readings contradict a vehicle confirmation.
        /// </summary>
        public IReadOnlyList<JToken?>                      ConflictingStationReadings    { get; } = [ .. ConflictingStationReadings ];

        /// <summary>
        /// What was found.
        /// </summary>
        public IReadOnlyList<EVFinding>                    Findings                      { get; } = [ .. Findings ];

        #endregion

        #region ToJSON()

        /// <summary>
        /// The JSON representation upstream uses.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            EVJSON.AddDefined(json, "sessionId", SessionId);
            json.Add("matchedInBoth", MatchedInBoth);
            json.Add("status",        Status.AsText());

            if (ConfirmationConflicts is not null)
                json.Add("confirmationConflicts", new JArray(ConfirmationConflicts.Select(conflict => conflict.ToJSON())));

            json.Add("omittedConfirmationIds",     IdArray(OmittedConfirmationIds));
            json.Add("omittedRejectionIds",        IdArray(OmittedRejectionIds));
            json.Add("conflictingStationReadings", IdArray(ConflictingStationReadings));
            json.Add("findings",                   new JArray(Findings.Select(finding => finding.ToJSON())));

            return json;

        }

        // JSON.stringify() writes a missing array entry as null.
        private static JArray IdArray(IEnumerable<JToken?> Ids)

            => new (Ids.Select(id => id?.DeepClone() ?? JValue.CreateNull()));

        #endregion

    }

}
