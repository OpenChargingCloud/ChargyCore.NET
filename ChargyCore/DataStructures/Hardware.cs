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
    /// The hardware revision of a charging station or an energy meter.
    /// </summary>
    /// <param name="Revision">An optional hardware revision.</param>
    /// <param name="SerialNumber">An optional serial number.</param>
    /// <param name="URL">An optional URL with more information about the hardware.</param>
    /// <param name="Context">An optional JSON-LD context.</param>
    public class Hardware(String?               Revision      = null,
                          String?               SerialNumber  = null,
                          String?               URL           = null,
                          IEnumerable<String>?  Context       = null)
    {

        #region Properties

        /// <summary>
        /// An optional hardware revision.
        /// </summary>
        public String?                Revision         { get; } = Revision;

        /// <summary>
        /// An optional serial number.
        /// </summary>
        public String?                SerialNumber     { get; } = SerialNumber;

        /// <summary>
        /// An optional URL with more information about the hardware.
        /// </summary>
        public String?                URL              { get; } = URL;

        /// <summary>
        /// An optional JSON-LD context.
        /// </summary>
        public IReadOnlyList<String>  JSONLDContext    { get; } = Context?.ToArray() ?? [];

        #endregion


        #region (static) TryParse(JSON, out Hardware)

        /// <summary>
        /// Try to parse the given JSON as hardware information.
        /// </summary>
        /// <param name="JSON">A JSON representation of hardware information.</param>
        /// <param name="Hardware">The parsed hardware information.</param>
        public static Boolean TryParse(JObject JSON, out Hardware? Hardware)
        {

            Hardware = new Hardware(
                           JSON["revision"]?.    Value<String>(),
                           JSON["serialNumber"]?.Value<String>(),
                           JSON["url"]?.         Value<String>(),
                           PublicKey.ParseContext(JSON["@context"])
                       );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this hardware information.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            if (JSONLDContext.Count == 1)
                json.Add(new JProperty("@context",      JSONLDContext[0]));

            else if (JSONLDContext.Count > 1)
                json.Add(new JProperty("@context",      new JArray(JSONLDContext)));

            if (Revision     is not null)
                json.Add(new JProperty("revision",      Revision));

            if (SerialNumber is not null)
                json.Add(new JProperty("serialNumber",  SerialNumber));

            if (URL          is not null)
                json.Add(new JProperty("url",           URL));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this hardware information.
        /// </summary>
        public override String ToString()

            => Revision ?? SerialNumber ?? "<unknown hardware>";

        #endregion


    }

}
