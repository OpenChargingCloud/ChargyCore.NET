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
    /// The charging product a charging session was booked under.
    /// </summary>
    /// <param name="Id">The identification of the charging product.</param>
    /// <param name="Context">An optional JSON-LD context.</param>
    public class ChargingProduct(String                Id,
                                 IEnumerable<String>?  Context = null)
    {

        #region Properties

        /// <summary>
        /// The identification of the charging product.
        /// </summary>
        public String                 Id               { get; } = Id;

        /// <summary>
        /// An optional JSON-LD context.
        /// </summary>
        public IReadOnlyList<String>  JSONLDContext    { get; } = Context?.ToArray() ?? [];

        #endregion


        #region (static) TryParse(JSON, out ChargingProduct)

        /// <summary>
        /// Try to parse the given JSON as a charging product.
        /// </summary>
        /// <param name="JSON">A JSON representation of a charging product.</param>
        /// <param name="ChargingProduct">The parsed charging product.</param>
        public static Boolean TryParse(JObject JSON, out ChargingProduct? ChargingProduct)
        {

            ChargingProduct = null;

            var id = JSON["@id"]?.Value<String>();

            if (String.IsNullOrWhiteSpace(id))
                return false;

            ChargingProduct = new ChargingProduct(
                                  id,
                                  PublicKey.ParseContext(JSON["@context"])
                              );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this charging product.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(
                           new JProperty("@id", Id)
                       );

            if (JSONLDContext.Count == 1)
                json.Add(new JProperty("@context",  JSONLDContext[0]));

            else if (JSONLDContext.Count > 1)
                json.Add(new JProperty("@context",  new JArray(JSONLDContext)));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this charging product.
        /// </summary>
        public override String ToString()

            => Id;

        #endregion


    }

}
