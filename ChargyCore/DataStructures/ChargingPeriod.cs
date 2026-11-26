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

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// One stretch of a charging session during which the same tariff element
    /// applied, e.g. the part before a time-of-day price change.
    /// </summary>
    /// <param name="StartTimestamp">The start of this period.</param>
    /// <param name="ChargingTariffId">The identification of the tariff that applied.</param>
    /// <param name="Costs">The costs of this period.</param>
    /// <param name="StopTimestamp">An optional end of this period.</param>
    /// <param name="EndTimestamp">An optional end of this period, as spelled by some backends.</param>
    /// <param name="ActiveChargingTariffElement">The tariff element that applied.</param>
    public class ChargingPeriod(String                  StartTimestamp,
                                String                  ChargingTariffId,
                                ChargingCosts           Costs,
                                String?                 StopTimestamp                = null,
                                String?                 EndTimestamp                 = null,
                                ChargingTariffElement?  ActiveChargingTariffElement  = null)
    {

        #region Properties

        /// <summary>
        /// The start of this period.
        /// </summary>
        public String                  StartTimestamp                 { get; } = StartTimestamp;

        /// <summary>
        /// The identification of the tariff that applied.
        /// </summary>
        public String                  ChargingTariffId               { get; } = ChargingTariffId;

        /// <summary>
        /// The costs of this period.
        /// </summary>
        public ChargingCosts           Costs                          { get; } = Costs;

        /// <summary>
        /// An optional end of this period.
        /// </summary>
        public String?                 StopTimestamp                  { get; } = StopTimestamp;

        /// <summary>
        /// An optional end of this period, as spelled by some backends.
        /// </summary>
        public String?                 EndTimestamp                   { get; } = EndTimestamp;

        /// <summary>
        /// The tariff element that applied.
        /// </summary>
        public ChargingTariffElement?  ActiveChargingTariffElement    { get; } = ActiveChargingTariffElement;

        #endregion


        #region (static) TryParse(JSON, out ChargingPeriod)

        /// <summary>
        /// Try to parse the given JSON as a charging period.
        /// </summary>
        /// <param name="JSON">A JSON representation of a charging period.</param>
        /// <param name="ChargingPeriod">The parsed charging period.</param>
        public static Boolean TryParse(JObject JSON, out ChargingPeriod? ChargingPeriod)
        {

            ChargingPeriod = null;

            var startTimestamp   = JSON["startTimestamp"]?.  Value<String>();
            var chargingTariffId = JSON["chargingTariffId"]?.Value<String>();

            if (startTimestamp is null || chargingTariffId is null)
                return false;

            if (JSON["costs"] is not JObject costsJSON ||
                !ChargingCosts.TryParse(costsJSON, out var costs))
            {
                return false;
            }

            ChargingTariffElement? activeElement = null;

            if (JSON["activeChargingTariffElement"] is JObject activeElementJSON)
                ChargingTariffElement.TryParse(activeElementJSON, out activeElement);

            ChargingPeriod = new ChargingPeriod(
                                 startTimestamp,
                                 chargingTariffId,
                                 costs!,
                                 JSON["stopTimestamp"]?.Value<String>(),
                                 JSON["endTimestamp"]?. Value<String>(),
                                 activeElement
                             );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this charging period.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(
                           new JProperty("startTimestamp", StartTimestamp)
                       );

            if (StopTimestamp               is not null)
                json.Add(new JProperty("stopTimestamp",                StopTimestamp));

            if (EndTimestamp                is not null)
                json.Add(new JProperty("endTimestamp",                 EndTimestamp));

            json.Add(new JProperty("chargingTariffId",                 ChargingTariffId));

            if (ActiveChargingTariffElement is not null)
                json.Add(new JProperty("activeChargingTariffElement",  ActiveChargingTariffElement.ToJSON()));

            json.Add(new JProperty("costs",                            Costs.ToJSON()));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this charging period.
        /// </summary>
        public override String ToString()

            => $"{StartTimestamp} ({ChargingTariffId}): {Costs}";

        #endregion


    }

}
