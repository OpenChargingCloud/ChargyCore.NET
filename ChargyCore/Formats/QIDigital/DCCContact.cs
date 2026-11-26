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
    /// Somebody to contact, whose location the schema leaves optional.
    /// </summary>
    public class DCCContact(I18NString?           Name             = null,
                            String?               EMail            = null,
                            String?               Phone            = null,
                            String?               Fax              = null,
                            Location?             Location         = null,
                            ByteData?             DescriptionData  = null,
                            String?               Id               = null,
                            IEnumerable<String>?  RefIds           = null,
                            String?               RefType          = null)

        : ADCCElement(Id, RefIds, RefType)

    {

        /// <summary>
        /// The name.
        /// </summary>
        public I18NString?  Name               { get; } = Name;

        /// <summary>
        /// An optional e-mail address.
        /// </summary>
        public String?      EMail              { get; } = EMail;

        /// <summary>
        /// An optional telephone number.
        /// </summary>
        public String?      Phone              { get; } = Phone;

        /// <summary>
        /// An optional fax number.
        /// </summary>
        public String?      Fax                { get; } = Fax;

        /// <summary>
        /// Where they are.
        /// </summary>
        public Location?    Location           { get; } = Location;

        /// <summary>
        /// An optional attached description.
        /// </summary>
        public ByteData?    DescriptionData    { get; } = DescriptionData;

        /// <summary>
        /// Read a contact out of its JSON.
        /// </summary>
        public static DCCContact Parse(JObject JSON)

            => new (
                   DCC.I18N  (JSON, "name"),
                   DCC.Text  (JSON, "eMail"),
                   DCC.Text  (JSON, "phone"),
                   DCC.Text  (JSON, "fax"),
                   DCC.Object(JSON, "location")        is JObject location    ? QIDigital.Location.Parse(location) : null,
                   DCC.Object(JSON, "descriptionData") is JObject description ? ByteData.Parse(description)        : null,
                   DCC.Text  (JSON, "id"),
                   DCC.Texts (JSON, "refId"),
                   DCC.Text  (JSON, "refType")
               );

        /// <summary>
        /// Return a JSON representation of this contact.
        /// </summary>
        public override JObject ToJSON()
        {

            var json = new JObject();

            DCC.AddIfSet(json, "name",             Name);
            DCC.AddIfSet(json, "eMail",            EMail);
            DCC.AddIfSet(json, "phone",            Phone);
            DCC.AddIfSet(json, "fax",              Fax);
            DCC.AddIfSet(json, "location",         Location);
            DCC.AddIfSet(json, "descriptionData",  DescriptionData);

            return WithIdentification(json);

        }

    }

}
