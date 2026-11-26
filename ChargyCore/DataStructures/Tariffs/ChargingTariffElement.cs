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
    /// One block of a tariff: a set of prices and the conditions under which they
    /// apply.
    /// </summary>
    /// <param name="PriceComponents">The prices of this tariff element.</param>
    /// <param name="Restrictions">Optional conditions under which this element applies.</param>
    public class ChargingTariffElement(IEnumerable<PriceComponent>  PriceComponents,
                                       TariffRestriction?           Restrictions = null)
    {

        #region Properties

        /// <summary>
        /// The prices of this tariff element.
        /// </summary>
        public IReadOnlyList<PriceComponent>  PriceComponents    { get; } = PriceComponents.ToArray();

        /// <summary>
        /// Optional conditions under which this element applies.
        /// </summary>
        public TariffRestriction?             Restrictions       { get; } = Restrictions;

        #endregion


        #region (static) TryParse(JSON, out ChargingTariffElement)

        /// <summary>
        /// Try to parse the given JSON as a tariff element.
        /// </summary>
        /// <param name="JSON">A JSON representation of a tariff element.</param>
        /// <param name="ChargingTariffElement">The parsed tariff element.</param>
        public static Boolean TryParse(JObject JSON, out ChargingTariffElement? ChargingTariffElement)
        {

            ChargingTariffElement = null;

            if (JSON["price_components"] is not JArray priceComponentArray)
                return false;

            var priceComponents = new List<PriceComponent>();

            foreach (var priceComponentJSON in priceComponentArray.OfType<JObject>())
                if (PriceComponent.TryParse(priceComponentJSON, out var priceComponent))
                    priceComponents.Add(priceComponent!);

            TariffRestriction? restrictions = null;

            if (JSON["restrictions"] is JObject restrictionsJSON)
                TariffRestriction.TryParse(restrictionsJSON, out restrictions);

            ChargingTariffElement = new ChargingTariffElement(
                                        priceComponents,
                                        restrictions
                                    );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this tariff element.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(
                           new JProperty("price_components", new JArray(PriceComponents.Select(component => component.ToJSON())))
                       );

            if (Restrictions is not null)
                json.Add(new JProperty("restrictions", Restrictions.ToJSON()));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this tariff element.
        /// </summary>
        public override String ToString()

            => $"{PriceComponents.Count} price component(s)";

        #endregion


    }

}
