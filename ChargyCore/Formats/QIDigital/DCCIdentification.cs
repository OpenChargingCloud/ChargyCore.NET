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
    /// How something is identified, and by whom.
    /// </summary>
    public class DCCIdentification(String?       Issuer   = null,
                                   String?       Value    = null,
                                   I18NString?   Name     = null,
                                   String?       Id       = null,
                                   String?       RefType  = null)

        : ADCCElement(Id, null, RefType)

    {

        /// <summary>
        /// Who issued the identification.
        /// </summary>
        public String?      Issuer    { get; } = Issuer;

        /// <summary>
        /// The identification itself.
        /// </summary>
        public String?      Value     { get; } = Value;

        /// <summary>
        /// An optional name.
        /// </summary>
        public I18NString?  Name      { get; } = Name;

        /// <summary>
        /// Read an identification out of its JSON.
        /// </summary>
        public static DCCIdentification Parse(JObject JSON)

            => new (
                   DCC.Text(JSON, "issuer"),
                   DCC.Text(JSON, "value"),
                   DCC.I18N(JSON, "name"),
                   DCC.Text(JSON, "id"),
                   DCC.Text(JSON, "refType")
               );

        /// <summary>
        /// Return a JSON representation of this identification.
        /// </summary>
        public override JObject ToJSON()
        {

            var json = new JObject();

            DCC.AddIfSet(json, "issuer",  Issuer);
            DCC.AddIfSet(json, "value",   Value);
            DCC.AddIfSet(json, "name",    Name);

            return WithIdentification(json);

        }

    }

}
