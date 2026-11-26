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
    /// Which certificate this one replaces, and why.
    /// </summary>
    public class ReportAmendedSubstituted(String?  TypeOfChange              = null,
                                          String?  ReplacedUniqueIdentifier  = null,
                                          String?  Id                        = null,
                                          String?  RefType                   = null)

        : ADCCElement(Id, null, RefType)

    {

        /// <summary>
        /// Whether the previous certificate was amended or substituted.
        /// </summary>
        public String?  TypeOfChange                { get; } = TypeOfChange;

        /// <summary>
        /// Which certificate this one replaces.
        /// </summary>
        public String?  ReplacedUniqueIdentifier    { get; } = ReplacedUniqueIdentifier;

        /// <summary>
        /// Read a replacement note out of its JSON.
        /// </summary>
        public static ReportAmendedSubstituted Parse(JObject JSON)

            => new (
                   DCC.Text(JSON, "typeOfChange"),
                   DCC.Text(JSON, "replacedUniqueIdentifier"),
                   DCC.Text(JSON, "id"),
                   DCC.Text(JSON, "refType")
               );

        /// <summary>
        /// Return a JSON representation of this note.
        /// </summary>
        public override JObject ToJSON()
        {

            var json = new JObject();

            DCC.AddIfSet(json, "typeOfChange",              TypeOfChange);
            DCC.AddIfSet(json, "replacedUniqueIdentifier",  ReplacedUniqueIdentifier);

            return WithIdentification(json);

        }

    }

}
