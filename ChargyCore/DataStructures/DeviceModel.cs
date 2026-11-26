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
    /// The model of a charging station or an energy meter.
    /// </summary>
    /// <param name="Name">An optional model name.</param>
    /// <param name="URL">An optional URL with more information about the model.</param>
    /// <param name="Context">An optional JSON-LD context.</param>
    public class DeviceModel(String?               Name     = null,
                             String?               URL      = null,
                             IEnumerable<String>?  Context  = null)
    {

        #region Properties

        /// <summary>
        /// An optional model name.
        /// </summary>
        public String?                Name             { get; } = Name;

        /// <summary>
        /// An optional URL with more information about the model.
        /// </summary>
        public String?                URL              { get; } = URL;

        /// <summary>
        /// An optional JSON-LD context.
        /// </summary>
        public IReadOnlyList<String>  JSONLDContext    { get; } = Context?.ToArray() ?? [];

        #endregion


        #region (static) TryParse(JSON, out DeviceModel)

        /// <summary>
        /// Try to parse the given JSON as a device model.
        /// </summary>
        /// <param name="JSON">A JSON representation of a device model.</param>
        /// <param name="DeviceModel">The parsed device model.</param>
        public static Boolean TryParse(JObject JSON, out DeviceModel? DeviceModel)
        {

            DeviceModel = new DeviceModel(
                              JSON["name"]?.Value<String>(),
                              JSON["url"]?. Value<String>(),
                              PublicKey.ParseContext(JSON["@context"])
                          );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this device model.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            if (JSONLDContext.Count == 1)
                json.Add(new JProperty("@context",  JSONLDContext[0]));

            else if (JSONLDContext.Count > 1)
                json.Add(new JProperty("@context",  new JArray(JSONLDContext)));

            if (Name is not null)
                json.Add(new JProperty("name",      Name));

            if (URL  is not null)
                json.Add(new JProperty("url",       URL));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this device model.
        /// </summary>
        public override String ToString()

            => Name ?? "<unknown model>";

        #endregion


    }

}
