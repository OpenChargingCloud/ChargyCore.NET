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
    /// One value of a transport's custom HTTP headers: either the literal string
    /// to send, or a provider that computes the value per request — a one-time
    /// password, say, which would be stale the moment it was written into a
    /// document.
    ///
    /// The format defines the shape, not the providers: what "TOTP" means needs
    /// an external profile. A client that does not know a provider sends no header
    /// for it rather than the description of one.
    /// </summary>
    public sealed class CustomHeaderValue
    {

        #region Properties

        /// <summary>
        /// The literal value to send, or null for a provider.
        /// </summary>
        public String?   Literal          { get; }

        /// <summary>
        /// The name of the provider computing the value, or null for a literal.
        /// </summary>
        public String?   ValueProvider    { get; }

        /// <summary>
        /// The optional parameters of the provider.
        /// </summary>
        public JObject?  Parameters       { get; }

        /// <summary>
        /// Whether the value is computed per request rather than stated.
        /// </summary>
        public Boolean   IsProvider
            => ValueProvider is not null;

        #endregion

        #region Constructor(s)

        private CustomHeaderValue(String?   Literal,
                                  String?   ValueProvider,
                                  JObject?  Parameters)
        {
            this.Literal        = Literal;
            this.ValueProvider  = ValueProvider;
            this.Parameters     = Parameters;
        }

        /// <summary>
        /// A literal header value.
        /// </summary>
        /// <param name="Value">The value to send.</param>
        public static CustomHeaderValue FromLiteral(String Value)

            => new (Value, null, null);

        /// <summary>
        /// A header value computed per request.
        /// </summary>
        /// <param name="ValueProvider">The name of the provider.</param>
        /// <param name="Parameters">Its optional parameters.</param>
        public static CustomHeaderValue FromProvider(String    ValueProvider,
                                                     JObject?  Parameters = null)

            => new (null, ValueProvider, Parameters);

        #endregion


        #region (static) TryParse(JSON, out CustomHeaderValue)

        /// <summary>
        /// Try to parse the given JSON as a custom header value.
        /// </summary>
        /// <param name="JSON">A JSON representation of a custom header value.</param>
        /// <param name="CustomHeaderValue">The parsed custom header value.</param>
        public static Boolean TryParse(JToken? JSON, out CustomHeaderValue? CustomHeaderValue)
        {

            CustomHeaderValue = JSON switch {

                                    { Type: JTokenType.String }
                                        => FromLiteral(JSON.Value<String>()!),

                                    JObject provider when provider["valueProvider"]?.Type == JTokenType.String &&
                                                         (provider["parameters"] is null || provider["parameters"] is JObject)
                                        => FromProvider(provider["valueProvider"]!.Value<String>()!, provider["parameters"] as JObject),

                                    _   => null

                                };

            return CustomHeaderValue is not null;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this custom header value.
        /// </summary>
        public JToken ToJSON()
        {

            if (ValueProvider is null)
                return new JValue(Literal);

            var json = new JObject(
                           new JProperty("valueProvider",  ValueProvider)
                       );

            if (Parameters is not null)
                json.Add(new JProperty("parameters",  Parameters.DeepClone()));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this custom header value.
        /// </summary>
        public override String ToString()

            => Literal ?? $"<{ValueProvider}>";

        #endregion

    }

}
