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

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// Where an EV driver can look up this charging session and which transparency
    /// software can verify it.
    /// </summary>
    /// <param name="ChargingSessionURL">An optional URL of this charging session at the operator.</param>
    /// <param name="OfficialSoftware">The transparency software that is officially part of the charging station.</param>
    /// <param name="CompatibleSoftware">Other transparency software that can verify this record.</param>
    /// <param name="FreeText">An optional free text description.</param>
    public class TransparencyInfos(String?                             ChargingSessionURL  = null,
                                   IEnumerable<TransparencySoftware>?  OfficialSoftware    = null,
                                   IEnumerable<TransparencySoftware>?  CompatibleSoftware  = null,
                                   String?                             FreeText            = null)
    {

        #region Properties

        /// <summary>
        /// An optional URL of this charging session at the operator.
        /// </summary>
        public String?                               ChargingSessionURL    { get; } = ChargingSessionURL;

        /// <summary>
        /// The transparency software that is officially part of the charging station.
        /// </summary>
        public IReadOnlyList<TransparencySoftware>   OfficialSoftware      { get; } = OfficialSoftware?.  ToArray() ?? [];

        /// <summary>
        /// Other transparency software that can verify this record.
        /// </summary>
        public IReadOnlyList<TransparencySoftware>   CompatibleSoftware    { get; } = CompatibleSoftware?.ToArray() ?? [];

        /// <summary>
        /// An optional free text description.
        /// </summary>
        public String?                               FreeText              { get; } = FreeText;

        #endregion


        #region (static) TryParse(JSON, out TransparencyInfos)

        /// <summary>
        /// Try to parse the given JSON as transparency information.
        /// </summary>
        /// <param name="JSON">A JSON representation of transparency information.</param>
        /// <param name="TransparencyInfos">The parsed transparency information.</param>
        public static Boolean TryParse(JObject JSON, out TransparencyInfos? TransparencyInfos)
        {

            TransparencyInfos = new TransparencyInfos(
                                    JSON["chargingSessionURL"]?.Value<String>(),
                                    TransparencySoftwareList.Parse(JSON["officialSoftware"]),
                                    TransparencySoftwareList.Parse(JSON["compatibleSoftware"]),
                                    JSON["freeText"]?.          Value<String>()
                                );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this transparency information.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            if (ChargingSessionURL is not null)
                json.Add(new JProperty("chargingSessionURL",  ChargingSessionURL));

            if (OfficialSoftware.  Count > 0)
                json.Add(new JProperty("officialSoftware",    new JArray(OfficialSoftware.  Select(software => software.ToJSON()))));

            if (CompatibleSoftware.Count > 0)
                json.Add(new JProperty("compatibleSoftware",  new JArray(CompatibleSoftware.Select(software => software.ToJSON()))));

            if (FreeText           is not null)
                json.Add(new JProperty("freeText",            FreeText));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this transparency information.
        /// </summary>
        public override String ToString()

            => ChargingSessionURL ?? FreeText ?? "<no transparency infos>";

        #endregion


    }

}
