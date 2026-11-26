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
    /// A measured quantity with its uncertainty.
    /// </summary>
    public class RealQuantity(Decimal   Value,
                              Decimal?  Uncertainty = null) : IDCCElement
    {

        /// <summary>
        /// The value.
        /// </summary>
        public Decimal   Value          { get; } = Value;

        /// <summary>
        /// How uncertain it is.
        /// </summary>
        public Decimal?  Uncertainty    { get; } = Uncertainty;

        /// <summary>
        /// Read a quantity out of its JSON.
        /// </summary>
        public static RealQuantity Parse(JObject JSON)

            => new (
                   DCC.Number(JSON, "value") ?? 0,
                   DCC.Number(JSON, "uncertainty")
               );

        /// <summary>
        /// Return a JSON representation of this quantity.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(new JProperty("value", Value));

            DCC.AddIfSet(json, "uncertainty", Uncertainty);

            return json;

        }

    }

}
