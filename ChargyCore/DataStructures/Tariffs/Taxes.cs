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

using org.GraphDefined.Vanaheimr.Illias;

#endregion

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// A value added tax applied to a charging tariff.
    /// </summary>
    /// <param name="Id">The identification of the tax.</param>
    /// <param name="Percentage">The tax rate in percent.</param>
    /// <param name="Description">An optional multi-language description.</param>
    /// <param name="Context">An optional JSON-LD context.</param>
    public class Taxes(String                Id,
                       Decimal               Percentage,
                       I18NString?           Description  = null,
                       IEnumerable<String>?  Context      = null)
    {

        #region Properties

        /// <summary>
        /// The identification of the tax.
        /// </summary>
        public String                 Id               { get; } = Id;

        /// <summary>
        /// The tax rate in percent.
        /// </summary>
        public Decimal                Percentage       { get; } = Percentage;

        /// <summary>
        /// An optional multi-language description.
        /// </summary>
        public I18NString?            Description      { get; } = Description;

        /// <summary>
        /// An optional JSON-LD context.
        /// </summary>
        public IReadOnlyList<String>  JSONLDContext    { get; } = Context?.ToArray() ?? [];

        #endregion


        #region (static) TryParse(JSON, out Taxes)

        /// <summary>
        /// Try to parse the given JSON as a tax.
        /// </summary>
        /// <param name="JSON">A JSON representation of a tax.</param>
        /// <param name="Taxes">The parsed tax.</param>
        public static Boolean TryParse(JObject JSON, out Taxes? Taxes)
        {

            Taxes = null;

            var id = JSON["@id"]?.Value<String>();

            if (String.IsNullOrWhiteSpace(id))
                return false;

            Taxes = new Taxes(
                        id,
                        JSON["percentage"]?.AsDecimal() ?? 0,
                        JSON["description"] is JObject descriptionJSON
                            ? I18NString.Parse(descriptionJSON)
                            : null,
                        PublicKey.ParseContext(JSON["@context"])
                    );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this tax.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(
                           new JProperty("@id", Id)
                       );

            if (JSONLDContext.Count == 1)
                json.Add(new JProperty("@context",     JSONLDContext[0]));

            else if (JSONLDContext.Count > 1)
                json.Add(new JProperty("@context",     new JArray(JSONLDContext)));

            if (Description.IsNotNullOrEmpty())
                json.Add(new JProperty("description",  Description.ToJSON()));

            json.Add(new JProperty("percentage",       Percentage));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this tax.
        /// </summary>
        public override String ToString()

            => $"{Id}: {Percentage}%";

        #endregion


    }

}
