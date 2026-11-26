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
    /// Free-form content: text, formulas and files together.
    /// </summary>
    public class RichContent(I18NString?                     Name     = null,
                             IEnumerable<DCCStringWithLang>? Content  = null,
                             IEnumerable<ByteData>?          Files    = null,
                             IEnumerable<Formula>?           Formulas = null,
                             String?                         Id       = null,
                             IEnumerable<String>?            RefIds   = null,
                             String?                         RefType  = null)

        : ADCCElement(Id, RefIds, RefType)

    {

        /// <summary>
        /// An optional name.
        /// </summary>
        public I18NString?                        Name        { get; } = Name;

        /// <summary>
        /// The text, in as many languages as the certificate offers.
        /// </summary>
        public IReadOnlyList<DCCStringWithLang>   Content     { get; } = Content?.ToArray()  ?? [];

        /// <summary>
        /// Attached files.
        /// </summary>
        public IReadOnlyList<ByteData>            Files       { get; } = Files?.ToArray()    ?? [];

        /// <summary>
        /// Attached formulas.
        /// </summary>
        public IReadOnlyList<Formula>             Formulas    { get; } = Formulas?.ToArray() ?? [];

        /// <summary>
        /// Read free-form content out of its JSON.
        /// </summary>
        public static RichContent Parse(JObject JSON)

            => new (
                   DCC.I18N (JSON, "name"),
                   DCC.Array(JSON, "content", DCCStringWithLang.Parse),
                   DCC.Array(JSON, "file",    ByteData.Parse),
                   DCC.Array(JSON, "formula", Formula.Parse),
                   DCC.Text (JSON, "id"),
                   DCC.Texts(JSON, "refId"),
                   DCC.Text (JSON, "refType")
               );

        /// <summary>
        /// Return a JSON representation of this content.
        /// </summary>
        public override JObject ToJSON()
        {

            var json = new JObject();

            DCC.AddIfSet(json, "name",     Name);
            DCC.AddIfSet(json, "content",  Content);
            DCC.AddIfSet(json, "file",     Files);
            DCC.AddIfSet(json, "formula",  Formulas);

            return WithIdentification(json);

        }

    }

}
