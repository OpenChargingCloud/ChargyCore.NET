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
    /// The thing that was calibrated.
    /// </summary>
    public class CalibratedItem(I18NString?                       Name                = null,
                                IEnumerable<EquipmentClass>?      EquipmentClasses    = null,
                                RichContent?                      Description         = null,
                                IEnumerable<DCCSoftware>?         InstalledSoftwares  = null,
                                DCCContact?                       Manufacturer        = null,
                                String?                           Model               = null,
                                IEnumerable<DCCIdentification>?   Identifications     = null,
                                IEnumerable<PrimitiveQuantity>?   ItemQuantities      = null,
                                String?                           Id                  = null,
                                String?                           RefType             = null)

        : ADCCElement(Id, null, RefType)

    {

        /// <summary>
        /// The name of the item.
        /// </summary>
        public I18NString?                      Name                  { get; } = Name;

        /// <summary>
        /// What class of equipment it is.
        /// </summary>
        public IReadOnlyList<EquipmentClass>    EquipmentClasses      { get; } = EquipmentClasses?.  ToArray() ?? [];

        /// <summary>
        /// An optional description.
        /// </summary>
        public RichContent?                     Description           { get; } = Description;

        /// <summary>
        /// What software it runs.
        /// </summary>
        public IReadOnlyList<DCCSoftware>       InstalledSoftwares    { get; } = InstalledSoftwares?.ToArray() ?? [];

        /// <summary>
        /// Who made it.
        /// </summary>
        public DCCContact?                      Manufacturer          { get; } = Manufacturer;

        /// <summary>
        /// Its model.
        /// </summary>
        public String?                          Model                 { get; } = Model;

        /// <summary>
        /// How it is identified.
        /// </summary>
        public IReadOnlyList<DCCIdentification> Identifications       { get; } = Identifications?.   ToArray() ?? [];

        /// <summary>
        /// What it measures.
        /// </summary>
        public IReadOnlyList<PrimitiveQuantity> ItemQuantities        { get; } = ItemQuantities?.    ToArray() ?? [];

        /// <summary>
        /// Read a calibrated item out of its JSON.
        /// </summary>
        public static CalibratedItem Parse(JObject JSON)

            => new (
                   DCC.I18N  (JSON, "name"),
                   DCC.Array (JSON, "equipmentClass",     EquipmentClass.Parse),
                   DCC.Object(JSON, "description")  is JObject description  ? RichContent.Parse(description) : null,
                   DCC.Array (JSON, "installedSoftwares", DCCSoftware.Parse),
                   DCC.Object(JSON, "manufacturer") is JObject manufacturer ? DCCContact.Parse(manufacturer) : null,
                   DCC.Text  (JSON, "model"),
                   DCC.Array (JSON, "identifications",    DCCIdentification.Parse),
                   DCC.Array (JSON, "itemQuantities",     PrimitiveQuantity.Parse),
                   DCC.Text  (JSON, "id"),
                   DCC.Text  (JSON, "refType")
               );

        /// <summary>
        /// Return a JSON representation of this item.
        /// </summary>
        public override JObject ToJSON()
        {

            var json = new JObject();

            DCC.AddIfSet(json, "name",                Name);
            DCC.AddIfSet(json, "equipmentClass",      EquipmentClasses);
            DCC.AddIfSet(json, "description",         Description);
            DCC.AddIfSet(json, "installedSoftwares",  InstalledSoftwares);
            DCC.AddIfSet(json, "manufacturer",        Manufacturer);
            DCC.AddIfSet(json, "model",               Model);
            DCC.AddIfSet(json, "identifications",     Identifications);
            DCC.AddIfSet(json, "itemQuantities",      ItemQuantities);

            return WithIdentification(json);

        }

    }

}
