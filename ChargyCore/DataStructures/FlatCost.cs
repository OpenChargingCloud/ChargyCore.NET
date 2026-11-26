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
    /// A cost that does not depend on any amount, e.g. a session fee.
    /// </summary>
    /// <param name="Cost">The cost.</param>
    public class FlatCost(Decimal Cost)
    {

        #region Properties

        /// <summary>
        /// The cost.
        /// </summary>
        public Decimal  Value    { get; } = Cost;

        #endregion


        #region (static) TryParse(JSON, out FlatCost)

        /// <summary>
        /// Try to parse the given JSON as a flat cost.
        /// </summary>
        /// <param name="JSON">A JSON representation of a flat cost.</param>
        /// <param name="FlatCost">The parsed flat cost.</param>
        public static Boolean TryParse(JObject JSON, out FlatCost? FlatCost)
        {

            FlatCost = null;

            if (JSON["cost"] is null)
                return false;

            FlatCost = new FlatCost(JSON["cost"]!.AsDecimal());

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this flat cost.
        /// </summary>
        public JObject ToJSON()

            => new (
                   new JProperty("cost", Value)
               );

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this flat cost.
        /// </summary>
        public override String ToString()

            => Value.ToString();

        #endregion


    }

}
