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
    /// The verification of the Control Pilot events of a charging session.
    /// </summary>
    /// <param name="Status">The verdict.</param>
    /// <param name="Events">Every CP_STATE_CHANGED event.</param>
    /// <param name="MilestoneComparisons">The station's and the EV's view of each milestone.</param>
    /// <param name="Findings">What was found.</param>
    public sealed class CPSessionEventsVerificationResult(EVVerificationStatus                Status,
                                                          IEnumerable<CPStateEventRecord>     Events,
                                                          IEnumerable<CPMilestoneComparison>  MilestoneComparisons,
                                                          IEnumerable<EVFinding>              Findings)
    {

        #region Properties

        /// <summary>
        /// The verdict.
        /// </summary>
        public EVVerificationStatus                  Status                  { get; } = Status;

        /// <summary>
        /// Every CP_STATE_CHANGED event.
        /// </summary>
        public IReadOnlyList<CPStateEventRecord>     Events                  { get; } = [ .. Events ];

        /// <summary>
        /// The station's and the EV's view of each milestone.
        /// </summary>
        public IReadOnlyList<CPMilestoneComparison>  MilestoneComparisons    { get; } = [ .. MilestoneComparisons ];

        /// <summary>
        /// What was found.
        /// </summary>
        public IReadOnlyList<EVFinding>              Findings                { get; } = [ .. Findings ];

        #endregion

        #region ToJSON()

        /// <summary>
        /// The JSON representation upstream uses.
        /// </summary>
        public JObject ToJSON()

            => new (
                   new JProperty("status",                Status.AsText()),
                   new JProperty("events",                new JArray(Events.              Select(item    => item.   ToJSON()))),
                   new JProperty("milestoneComparisons",  new JArray(MilestoneComparisons.Select(item    => item.   ToJSON()))),
                   new JProperty("findings",              new JArray(Findings.            Select(finding => finding.ToJSON())))
               );

        #endregion

    }

}
