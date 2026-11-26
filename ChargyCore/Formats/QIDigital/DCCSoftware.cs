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
    /// A piece of software, and which version of it was used.
    /// </summary>
    public class DCCSoftware(I18NString?   Name         = null,
                             String?       Release      = null,
                             String?       Type         = null,
                             RichContent?  Description  = null,
                             String?       Id           = null,
                             String?       RefType      = null)

        : ADCCElement(Id, null, RefType)

    {

        /// <summary>
        /// The name of the software.
        /// </summary>
        public I18NString?   Name           { get; } = Name;

        /// <summary>
        /// Its release.
        /// </summary>
        public String?       Release        { get; } = Release;

        /// <summary>
        /// What kind of software it is, e.g. "firmware".
        /// </summary>
        public String?       Type           { get; } = Type;

        /// <summary>
        /// An optional description.
        /// </summary>
        public RichContent?  Description    { get; } = Description;

        /// <summary>
        /// Read a software entry out of its JSON.
        /// </summary>
        public static DCCSoftware Parse(JObject JSON)

            => new (
                   DCC.I18N  (JSON, "name"),
                   DCC.Text  (JSON, "release"),
                   DCC.Text  (JSON, "type"),
                   DCC.Object(JSON, "description") is JObject description ? RichContent.Parse(description) : null,
                   DCC.Text  (JSON, "id"),
                   DCC.Text  (JSON, "refType")
               );

        /// <summary>
        /// Return a JSON representation of this software entry.
        /// </summary>
        public override JObject ToJSON()
        {

            var json = new JObject();

            DCC.AddIfSet(json, "name",         Name);
            DCC.AddIfSet(json, "release",      Release);
            DCC.AddIfSet(json, "type",         Type);
            DCC.AddIfSet(json, "description",  Description);

            return WithIdentification(json);

        }

    }

}
