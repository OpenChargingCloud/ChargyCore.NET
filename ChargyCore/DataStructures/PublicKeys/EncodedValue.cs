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
    /// A value that may be given either as a bare string or as an object carrying
    /// its format and encoding alongside the value.
    /// </summary>
    /// <param name="Value">The value itself.</param>
    /// <param name="Format">An optional format, e.g. "DER".</param>
    /// <param name="Encoding">An optional encoding, e.g. "hex".</param>
    public class EncodedValue(String   Value,
                              String?  Format    = null,
                              String?  Encoding  = null)
    {

        #region Properties

        /// <summary>
        /// The value itself.
        /// </summary>
        public String   Value       { get; } = Value;

        /// <summary>
        /// An optional format, e.g. "DER".
        /// </summary>
        public String?  Format      { get; } = Format;

        /// <summary>
        /// An optional encoding, e.g. "hex".
        /// </summary>
        public String?  Encoding    { get; } = Encoding;

        #endregion


        #region (static) TryParse(JSON, out EncodedValue)

        /// <summary>
        /// Try to parse the given JSON as an encoded value.
        /// </summary>
        /// <param name="JSON">A JSON representation of an encoded value.</param>
        /// <param name="EncodedValue">The parsed encoded value.</param>
        public static Boolean TryParse(JToken? JSON, out EncodedValue? EncodedValue)
        {

            EncodedValue = null;

            if (JSON is null)
                return false;

            if (JSON.Type == JTokenType.String)
            {
                EncodedValue = new EncodedValue(JSON.Value<String>()!);
                return true;
            }

            if (JSON is JObject json &&
                json["value"]?.Value<String>() is String value)
            {

                EncodedValue = new EncodedValue(
                                   value,
                                   json["format"]?.  Value<String>(),
                                   json["encoding"]?.Value<String>()
                               );

                return true;

            }

            return false;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this encoded value: a bare string when
        /// neither format nor encoding is known, an object otherwise.
        /// </summary>
        public JToken ToJSON()
        {

            if (Format is null && Encoding is null)
                return new JValue(Value);

            var json = new JObject();

            if (Format   is not null)
                json.Add(new JProperty("format",    Format));

            if (Encoding is not null)
                json.Add(new JProperty("encoding",  Encoding));

            json.Add(new JProperty("value", Value));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this encoded value.
        /// </summary>
        public override String ToString()

            => Value;

        #endregion


    }

}
