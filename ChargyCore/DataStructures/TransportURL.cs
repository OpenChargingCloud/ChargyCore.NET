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
    /// One endpoint of a live link transport, with its load balancing weights.
    /// </summary>
    /// <param name="URL">The URL of the endpoint.</param>
    /// <param name="Priority">An optional priority; lower values are preferred.</param>
    /// <param name="Weight">An optional weight among endpoints of the same priority.</param>
    public class TransportURL(String   URL,
                              Int32?   Priority  = null,
                              Int32?   Weight    = null)
    {

        #region Properties

        /// <summary>
        /// The URL of the endpoint.
        /// </summary>
        public String  URL         { get; } = URL;

        /// <summary>
        /// An optional priority; lower values are preferred.
        /// </summary>
        public Int32?  Priority    { get; } = Priority;

        /// <summary>
        /// An optional weight among endpoints of the same priority.
        /// </summary>
        public Int32?  Weight      { get; } = Weight;

        #endregion


        #region (static) TryParse(JSON, out TransportURL)

        /// <summary>
        /// Try to parse the given JSON as a transport endpoint, accepting both a
        /// bare URL string and an object with priority and weight.
        /// </summary>
        /// <param name="JSON">A JSON representation of a transport endpoint.</param>
        /// <param name="TransportURL">The parsed transport endpoint.</param>
        public static Boolean TryParse(JToken? JSON, out TransportURL? TransportURL)
        {

            TransportURL = null;

            if (JSON is null)
                return false;

            if (JSON.Type == JTokenType.String)
            {

                var url = JSON.Value<String>()!;

                if (String.IsNullOrWhiteSpace(url))
                    return false;

                TransportURL = new TransportURL(url);
                return true;

            }

            if (JSON is JObject json &&
                json["url"]?.Type == JTokenType.String &&
                IsOptionalNumber(json["priority"])     &&
                IsOptionalNumber(json["weight"]))
            {

                TransportURL = new TransportURL(
                                   json["url"]!.Value<String>()!,
                                   json["priority"] is JValue priority ? (Int32) Math.Round(priority.Value<Double>()) : null,
                                   json["weight"]   is JValue weight   ? (Int32) Math.Round(weight.  Value<Double>()) : null
                               );

                return true;

            }

            return false;

        }

        #endregion

        #region (private, static) IsOptionalNumber(JSON)

        /// <summary>
        /// Whether the given property is absent or a number.
        /// </summary>
        /// <param name="JSON">A property value, if there is one.</param>
        private static Boolean IsOptionalNumber(JToken? JSON)

            => JSON is null ||
               JSON.Type is JTokenType.Integer or JTokenType.Float;

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this transport endpoint.
        /// </summary>
        public JToken ToJSON()
        {

            if (!Priority.HasValue && !Weight.HasValue)
                return new JValue(URL);

            var json = new JObject(
                           new JProperty("url", URL)
                       );

            if (Priority.HasValue)
                json.Add(new JProperty("priority",  Priority.Value));

            if (Weight.  HasValue)
                json.Add(new JProperty("weight",    Weight.  Value));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this transport endpoint.
        /// </summary>
        public override String ToString()

            => URL;

        #endregion


    }

}
