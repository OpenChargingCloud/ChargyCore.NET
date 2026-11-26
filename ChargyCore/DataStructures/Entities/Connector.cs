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
    /// A socket or a tethered cable of an EVSE.
    /// </summary>
    /// <param name="Id">An optional identification of the connector.</param>
    /// <param name="Type">An optional connector type, e.g. "IEC_62196_T2".</param>
    /// <param name="Cable">An optional charging cable.</param>
    public class Connector(String?  Id     = null,
                           String?  Type   = null,
                           Cable?   Cable  = null)
    {

        #region Properties

        /// <summary>
        /// An optional identification of the connector.
        /// </summary>
        public String?  Id       { get; } = Id;

        /// <summary>
        /// An optional connector type, e.g. "IEC_62196_T2".
        /// </summary>
        public String?  Type     { get; } = Type;

        /// <summary>
        /// An optional charging cable.
        /// </summary>
        public Cable?   Cable    { get; } = Cable;

        #endregion


        #region (static) TryParse(JSON, out Connector)

        /// <summary>
        /// Try to parse the given JSON as a connector.
        /// </summary>
        /// <param name="JSON">A JSON representation of a connector.</param>
        /// <param name="Connector">The parsed connector.</param>
        public static Boolean TryParse(JObject JSON, out Connector? Connector)
        {

            Cable? cable = null;

            if (JSON["cable"] is JObject cableJSON)
                chargy.Cable.TryParse(cableJSON, out cable);

            Connector = new Connector(
                            JSON["@id"]?. Value<String>(),
                            JSON["type"]?.Value<String>(),
                            cable
                        );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this connector.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            if (Id    is not null)
                json.Add(new JProperty("@id",    Id));

            if (Type  is not null)
                json.Add(new JProperty("type",   Type));

            if (Cable is not null)
                json.Add(new JProperty("cable",  Cable.ToJSON()));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this connector.
        /// </summary>
        public override String ToString()

            => Id ?? Type ?? "<unknown connector>";

        #endregion


    }

}
