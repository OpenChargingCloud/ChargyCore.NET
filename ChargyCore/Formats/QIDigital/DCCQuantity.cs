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

namespace cloud.charging.open.chargy.Formats.QIDigital
{

    /// <summary>
    /// A quantity, whose numeric shape the DCC schema defers to the SI types.
    /// </summary>
    public class DCCQuantity(I18NString?           Name          = null,
                             RichContent?          Description   = null,
                             RichContent?          NoQuantity    = null,
                             IEnumerable<String>?  Chars         = null,
                             JToken?               Real          = null,
                             JToken?               Hybrid        = null,
                             JToken?               Complex       = null,
                             JToken?               Constant      = null,
                             JToken?               RealList      = null,
                             String?               Id            = null,
                             IEnumerable<String>?  RefIds        = null,
                             String?               RefType       = null)

        : ADCCElement(Id, RefIds, RefType)

    {

        /// <summary>
        /// An optional name.
        /// </summary>
        public I18NString?            Name          { get; } = Name;

        /// <summary>
        /// An optional description.
        /// </summary>
        public RichContent?           Description   { get; } = Description;

        /// <summary>
        /// What is reported when there is no quantity to report.
        /// </summary>
        public RichContent?           NoQuantity    { get; } = NoQuantity;

        /// <summary>
        /// A list of characters.
        /// </summary>
        public IReadOnlyList<String>  Chars         { get; } = Chars?.ToArray() ?? [];

        /// <summary>
        /// A real value, in the SI schema's own shape.
        /// </summary>
        public JToken?                Real          { get; } = Real;

        /// <summary>
        /// A hybrid value, in the SI schema's own shape.
        /// </summary>
        public JToken?                Hybrid        { get; } = Hybrid;

        /// <summary>
        /// A complex value, in the SI schema's own shape.
        /// </summary>
        public JToken?                Complex       { get; } = Complex;

        /// <summary>
        /// A constant, in the SI schema's own shape.
        /// </summary>
        public JToken?                Constant      { get; } = Constant;

        /// <summary>
        /// A list of real values, in the SI schema's own shape.
        /// </summary>
        public JToken?                RealList      { get; } = RealList;

        /// <summary>
        /// Read a quantity out of its JSON.
        /// </summary>
        public static DCCQuantity Parse(JObject JSON)

            => new (
                   DCC.I18N  (JSON, "name"),
                   DCC.Object(JSON, "description") is JObject description ? RichContent.Parse(description) : null,
                   DCC.Object(JSON, "noQuantity")  is JObject noQuantity  ? RichContent.Parse(noQuantity)  : null,
                   DCC.Texts (JSON, "charsXMLList"),
                   JSON["real"],
                   JSON["hybrid"],
                   JSON["complex"],
                   JSON["constant"],
                   JSON["realListXMLList"],
                   DCC.Text  (JSON, "id"),
                   DCC.Texts (JSON, "refId"),
                   DCC.Text  (JSON, "refType")
               );

        /// <summary>
        /// Return a JSON representation of this quantity.
        /// </summary>
        public override JObject ToJSON()
        {

            var json = new JObject();

            DCC.AddIfSet(json, "name",             Name);
            DCC.AddIfSet(json, "description",      Description);
            DCC.AddIfSet(json, "noQuantity",       NoQuantity);
            DCC.AddIfSet(json, "charsXMLList",     Chars);
            DCC.AddIfSet(json, "real",             Real);
            DCC.AddIfSet(json, "hybrid",           Hybrid);
            DCC.AddIfSet(json, "complex",          Complex);
            DCC.AddIfSet(json, "constant",         Constant);
            DCC.AddIfSet(json, "realListXMLList",  RealList);

            return WithIdentification(json);

        }

    }

}
