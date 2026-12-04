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
    /// The station's and the EV's view of one Control Pilot milestone.
    /// </summary>
    /// <param name="Milestone">The milestone, e.g. "plugIn".</param>
    /// <param name="StationTimestamp">When the station saw it.</param>
    /// <param name="EVTimestamp">When the EV saw it, on the EV clock.</param>
    /// <param name="EVAlignedTimestamp">When the EV saw it, on the station clock.</param>
    /// <param name="Difference">Station minus aligned EV time, e.g. "120 ms".</param>
    public sealed class CPMilestoneComparison(String   Milestone,
                                              JToken?  StationTimestamp     = null,
                                              JToken?  EVTimestamp          = null,
                                              String?  EVAlignedTimestamp   = null,
                                              String?  Difference           = null)
    {

        #region Properties

        /// <summary>
        /// The milestone, e.g. "plugIn".
        /// </summary>
        public String   Milestone             { get; } = Milestone;

        /// <summary>
        /// When the station saw it.
        /// </summary>
        public JToken?  StationTimestamp      { get; } = StationTimestamp;

        /// <summary>
        /// When the EV saw it, on the EV clock.
        /// </summary>
        public JToken?  EVTimestamp           { get; } = EVTimestamp;

        /// <summary>
        /// When the EV saw it, on the station clock.
        /// </summary>
        public String?  EVAlignedTimestamp    { get; } = EVAlignedTimestamp;

        /// <summary>
        /// Station minus aligned EV time, e.g. "120 ms".
        /// </summary>
        public String?  Difference            { get; } = Difference;

        #endregion

        #region ToJSON()

        /// <summary>
        /// The JSON representation upstream uses.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(new JProperty("milestone", Milestone));

            EVJSON.AddDefined(json, "stationTimestamp", StationTimestamp);
            EVJSON.AddDefined(json, "evTimestamp",      EVTimestamp);

            if (EVAlignedTimestamp is not null) json.Add("evAlignedTimestamp", EVAlignedTimestamp);
            if (Difference         is not null) json.Add("difference",         Difference);

            return json;

        }

        #endregion

    }

}
