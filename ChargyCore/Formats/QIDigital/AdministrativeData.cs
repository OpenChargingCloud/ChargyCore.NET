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
    /// Everything administrative about a calibration.
    /// </summary>
    public class AdministrativeData(IEnumerable<DCCSoftware>?        Software               = null,
                                    IEnumerable<RefTypeDefinition>?  RefTypeDefinitions     = null,
                                    CoreData?                        CoreData               = null,
                                    IEnumerable<CalibratedItem>?     Items                  = null,
                                    CalibrationLaboratory?           CalibrationLaboratory  = null,
                                    IEnumerable<ResponsiblePerson>?  RespPersons            = null,
                                    DCCContact?                      Customer               = null,
                                    IEnumerable<StatementMetaData>?  Statements             = null) : IDCCElement
    {

        /// <summary>
        /// The software involved.
        /// </summary>
        public IReadOnlyList<DCCSoftware>        Software                 { get; } = Software?.          ToArray() ?? [];

        /// <summary>
        /// What the reference types used here mean.
        /// </summary>
        public IReadOnlyList<RefTypeDefinition>  RefTypeDefinitions       { get; } = RefTypeDefinitions?.ToArray() ?? [];

        /// <summary>
        /// What the certificate states about itself.
        /// </summary>
        public CoreData?                         CoreData                 { get; } = CoreData;

        /// <summary>
        /// What was calibrated.
        /// </summary>
        public IReadOnlyList<CalibratedItem>     Items                    { get; } = Items?.             ToArray() ?? [];

        /// <summary>
        /// Who calibrated it.
        /// </summary>
        public CalibrationLaboratory?            CalibrationLaboratory    { get; } = CalibrationLaboratory;

        /// <summary>
        /// Who is responsible.
        /// </summary>
        public IReadOnlyList<ResponsiblePerson>  RespPersons              { get; } = RespPersons?.       ToArray() ?? [];

        /// <summary>
        /// Who asked for the calibration.
        /// </summary>
        public DCCContact?                       Customer                 { get; } = Customer;

        /// <summary>
        /// Statements about the calibration.
        /// </summary>
        public IReadOnlyList<StatementMetaData>  Statements               { get; } = Statements?.        ToArray() ?? [];

        /// <summary>
        /// Read the administrative data out of its JSON.
        /// </summary>
        public static AdministrativeData Parse(JObject JSON)

            => new (
                   DCC.Array (JSON, "software",           DCCSoftware.Parse),
                   DCC.Array (JSON, "refTypeDefinitions", RefTypeDefinition.Parse),
                   DCC.Object(JSON, "coreData")              is JObject coreData   ? QIDigital.CoreData.Parse(coreData)                   : null,
                   DCC.Array (JSON, "items",              CalibratedItem.Parse),
                   DCC.Object(JSON, "calibrationLaboratory") is JObject laboratory ? QIDigital.CalibrationLaboratory.Parse(laboratory)    : null,
                   DCC.Array (JSON, "respPersons",        ResponsiblePerson.Parse),
                   DCC.Object(JSON, "customer")              is JObject customer   ? DCCContact.Parse(customer)                           : null,
                   DCC.Array (JSON, "statements",         StatementMetaData.Parse)
               );

        /// <summary>
        /// Return a JSON representation of the administrative data.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            DCC.AddIfSet(json, "software",               Software);
            DCC.AddIfSet(json, "refTypeDefinitions",     RefTypeDefinitions);
            DCC.AddIfSet(json, "coreData",               CoreData);
            DCC.AddIfSet(json, "items",                  Items);
            DCC.AddIfSet(json, "calibrationLaboratory",  CalibrationLaboratory);
            DCC.AddIfSet(json, "respPersons",            RespPersons);
            DCC.AddIfSet(json, "customer",               Customer);
            DCC.AddIfSet(json, "statements",             Statements);

            return json;

        }

    }

}
