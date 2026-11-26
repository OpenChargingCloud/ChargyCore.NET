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
    /// One position of a charging bill, e.g. "12.5 kWh cost 3.63 EUR".
    /// </summary>
    /// <param name="Amount">
    /// The billed amount. Note that this can differ from the measured amount:
    /// a tariff with a step size bills in increments, and an EV driver has to be
    /// able to see that this happened.
    /// </param>
    /// <param name="Unit">The unit of the amount, e.g. "kWh" or "min".</param>
    /// <param name="Cost">The resulting cost.</param>
    public class Cost(Decimal  Amount,
                      String   Unit,
                      Decimal  Cost)
    {

        #region Properties

        /// <summary>
        /// The billed amount, which may differ from the measured amount.
        /// </summary>
        public Decimal  Amount    { get; } = Amount;

        /// <summary>
        /// The unit of the amount, e.g. "kWh" or "min".
        /// </summary>
        public String   Unit      { get; } = Unit;

        /// <summary>
        /// The resulting cost.
        /// </summary>
        public Decimal  Value     { get; } = Cost;

        #endregion


        #region (static) TryParse(JSON, out Cost)

        /// <summary>
        /// Try to parse the given JSON as a cost position.
        /// </summary>
        /// <param name="JSON">A JSON representation of a cost position.</param>
        /// <param name="Cost">The parsed cost position.</param>
        public static Boolean TryParse(JObject JSON, out Cost? Cost)
        {

            Cost = null;

            var unit = JSON["unit"]?.Value<String>();

            if (unit is null)
                return false;

            Cost = new Cost(
                       JSON["amount"]?.AsDecimal() ?? 0,
                       unit,
                       JSON["cost"]?.  AsDecimal() ?? 0
                   );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this cost position.
        /// </summary>
        public JObject ToJSON()

            => new (
                   new JProperty("amount",  Amount),
                   new JProperty("unit",    Unit),
                   new JProperty("cost",    Value)
               );

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this cost position.
        /// </summary>
        public override String ToString()

            => $"{Amount} {Unit}: {Value}";

        #endregion


    }

}
