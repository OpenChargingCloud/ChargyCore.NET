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

namespace cloud.charging.open.chargy.Formats
{

    /// <summary>
    /// Every energy meter of a charge transparency record, by identification.
    ///
    /// A meter may be declared at any level — on an operator, on a pool, on a
    /// station or on an EVSE — and the same meter regularly appears more than
    /// once: a record merged from several files declares it in each of them, and
    /// often only one of those declarations carries the public key. So the index
    /// keeps every declaration, and a lookup prefers one with public keys.
    ///
    /// Two declarations of one meter with different public keys are a different
    /// matter. Taking either would let whoever added the second one decide which
    /// key a signature is checked against, so such a meter is reported as
    /// conflicting and not found at all.
    /// </summary>
    public sealed class EnergyMeterIndex
    {

        #region Data

        private readonly List<EnergyMeter>  meters               = [];
        private readonly HashSet<String>    conflictingMeterIds  = new (StringComparer.Ordinal);

        #endregion

        #region Properties

        /// <summary>
        /// Every meter declaration, in the order the record holds them.
        /// </summary>
        public IReadOnlyList<EnergyMeter>  Meters
            => meters;

        /// <summary>
        /// The identifications of the meters declared with conflicting public keys.
        /// </summary>
        public IReadOnlyCollection<String>  ConflictingMeterIds
            => conflictingMeterIds;

        #endregion


        #region (static) Of(Record)

        /// <summary>
        /// Index every energy meter declared in the given record.
        /// </summary>
        /// <param name="Record">A charge transparency record.</param>
        public static EnergyMeterIndex Of(ChargeTransparencyRecord Record)
        {

            var index = new EnergyMeterIndex();

            void FromChargingStation(ChargingStation ChargingStation)
            {

                foreach (var meter in ChargingStation.EnergyMeters)
                    index.Add(meter);

                foreach (var evse in ChargingStation.EVSEs)
                    foreach (var meter in evse.EnergyMeters)
                        index.Add(meter);

            }

            foreach (var chargingStationOperator in Record.ChargingStationOperators)
            {

                foreach (var chargingPool in chargingStationOperator.ChargingPools)
                    foreach (var chargingStation in chargingPool.ChargingStations)
                        FromChargingStation(chargingStation);

                foreach (var chargingStation in chargingStationOperator.ChargingStations)
                    FromChargingStation(chargingStation);

            }

            foreach (var chargingPool in Record.ChargingPools)
                foreach (var chargingStation in chargingPool.ChargingStations)
                    FromChargingStation(chargingStation);

            foreach (var chargingStation in Record.ChargingStations)
                FromChargingStation(chargingStation);

            return index;

        }

        #endregion

        #region Add(Meter)

        /// <summary>
        /// Add a meter declaration, noting a conflict when the same meter was
        /// declared before with different public keys.
        ///
        /// A declaration without public keys never conflicts: it says nothing
        /// about the key, so it cannot contradict one.
        /// </summary>
        /// <param name="Meter">An energy meter.</param>
        public void Add(EnergyMeter Meter)
        {

            var incomingKeys = FingerprintOf(Meter);

            if (incomingKeys.Length > 0)
                foreach (var existing in meters)
                {

                    if (existing.Id != Meter.Id)
                        continue;

                    var existingKeys = FingerprintOf(existing);

                    if (existingKeys.Length > 0 && existingKeys != incomingKeys)
                    {
                        conflictingMeterIds.Add(Meter.Id);
                        break;
                    }

                }

            meters.Add(Meter);

        }

        #endregion

        #region Get(MeterId)

        /// <summary>
        /// The energy meter with the given identification, preferring a
        /// declaration that carries public keys; or null when there is none, or
        /// when its declarations conflict.
        /// </summary>
        /// <param name="MeterId">The identification of an energy meter.</param>
        public EnergyMeter? Get(String MeterId)
        {

            if (conflictingMeterIds.Contains(MeterId))
                return null;

            return meters.FirstOrDefault(meter => meter.Id == MeterId && meter.PublicKeys.Count > 0)
                ?? meters.FirstOrDefault(meter => meter.Id == MeterId);

        }

        #endregion

        #region (private, static) FingerprintOf(Meter)

        /// <summary>
        /// The public keys of a meter in a form two declarations can be compared
        /// by: algorithm and lower case value without whitespace, sorted, so that
        /// the same keys in another order or spelling are the same keys.
        /// </summary>
        /// <param name="Meter">An energy meter.</param>
        private static String FingerprintOf(EnergyMeter Meter)

            => String.Join(";",
                   Meter.PublicKeys.
                         Select (publicKey => $"{publicKey.Algorithm?.Name}|{WhitespaceRegex.Replace(publicKey.Value, "").ToLowerInvariant()}").
                         Order  (StringComparer.Ordinal)
               );

        private static readonly System.Text.RegularExpressions.Regex WhitespaceRegex = new (@"\s+");

        #endregion

    }

}
