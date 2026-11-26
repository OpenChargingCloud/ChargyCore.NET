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
    /// Somebody responsible for the calibration, and what they signed.
    /// </summary>
    public class ResponsiblePerson(DCCContact?   Person                    = null,
                                   RichContent?  Description               = null,
                                   String?       Role                      = null,
                                   Boolean?      MainSigner                = null,
                                   Boolean?      CryptElectronicSeal       = null,
                                   Boolean?      CryptElectronicSignature  = null,
                                   Boolean?      CryptElectronicTimeStamp  = null,
                                   String?       Id                        = null,
                                   String?       RefType                   = null)

        : ADCCElement(Id, null, RefType)

    {

        /// <summary>
        /// Who they are.
        /// </summary>
        public DCCContact?   Person                      { get; } = Person;

        /// <summary>
        /// An optional description.
        /// </summary>
        public RichContent?  Description                 { get; } = Description;

        /// <summary>
        /// Their role.
        /// </summary>
        public String?       Role                        { get; } = Role;

        /// <summary>
        /// Whether they are the main signer.
        /// </summary>
        public Boolean?      MainSigner                  { get; } = MainSigner;

        /// <summary>
        /// Whether they applied an electronic seal.
        /// </summary>
        public Boolean?      CryptElectronicSeal         { get; } = CryptElectronicSeal;

        /// <summary>
        /// Whether they applied an electronic signature.
        /// </summary>
        public Boolean?      CryptElectronicSignature    { get; } = CryptElectronicSignature;

        /// <summary>
        /// Whether they applied an electronic time stamp.
        /// </summary>
        public Boolean?      CryptElectronicTimeStamp    { get; } = CryptElectronicTimeStamp;

        /// <summary>
        /// Read a responsible person out of their JSON.
        /// </summary>
        public static ResponsiblePerson Parse(JObject JSON)

            => new (
                   DCC.Object(JSON, "person")      is JObject person      ? DCCContact.Parse(person)       : null,
                   DCC.Object(JSON, "description") is JObject description ? RichContent.Parse(description) : null,
                   DCC.Text  (JSON, "role"),
                   DCC.Flag  (JSON, "mainSigner"),
                   DCC.Flag  (JSON, "cryptElectronicSeal"),
                   DCC.Flag  (JSON, "cryptElectronicSignature"),
                   DCC.Flag  (JSON, "cryptElectronicTimeStamp"),
                   DCC.Text  (JSON, "id"),
                   DCC.Text  (JSON, "refType")
               );

        /// <summary>
        /// Return a JSON representation of this person.
        /// </summary>
        public override JObject ToJSON()
        {

            var json = new JObject();

            DCC.AddIfSet(json, "person",                    Person);
            DCC.AddIfSet(json, "description",               Description);
            DCC.AddIfSet(json, "role",                      Role);
            DCC.AddIfSet(json, "mainSigner",                MainSigner);
            DCC.AddIfSet(json, "cryptElectronicSeal",       CryptElectronicSeal);
            DCC.AddIfSet(json, "cryptElectronicSignature",  CryptElectronicSignature);
            DCC.AddIfSet(json, "cryptElectronicTimeStamp",  CryptElectronicTimeStamp);

            return WithIdentification(json);

        }

    }

}
