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

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// One price of a tariff element, e.g. "0.29 EUR per kWh in steps of 1 Wh".
    /// </summary>
    /// <param name="Type">What is being charged for, e.g. "ENERGY", "TIME" or "FLAT".</param>
    /// <param name="Price">The price per <paramref name="StepSize"/>.</param>
    /// <param name="StepSize">The billing increment.</param>
    public class PriceComponent(String   Type,
                                Decimal  Price,
                                Int64    StepSize)
    {

        #region Properties

        /// <summary>
        /// What is being charged for, e.g. "ENERGY", "TIME" or "FLAT".
        /// </summary>
        public String   Type        { get; } = Type;

        /// <summary>
        /// The price per <see cref="StepSize"/>.
        /// </summary>
        public Decimal  Price       { get; } = Price;

        /// <summary>
        /// The billing increment.
        /// </summary>
        public Int64    StepSize    { get; } = StepSize;

        #endregion


        #region (static) TryParse(JSON, out PriceComponent)

        /// <summary>
        /// Try to parse the given JSON as a price component.
        /// </summary>
        /// <param name="JSON">A JSON representation of a price component.</param>
        /// <param name="PriceComponent">The parsed price component.</param>
        public static Boolean TryParse(JObject JSON, out PriceComponent? PriceComponent)
        {

            PriceComponent = null;

            var type = JSON["type"]?.Value<String>();

            if (type is null)
                return false;

            PriceComponent = new PriceComponent(
                                 type,
                                 JSON["price"]?.    AsDecimal() ?? 0,
                                 JSON["step_size"]?.Value<Int64>()   ?? 0
                             );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this price component.
        /// </summary>
        public JObject ToJSON()

            => new (
                   new JProperty("type",       Type),
                   new JProperty("price",      Price),
                   new JProperty("step_size",  StepSize)
               );

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this price component.
        /// </summary>
        public override String ToString()

            => $"{Price} per {StepSize} {Type}";

        #endregion


    }

}
