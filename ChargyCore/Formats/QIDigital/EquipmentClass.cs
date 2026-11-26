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
    /// The class a piece of equipment belongs to.
    /// </summary>
    public class EquipmentClass(String?  Reference  = null,
                                String?  ClassID    = null,
                                String?  Id         = null,
                                String?  RefType    = null)

        : ADCCElement(Id, null, RefType)

    {

        /// <summary>
        /// Where the classification is defined.
        /// </summary>
        public String?  Reference    { get; } = Reference;

        /// <summary>
        /// The class.
        /// </summary>
        public String?  ClassID      { get; } = ClassID;

        /// <summary>
        /// Read an equipment class out of its JSON.
        /// </summary>
        public static EquipmentClass Parse(JObject JSON)

            => new (
                   DCC.Text(JSON, "reference"),
                   DCC.Text(JSON, "classID"),
                   DCC.Text(JSON, "id"),
                   DCC.Text(JSON, "refType")
               );

        /// <summary>
        /// Return a JSON representation of this class.
        /// </summary>
        public override JObject ToJSON()
        {

            var json = new JObject();

            DCC.AddIfSet(json, "reference",  Reference);
            DCC.AddIfSet(json, "classID",    ClassID);

            return WithIdentification(json);

        }

    }

}
