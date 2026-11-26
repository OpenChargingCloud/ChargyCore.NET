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
    /// What a charging session cost, broken down into the positions an EV driver
    /// can check against the signed meter readings.
    /// </summary>
    /// <param name="Total">The total cost.</param>
    /// <param name="Currency">The currency.</param>
    /// <param name="Reservation">An optional cost of reserving the EVSE.</param>
    /// <param name="Energy">An optional cost of the charged energy.</param>
    /// <param name="Time">An optional cost of the charging time.</param>
    /// <param name="Idle">An optional cost of blocking the EVSE after charging.</param>
    /// <param name="Flat">An optional session fee.</param>
    public class ChargingCosts(Decimal    Total,
                               String     Currency,
                               Cost?      Reservation  = null,
                               Cost?      Energy       = null,
                               Cost?      Time         = null,
                               Cost?      Idle         = null,
                               FlatCost?  Flat         = null)
    {

        #region Properties

        /// <summary>
        /// The total cost.
        /// </summary>
        public Decimal    Total          { get; } = Total;

        /// <summary>
        /// The currency.
        /// </summary>
        public String     Currency       { get; } = Currency;

        /// <summary>
        /// An optional cost of reserving the EVSE.
        /// </summary>
        public Cost?      Reservation    { get; } = Reservation;

        /// <summary>
        /// An optional cost of the charged energy.
        /// </summary>
        public Cost?      Energy         { get; } = Energy;

        /// <summary>
        /// An optional cost of the charging time.
        /// </summary>
        public Cost?      Time           { get; } = Time;

        /// <summary>
        /// An optional cost of blocking the EVSE after charging.
        /// </summary>
        public Cost?      Idle           { get; } = Idle;

        /// <summary>
        /// An optional session fee.
        /// </summary>
        public FlatCost?  Flat           { get; } = Flat;

        #endregion


        #region (static) TryParse(JSON, out ChargingCosts)

        /// <summary>
        /// Try to parse the given JSON as charging costs.
        /// </summary>
        /// <param name="JSON">A JSON representation of charging costs.</param>
        /// <param name="ChargingCosts">The parsed charging costs.</param>
        public static Boolean TryParse(JObject JSON, out ChargingCosts? ChargingCosts)
        {

            ChargingCosts = null;

            var currency = JSON["currency"]?.Value<String>();

            if (currency is null)
                return false;

            static Cost? ParseCost(JToken? JSON)
                => JSON is JObject json && Cost.TryParse(json, out var cost)
                       ? cost
                       : null;

            FlatCost? flat = null;

            if (JSON["flat"] is JObject flatJSON)
                FlatCost.TryParse(flatJSON, out flat);

            ChargingCosts = new ChargingCosts(
                                JSON["total"]?.AsDecimal() ?? 0,
                                currency,
                                ParseCost(JSON["reservation"]),
                                ParseCost(JSON["energy"]),
                                ParseCost(JSON["time"]),
                                ParseCost(JSON["idle"]),
                                flat
                            );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of these charging costs.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(
                           new JProperty("total",     Total),
                           new JProperty("currency",  Currency)
                       );

            if (Reservation is not null)
                json.Add(new JProperty("reservation",  Reservation.ToJSON()));

            if (Energy      is not null)
                json.Add(new JProperty("energy",       Energy.     ToJSON()));

            if (Time        is not null)
                json.Add(new JProperty("time",         Time.       ToJSON()));

            if (Idle        is not null)
                json.Add(new JProperty("idle",         Idle.       ToJSON()));

            if (Flat        is not null)
                json.Add(new JProperty("flat",         Flat.       ToJSON()));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of these charging costs.
        /// </summary>
        public override String ToString()

            => $"{Total} {Currency}";

        #endregion


    }

}
