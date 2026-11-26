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
    /// How a measurement was made.
    /// </summary>
    public class UsedMethod(I18NString?           Name         = null,
                            RichContent?          Description  = null,
                            IEnumerable<String>?  Norms        = null,
                            IEnumerable<String>?  References   = null,
                            String?               Id           = null,
                            String?               RefType      = null)

        : ADCCElement(Id, null, RefType)

    {

        /// <summary>
        /// The name of the method.
        /// </summary>
        public I18NString?            Name           { get; } = Name;

        /// <summary>
        /// An optional description.
        /// </summary>
        public RichContent?           Description    { get; } = Description;

        /// <summary>
        /// The norms the method follows.
        /// </summary>
        public IReadOnlyList<String>  Norms          { get; } = Norms?.     ToArray() ?? [];

        /// <summary>
        /// References backing the method.
        /// </summary>
        public IReadOnlyList<String>  References     { get; } = References?.ToArray() ?? [];

        /// <summary>
        /// Read a method out of its JSON.
        /// </summary>
        public static UsedMethod Parse(JObject JSON)

            => new (
                   DCC.I18N  (JSON, "name"),
                   DCC.Object(JSON, "description") is JObject description ? RichContent.Parse(description) : null,
                   DCC.Texts (JSON, "norm"),
                   DCC.Texts (JSON, "reference"),
                   DCC.Text  (JSON, "id"),
                   DCC.Text  (JSON, "refType")
               );

        /// <summary>
        /// Return a JSON representation of this method.
        /// </summary>
        public override JObject ToJSON()
        {

            var json = new JObject();

            DCC.AddIfSet(json, "name",         Name);
            DCC.AddIfSet(json, "description",  Description);
            DCC.AddIfSet(json, "norm",         Norms);
            DCC.AddIfSet(json, "reference",    References);

            return WithIdentification(json);

        }

    }

}
