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
    /// The technical description of the connector a live link belongs to.
    ///
    /// Note: This is deliberately a different type from <see cref="Connector"/>:
    /// a live link describes the connector by its OCPI-style capabilities, not by
    /// the identification and cable data a charge transparency record carries.
    /// </summary>
    /// <param name="Standard">An optional connector standard, e.g. "IEC_62196_T2".</param>
    /// <param name="Format">An optional connector format, e.g. "SOCKET".</param>
    /// <param name="PowerType">An optional power type, e.g. "AC_3_PHASE".</param>
    /// <param name="MaxPower">An optional maximum power.</param>
    public class LiveLinkConnector(String?  Standard   = null,
                                   String?  Format     = null,
                                   String?  PowerType  = null,
                                   String?  MaxPower   = null)
    {

        #region Properties

        /// <summary>
        /// An optional connector standard, e.g. "IEC_62196_T2".
        /// </summary>
        public String?  Standard     { get; } = Standard;

        /// <summary>
        /// An optional connector format, e.g. "SOCKET".
        /// </summary>
        public String?  Format       { get; } = Format;

        /// <summary>
        /// An optional power type, e.g. "AC_3_PHASE".
        /// </summary>
        public String?  PowerType    { get; } = PowerType;

        /// <summary>
        /// An optional maximum power.
        /// </summary>
        public String?  MaxPower     { get; } = MaxPower;

        #endregion


        #region (static) TryParse(JSON, out LiveLinkConnector)

        /// <summary>
        /// Try to parse the given JSON as a live link connector.
        /// </summary>
        /// <param name="JSON">A JSON representation of a live link connector.</param>
        /// <param name="LiveLinkConnector">The parsed live link connector.</param>
        public static Boolean TryParse(JObject JSON, out LiveLinkConnector? LiveLinkConnector)
        {

            LiveLinkConnector = null;

            // Every field is a string or absent; anything else means the link was
            // not produced by a Chargy compatible station.
            foreach (var name in new[] { "standard", "format", "powerType", "maxPower" })
                if (JSON[name] is JToken token && token.Type != JTokenType.String)
                    return false;

            LiveLinkConnector = new LiveLinkConnector(
                                    JSON["standard"]?. Value<String>(),
                                    JSON["format"]?.   Value<String>(),
                                    JSON["powerType"]?.Value<String>(),
                                    JSON["maxPower"]?. Value<String>()
                                );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this live link connector.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            if (Standard  is not null)
                json.Add(new JProperty("standard",   Standard));

            if (Format    is not null)
                json.Add(new JProperty("format",     Format));

            if (PowerType is not null)
                json.Add(new JProperty("powerType",  PowerType));

            if (MaxPower  is not null)
                json.Add(new JProperty("maxPower",   MaxPower));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this live link connector.
        /// </summary>
        public override String ToString()

            => Standard ?? Format ?? "<unknown connector>";

        #endregion


    }

}
