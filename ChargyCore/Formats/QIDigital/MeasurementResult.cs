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
    /// One measurement result, with the methods, software and equipment the
    /// laboratory used to arrive at it.
    /// </summary>
    public class MeasurementResult(I18NString?                      Name                 = null,
                                   RichContent?                     Description          = null,
                                   IEnumerable<UsedMethod>?         UsedMethods          = null,
                                   IEnumerable<DCCSoftware>?        UsedSoftware         = null,
                                   IEnumerable<MeasuringEquipment>? MeasuringEquipments  = null,
                                   IEnumerable<InfluenceCondition>? InfluenceConditions  = null,
                                   IEnumerable<DCCResult>?          Results              = null,
                                   IEnumerable<StatementMetaData>?  MeasurementMetaData  = null,
                                   String?                          Id                   = null,
                                   IEnumerable<String>?             RefIds               = null,
                                   String?                          RefType              = null)

        : ADCCElement(Id, RefIds, RefType)

    {

        /// <summary>
        /// The name of the result.
        /// </summary>
        public I18NString?                       Name                   { get; } = Name;

        /// <summary>
        /// An optional description.
        /// </summary>
        public RichContent?                      Description            { get; } = Description;

        /// <summary>
        /// How the measurement was made.
        /// </summary>
        public IReadOnlyList<UsedMethod>         UsedMethods            { get; } = UsedMethods?.        ToArray() ?? [];

        /// <summary>
        /// What software was used.
        /// </summary>
        public IReadOnlyList<DCCSoftware>        UsedSoftware           { get; } = UsedSoftware?.       ToArray() ?? [];

        /// <summary>
        /// What equipment was used.
        /// </summary>
        public IReadOnlyList<MeasuringEquipment> MeasuringEquipments    { get; } = MeasuringEquipments?.ToArray() ?? [];

        /// <summary>
        /// What influenced the measurement.
        /// </summary>
        public IReadOnlyList<InfluenceCondition> InfluenceConditions    { get; } = InfluenceConditions?.ToArray() ?? [];

        /// <summary>
        /// The results themselves.
        /// </summary>
        public IReadOnlyList<DCCResult>          Results                { get; } = Results?.            ToArray() ?? [];

        /// <summary>
        /// Statements about the measurement.
        /// </summary>
        public IReadOnlyList<StatementMetaData>  MeasurementMetaData    { get; } = MeasurementMetaData?.ToArray() ?? [];

        /// <summary>
        /// Read a measurement result out of its JSON.
        /// </summary>
        public static MeasurementResult Parse(JObject JSON)

            => new (
                   DCC.I18N  (JSON, "name"),
                   DCC.Object(JSON, "description") is JObject description ? RichContent.Parse(description) : null,
                   DCC.Array (JSON, "usedMethods",          UsedMethod.Parse),
                   DCC.Array (JSON, "usedSoftware",         DCCSoftware.Parse),
                   DCC.Array (JSON, "measuringEquipments",  MeasuringEquipment.Parse),
                   DCC.Array (JSON, "influenceConditions",  InfluenceCondition.Parse),
                   DCC.Array (JSON, "results",              DCCResult.Parse),
                   DCC.Array (JSON, "measurementMetaData",  StatementMetaData.Parse),
                   DCC.Text  (JSON, "id"),
                   DCC.Texts (JSON, "refId"),
                   DCC.Text  (JSON, "refType")
               );

        /// <summary>
        /// Return a JSON representation of this measurement result.
        /// </summary>
        public override JObject ToJSON()
        {

            var json = new JObject();

            DCC.AddIfSet(json, "name",                 Name);
            DCC.AddIfSet(json, "description",          Description);
            DCC.AddIfSet(json, "usedMethods",          UsedMethods);
            DCC.AddIfSet(json, "usedSoftware",         UsedSoftware);
            DCC.AddIfSet(json, "measuringEquipments",  MeasuringEquipments);
            DCC.AddIfSet(json, "influenceConditions",  InfluenceConditions);
            DCC.AddIfSet(json, "results",              Results);
            DCC.AddIfSet(json, "measurementMetaData",  MeasurementMetaData);

            return WithIdentification(json);

        }

    }

}
