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
    /// One result of a calibration.
    /// </summary>
    public class DCCResult(I18NString?           Name         = null,
                           RichContent?          Description  = null,
                           DCCData?              Data         = null,
                           String?               Id           = null,
                           IEnumerable<String>?  RefIds       = null,
                           String?               RefType      = null)

        : ADCCElement(Id, RefIds, RefType)

    {

        /// <summary>
        /// The name of the result.
        /// </summary>
        public I18NString?   Name           { get; } = Name;

        /// <summary>
        /// An optional description.
        /// </summary>
        public RichContent?  Description    { get; } = Description;

        /// <summary>
        /// The result itself.
        /// </summary>
        public DCCData?      Data           { get; } = Data;

        /// <summary>
        /// Read a result out of its JSON.
        /// </summary>
        public static DCCResult Parse(JObject JSON)

            => new (
                   DCC.I18N  (JSON, "name"),
                   DCC.Object(JSON, "description") is JObject description ? RichContent.Parse(description) : null,
                   DCC.Object(JSON, "data")        is JObject data        ? DCCData.Parse(data)            : null,
                   DCC.Text  (JSON, "id"),
                   DCC.Texts (JSON, "refId"),
                   DCC.Text  (JSON, "refType")
               );

        /// <summary>
        /// Return a JSON representation of this result.
        /// </summary>
        public override JObject ToJSON()
        {

            var json = new JObject();

            DCC.AddIfSet(json, "name",         Name);
            DCC.AddIfSet(json, "description",  Description);
            DCC.AddIfSet(json, "data",         Data);

            return WithIdentification(json);

        }

    }

}
