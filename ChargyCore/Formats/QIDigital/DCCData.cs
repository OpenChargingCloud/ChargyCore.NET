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

namespace cloud.charging.open.chargy.Formats.QIDigital
{

    /// <summary>
    /// Everything a result may consist of.
    /// </summary>
    public class DCCData(IEnumerable<RichContent>?  Text        = null,
                         IEnumerable<Formula>?      Formulas    = null,
                         IEnumerable<ByteData>?     ByteData    = null,
                         IEnumerable<JToken>?       XML         = null,
                         IEnumerable<DCCQuantity>?  Quantities  = null,
                         IEnumerable<DCCList>?      Lists       = null,
                         String?                    Id          = null,
                         IEnumerable<String>?       RefIds      = null,
                         String?                    RefType     = null)

        : ADCCElement(Id, RefIds, RefType)

    {

        /// <summary>
        /// Free-form text.
        /// </summary>
        public IReadOnlyList<RichContent>  Text          { get; } = Text?.      ToArray() ?? [];

        /// <summary>
        /// Formulas.
        /// </summary>
        public IReadOnlyList<Formula>      Formulas      { get; } = Formulas?.  ToArray() ?? [];

        /// <summary>
        /// Attached files.
        /// </summary>
        public IReadOnlyList<ByteData>     ByteData      { get; } = ByteData?.  ToArray() ?? [];

        /// <summary>
        /// Embedded XML, whose shape the schema does not specify.
        /// </summary>
        public IReadOnlyList<JToken>       XML           { get; } = XML?.       ToArray() ?? [];

        /// <summary>
        /// Quantities.
        /// </summary>
        public IReadOnlyList<DCCQuantity>  Quantities    { get; } = Quantities?.ToArray() ?? [];

        /// <summary>
        /// Lists of quantities.
        /// </summary>
        public IReadOnlyList<DCCList>      Lists         { get; } = Lists?.     ToArray() ?? [];

        /// <summary>
        /// Read data out of its JSON.
        /// </summary>
        public static DCCData Parse(JObject JSON)

            => new (
                   DCC.Array(JSON, "text",     RichContent.Parse),
                   DCC.Array(JSON, "formula",  Formula.Parse),
                   DCC.Array(JSON, "byteData", QIDigital.ByteData.Parse),
                   JSON["xml"] is JArray xml ? xml.Cast<JToken>() : null,
                   DCC.Array(JSON, "quantity", DCCQuantity.Parse),
                   DCC.Array(JSON, "list",     DCCList.Parse),
                   DCC.Text (JSON, "id"),
                   DCC.Texts(JSON, "refId"),
                   DCC.Text (JSON, "refType")
               );

        /// <summary>
        /// Return a JSON representation of this data.
        /// </summary>
        public override JObject ToJSON()
        {

            var json = new JObject();

            DCC.AddIfSet(json, "text",      Text);
            DCC.AddIfSet(json, "formula",   Formulas);
            DCC.AddIfSet(json, "byteData",  ByteData);
            DCC.AddIfSet(json, "xml",       XML);
            DCC.AddIfSet(json, "quantity",  Quantities);
            DCC.AddIfSet(json, "list",      Lists);

            return WithIdentification(json);

        }

    }

}
