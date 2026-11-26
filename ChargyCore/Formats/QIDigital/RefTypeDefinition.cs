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
    /// What a reference type used in the certificate means.
    /// </summary>
    public class RefTypeDefinition(I18NString?   Name         = null,
                                   String?       Namespace    = null,
                                   String?       Link         = null,
                                   RichContent?  Description  = null,
                                   String?       Release      = null,
                                   String?       Value        = null,
                                   String?       Procedure    = null,
                                   String?       Id           = null,
                                   String?       RefType      = null)

        : ADCCElement(Id, null, RefType)

    {

        /// <summary>
        /// The name of the reference type.
        /// </summary>
        public I18NString?   Name           { get; } = Name;

        /// <summary>
        /// Its namespace.
        /// </summary>
        public String?       Namespace      { get; } = Namespace;

        /// <summary>
        /// Where it is defined.
        /// </summary>
        public String?       Link           { get; } = Link;

        /// <summary>
        /// An optional description.
        /// </summary>
        public RichContent?  Description    { get; } = Description;

        /// <summary>
        /// Its release.
        /// </summary>
        public String?       Release        { get; } = Release;

        /// <summary>
        /// Its value.
        /// </summary>
        public String?       Value          { get; } = Value;

        /// <summary>
        /// Its procedure.
        /// </summary>
        public String?       Procedure      { get; } = Procedure;

        /// <summary>
        /// Read a reference type definition out of its JSON.
        /// </summary>
        public static RefTypeDefinition Parse(JObject JSON)

            => new (
                   DCC.I18N  (JSON, "name"),
                   DCC.Text  (JSON, "namespace"),
                   DCC.Text  (JSON, "link"),
                   DCC.Object(JSON, "description") is JObject description ? RichContent.Parse(description) : null,
                   DCC.Text  (JSON, "release"),
                   DCC.Text  (JSON, "value"),
                   DCC.Text  (JSON, "procedure"),
                   DCC.Text  (JSON, "id"),
                   DCC.Text  (JSON, "refType")
               );

        /// <summary>
        /// Return a JSON representation of this definition.
        /// </summary>
        public override JObject ToJSON()
        {

            var json = new JObject();

            DCC.AddIfSet(json, "name",         Name);
            DCC.AddIfSet(json, "namespace",    Namespace);
            DCC.AddIfSet(json, "link",         Link);
            DCC.AddIfSet(json, "description",  Description);
            DCC.AddIfSet(json, "release",      Release);
            DCC.AddIfSet(json, "value",        Value);
            DCC.AddIfSet(json, "procedure",    Procedure);

            return WithIdentification(json);

        }

    }

}
