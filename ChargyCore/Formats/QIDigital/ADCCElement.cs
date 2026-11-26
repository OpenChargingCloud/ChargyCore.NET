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
    /// The identification a DCC element may carry so that other elements can point
    /// at it.
    /// </summary>
    /// <param name="Id">An optional identification within the certificate.</param>
    /// <param name="RefIds">Optional identifications of elements this one refers to.</param>
    /// <param name="RefType">An optional reference type.</param>
    public abstract class ADCCElement(String?               Id       = null,
                                      IEnumerable<String>?  RefIds   = null,
                                      String?               RefType  = null) : IDCCElement
    {

        /// <summary>
        /// An optional identification within the certificate.
        /// </summary>
        public String?                Id         { get; } = Id;

        /// <summary>
        /// Optional identifications of elements this one refers to.
        /// </summary>
        public IReadOnlyList<String>  RefIds     { get; } = RefIds?.ToArray() ?? [];

        /// <summary>
        /// An optional reference type.
        /// </summary>
        public String?                RefType    { get; } = RefType;

        /// <summary>
        /// Return a JSON representation of this element.
        /// </summary>
        public abstract JObject ToJSON();

        /// <summary>
        /// Add the identification properties every DCC element may carry.
        /// </summary>
        protected JObject WithIdentification(JObject JSON)
        {

            DCC.AddIfSet(JSON, "id",       Id);
            DCC.AddIfSet(JSON, "refId",    RefIds);
            DCC.AddIfSet(JSON, "refType",  RefType);

            return JSON;

        }

    }

}
