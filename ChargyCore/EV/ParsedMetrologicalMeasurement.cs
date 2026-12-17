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

using org.GraphDefined.Vanaheimr.Illias;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

#endregion

namespace cloud.charging.open.chargy.EV
{

    /// <summary>
    /// A Metrological Text measurement, e.g. "(48210.000 ±0.190) kWh, k=2",
    /// read into an exact magnitude in its unprefixed unit and, for energy,
    /// into exact joules.
    /// </summary>
    /// <param name="MetrologicalValue">The value as written: magnitude, unit, prefix and stated uncertainty.</param>
    /// <param name="EnergyJoules">The exact active energy in joules, for Wh and J readings only.</param>
    /// <param name="MagnitudeBase">The magnitude in the unprefixed unit, e.g. Wh for kWh.</param>
    /// <param name="UnitId">The numeric identification of a single named unit, or null for a product of units.</param>
    /// <param name="UnitSymbol">The symbol of a single named unit, e.g. "Wh", or null for a product of units.</param>
    public sealed class ParsedMetrologicalMeasurement(MetrologicalValue  MetrologicalValue,
                                                      ExactDecimal?      EnergyJoules,
                                                      ExactDecimal       MagnitudeBase,
                                                      UInt16?            UnitId,
                                                      String?            UnitSymbol)
    {

        #region Properties

        /// <summary>
        /// The value as written: magnitude, unit, prefix and stated uncertainty.
        /// </summary>
        public MetrologicalValue  MetrologicalValue    { get; } = MetrologicalValue;

        /// <summary>
        /// The exact active energy in joules, for Wh and J readings only.
        /// </summary>
        public ExactDecimal?      EnergyJoules         { get; } = EnergyJoules;

        /// <summary>
        /// The magnitude in the unprefixed unit, e.g. Wh for kWh or W for kW.
        /// </summary>
        public ExactDecimal       MagnitudeBase        { get; } = MagnitudeBase;

        /// <summary>
        /// The numeric identification of a single named unit, or null for a product of units.
        /// </summary>
        public UInt16?            UnitId               { get; } = UnitId;

        /// <summary>
        /// The symbol of a single named unit, e.g. "Wh", or null for a product of units.
        /// </summary>
        public String?            UnitSymbol           { get; } = UnitSymbol;

        /// <summary>
        /// The energy in kWh, for Wh and J readings only.
        /// </summary>
        public ExactDecimal?      EnergyKWh
            => EnergyJoules.HasValue
                   ? EnergyQuantities.JoulesToKWh(EnergyJoules.Value)
                   : null;

        #endregion

    }

}
