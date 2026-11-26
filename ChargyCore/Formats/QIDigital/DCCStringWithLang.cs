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
    /// A piece of text in one language.
    /// </summary>
    public class DCCStringWithLang(String                Value,
                                  String?               Lang     = null,
                                  String?               Id       = null,
                                  IEnumerable<String>?  RefIds   = null,
                                  String?               RefType  = null)

        : ADCCElement(Id, RefIds, RefType)

    {

        /// <summary>
        /// The text.
        /// </summary>
        public String   Value    { get; } = Value;

        /// <summary>
        /// The ISO 639 language code of the text.
        /// </summary>
        public String?  Lang     { get; } = Lang;

        /// <summary>
        /// Read a piece of text out of its JSON.
        /// </summary>
        public static DCCStringWithLang Parse(JObject JSON)

            => new (
                   DCC.Text (JSON, "value") ?? "",
                   DCC.Text (JSON, "lang"),
                   DCC.Text (JSON, "id"),
                   DCC.Texts(JSON, "refId"),
                   DCC.Text (JSON, "refType")
               );

        /// <summary>
        /// Return a JSON representation of this text.
        /// </summary>
        public override JObject ToJSON()
        {

            var json = new JObject(new JProperty("value", Value));

            DCC.AddIfSet(json, "lang", Lang);

            return WithIdentification(json);

        }

    }

}
