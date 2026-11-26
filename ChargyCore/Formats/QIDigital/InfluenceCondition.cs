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
    /// A condition that influenced the calibration, and when it applied.
    /// </summary>
    public class InfluenceCondition(I18NString?           Name         = null,
                                    RichContent?          Description  = null,
                                    String?               Status       = null,
                                    DCCHash?              Certificate  = null,
                                    DCCData?              Data         = null,
                                    String?               Id           = null,
                                    String?               RefType      = null)

        : ADCCElement(Id, null, RefType)

    {

        /// <summary>
        /// The name of the condition.
        /// </summary>
        public I18NString?   Name           { get; } = Name;

        /// <summary>
        /// An optional description.
        /// </summary>
        public RichContent?  Description    { get; } = Description;

        /// <summary>
        /// Whether this was before or after an adjustment or a repair.
        /// </summary>
        public String?       Status         { get; } = Status;

        /// <summary>
        /// A certificate backing the condition.
        /// </summary>
        public DCCHash?      Certificate    { get; } = Certificate;

        /// <summary>
        /// The condition itself.
        /// </summary>
        public DCCData?      Data           { get; } = Data;

        /// <summary>
        /// Read a condition out of its JSON.
        /// </summary>
        public static InfluenceCondition Parse(JObject JSON)

            => new (
                   DCC.I18N  (JSON, "name"),
                   DCC.Object(JSON, "description") is JObject description ? RichContent.Parse(description) : null,
                   DCC.Text  (JSON, "status"),
                   DCC.Object(JSON, "certificate") is JObject certificate ? DCCHash.Parse(certificate)     : null,
                   DCC.Object(JSON, "data")        is JObject data        ? DCCData.Parse(data)            : null,
                   DCC.Text  (JSON, "id"),
                   DCC.Text  (JSON, "refType")
               );

        /// <summary>
        /// Return a JSON representation of this condition.
        /// </summary>
        public override JObject ToJSON()
        {

            var json = new JObject();

            DCC.AddIfSet(json, "name",         Name);
            DCC.AddIfSet(json, "description",  Description);
            DCC.AddIfSet(json, "status",       Status);
            DCC.AddIfSet(json, "certificate",  Certificate);
            DCC.AddIfSet(json, "data",         Data);

            return WithIdentification(json);

        }

    }

}
