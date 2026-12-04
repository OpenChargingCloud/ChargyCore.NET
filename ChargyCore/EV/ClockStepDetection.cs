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
    /// A discontinuous step of a clock between two clock comparison samples:
    /// the offset jumped further than the monotonic uptimes of both clocks explain.
    /// </summary>
    /// <param name="FromIndex">The index of the sample before the step.</param>
    /// <param name="ToIndex">The index of the sample after the step.</param>
    /// <param name="FromTimestamp">The timestamp of the sample before the step.</param>
    /// <param name="ToTimestamp">The timestamp of the sample after the step.</param>
    /// <param name="OffsetDelta">How far the offset moved, e.g. "1200 ms".</param>
    /// <param name="UptimeDiscrepancy">How much of that the uptimes do not explain, e.g. "1190 ms".</param>
    public sealed class ClockStepDetection(Int32   FromIndex,
                                           Int32   ToIndex,
                                           String  FromTimestamp,
                                           String  ToTimestamp,
                                           String  OffsetDelta,
                                           String  UptimeDiscrepancy)
    {

        #region Properties

        /// <summary>
        /// The index of the sample before the step.
        /// </summary>
        public Int32   FromIndex            { get; } = FromIndex;

        /// <summary>
        /// The index of the sample after the step.
        /// </summary>
        public Int32   ToIndex              { get; } = ToIndex;

        /// <summary>
        /// The timestamp of the sample before the step.
        /// </summary>
        public String  FromTimestamp        { get; } = FromTimestamp;

        /// <summary>
        /// The timestamp of the sample after the step.
        /// </summary>
        public String  ToTimestamp          { get; } = ToTimestamp;

        /// <summary>
        /// How far the offset moved, as Metrological Text.
        /// </summary>
        public String  OffsetDelta          { get; } = OffsetDelta;

        /// <summary>
        /// How much of that the uptimes do not explain, as Metrological Text.
        /// </summary>
        public String  UptimeDiscrepancy    { get; } = UptimeDiscrepancy;

        #endregion

        #region ToJSON()

        /// <summary>
        /// The JSON representation upstream uses.
        /// </summary>
        public JObject ToJSON()

            => new (
                   new JProperty("fromIndex",          FromIndex),
                   new JProperty("toIndex",            ToIndex),
                   new JProperty("fromTimestamp",      FromTimestamp),
                   new JProperty("toTimestamp",        ToTimestamp),
                   new JProperty("offsetDelta",        OffsetDelta),
                   new JProperty("uptimeDiscrepancy",  UptimeDiscrepancy)
               );

        #endregion

    }

}
