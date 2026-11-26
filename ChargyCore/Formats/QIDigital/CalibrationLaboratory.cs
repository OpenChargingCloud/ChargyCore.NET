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
    /// The laboratory that performed the calibration.
    /// </summary>
    public class CalibrationLaboratory(String?      CalibrationLaboratoryCode  = null,
                                       DCCContact?  Contact                    = null,
                                       Boolean?     CryptElectronicSeal        = null,
                                       Boolean?     CryptElectronicSignature   = null,
                                       Boolean?     CryptElectronicTimeStamp   = null) : IDCCElement
    {

        /// <summary>
        /// The laboratory's code.
        /// </summary>
        public String?      CalibrationLaboratoryCode    { get; } = CalibrationLaboratoryCode;

        /// <summary>
        /// How to reach it.
        /// </summary>
        public DCCContact?  Contact                      { get; } = Contact;

        /// <summary>
        /// Whether it applied an electronic seal.
        /// </summary>
        public Boolean?     CryptElectronicSeal          { get; } = CryptElectronicSeal;

        /// <summary>
        /// Whether it applied an electronic signature.
        /// </summary>
        public Boolean?     CryptElectronicSignature     { get; } = CryptElectronicSignature;

        /// <summary>
        /// Whether it applied an electronic time stamp.
        /// </summary>
        public Boolean?     CryptElectronicTimeStamp     { get; } = CryptElectronicTimeStamp;

        /// <summary>
        /// Read a laboratory out of its JSON.
        /// </summary>
        public static CalibrationLaboratory Parse(JObject JSON)

            => new (
                   DCC.Text  (JSON, "calibrationLaboratoryCode"),
                   DCC.Object(JSON, "contact") is JObject contact ? DCCContact.Parse(contact) : null,
                   DCC.Flag  (JSON, "cryptElectronicSeal"),
                   DCC.Flag  (JSON, "cryptElectronicSignature"),
                   DCC.Flag  (JSON, "cryptElectronicTimeStamp")
               );

        /// <summary>
        /// Return a JSON representation of this laboratory.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            DCC.AddIfSet(json, "calibrationLaboratoryCode",  CalibrationLaboratoryCode);
            DCC.AddIfSet(json, "contact",                    Contact);
            DCC.AddIfSet(json, "cryptElectronicSeal",        CryptElectronicSeal);
            DCC.AddIfSet(json, "cryptElectronicSignature",   CryptElectronicSignature);
            DCC.AddIfSet(json, "cryptElectronicTimeStamp",   CryptElectronicTimeStamp);

            return json;

        }

    }

}
