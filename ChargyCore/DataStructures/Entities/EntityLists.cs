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
    /// Helpers for the repeating list shapes of the charging infrastructure entities.
    /// </summary>
    internal static class EntityLists
    {

        #region ParseChargingTariffs(JSON)

        internal static List<ChargingTariff> ParseChargingTariffs(JToken? JSON)
        {

            var tariffs = new List<ChargingTariff>();

            if (JSON is JArray array)
                foreach (var tariffJSON in array.OfType<JObject>())
                    if (ChargingTariff.TryParse(tariffJSON, out var tariff))
                        tariffs.Add(tariff!);

            return tariffs;

        }

        #endregion

        #region ParseParkingTariffs (JSON)

        internal static List<ParkingTariff> ParseParkingTariffs(JToken? JSON)
        {

            var tariffs = new List<ParkingTariff>();

            if (JSON is JArray array)
                foreach (var tariffJSON in array.OfType<JObject>())
                    if (ParkingTariff.TryParse(tariffJSON, out var tariff))
                        tariffs.Add(tariff!);

            return tariffs;

        }

        #endregion

        #region ParseEVSEs          (JSON)

        internal static List<EVSE> ParseEVSEs(JToken? JSON)
        {

            var evses = new List<EVSE>();

            if (JSON is JArray array)
                foreach (var evseJSON in array.OfType<JObject>())
                    if (EVSE.TryParse(evseJSON, out var evse))
                        evses.Add(evse!);

            return evses;

        }

        #endregion

        #region ParseEnergyMeters   (JSON)

        internal static List<EnergyMeter> ParseEnergyMeters(JToken? JSON)
        {

            var energyMeters = new List<EnergyMeter>();

            if (JSON is JArray array)
                foreach (var energyMeterJSON in array.OfType<JObject>())
                    if (EnergyMeter.TryParse(energyMeterJSON, out var energyMeter))
                        energyMeters.Add(energyMeter!);

            return energyMeters;

        }

        #endregion

    }

}
