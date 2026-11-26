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

namespace cloud.charging.open.chargy.Formats.OCMF
{

    /// <summary>
    /// The gross rates a price declares, as exact decimals.
    /// </summary>
    /// <param name="Currency">The currency, e.g. "EUR".</param>
    /// <param name="EnergyPerKWh">The price of a kWh, e.g. "0.35".</param>
    /// <param name="FlatFee">A fee per session.</param>
    /// <param name="TimePerHour">The price of an hour.</param>
    public sealed record GrossPriceRates(String   Currency,
                                         String?  EnergyPerKWh  = null,
                                         String?  FlatFee       = null,
                                         String?  TimePerHour   = null);

}
