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
    /// The reconciliation of a station charge transparency record against a
    /// vehicle-exported one, and the record that merges both.
    /// </summary>
    /// <param name="Status">The overall verdict.</param>
    /// <param name="MergedCTR">The station record with the vehicle evidence merged in.</param>
    /// <param name="Station">The verification of the original station record.</param>
    /// <param name="Vehicle">The verification of the original vehicle record.</param>
    /// <param name="SessionComparisons">How each vehicle session compares to the station record.</param>
    /// <param name="Findings">What was found about the records as a whole.</param>
    public sealed class DualCTRMergeResult(EVVerificationStatus                   Status,
                                           JObject                                MergedCTR,
                                           DualCTROriginal                        Station,
                                           DualCTROriginal                        Vehicle,
                                           IEnumerable<DualCTRSessionComparison>  SessionComparisons,
                                           IEnumerable<EVFinding>                 Findings)
    {

        #region Properties

        /// <summary>
        /// The overall verdict.
        /// </summary>
        public EVVerificationStatus                     Status                { get; } = Status;

        /// <summary>
        /// The station record with the vehicle evidence merged in.
        /// </summary>
        public JObject                                  MergedCTR             { get; } = MergedCTR;

        /// <summary>
        /// The verification of the original station record.
        /// </summary>
        public DualCTROriginal                          Station               { get; } = Station;

        /// <summary>
        /// The verification of the original vehicle record.
        /// </summary>
        public DualCTROriginal                          Vehicle               { get; } = Vehicle;

        /// <summary>
        /// How each vehicle session compares to the station record.
        /// </summary>
        public IReadOnlyList<DualCTRSessionComparison>  SessionComparisons    { get; } = [ .. SessionComparisons ];

        /// <summary>
        /// What was found about the records as a whole.
        /// </summary>
        public IReadOnlyList<EVFinding>                 Findings              { get; } = [ .. Findings ];

        #endregion

        #region ToJSON()

        /// <summary>
        /// The JSON representation upstream uses.
        /// </summary>
        public JObject ToJSON()

            => new (
                   new JProperty("status",              Status.AsText()),
                   new JProperty("mergedCTR",           MergedCTR.DeepClone()),
                   new JProperty("originals",           new JObject(
                                                            new JProperty("station", Station.ToJSON()),
                                                            new JProperty("vehicle", Vehicle.ToJSON())
                                                        )),
                   new JProperty("sessionComparisons",  new JArray(SessionComparisons.Select(comparison => comparison.ToJSON()))),
                   new JProperty("findings",            new JArray(Findings.Select(finding => finding.ToJSON())))
               );

        #endregion

    }

}
