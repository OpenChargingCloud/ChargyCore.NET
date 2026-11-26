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

namespace cloud.charging.open.chargy.Formats.BSM
{

    /// <summary>
    /// A charging session read out of a sequence of signed BSM snapshots,
    /// together with the meter that signed them.
    ///
    /// The two are handed back separately because they belong in different places
    /// of a charge transparency record: the session under the record, the meter
    /// under the EVSE it is installed in — and only the container knows which EVSE
    /// that is.
    /// </summary>
    public class BSMChargingSession
    {

        /// <summary>
        /// The charging session.
        /// </summary>
        public required ChargingSession  ChargingSession    { get; init; }

        /// <summary>
        /// The energy meter that signed it.
        /// </summary>
        public required EnergyMeter      EnergyMeter        { get; init; }

        /// <summary>
        /// The contract the charging session was authorized with.
        /// </summary>
        public required String           ContractId         { get; init; }

        /// <summary>
        /// The kind of contract, e.g. "rfid".
        /// </summary>
        public          String?          ContractType       { get; init; }

        /// <summary>
        /// Everything inconsistent about the sequence of snapshots.
        /// </summary>
        public required List<Error>      Errors             { get; init; }

        /// <summary>
        /// Everything that looked suspicious about it.
        /// </summary>
        public required List<Warning>    Warnings           { get; init; }

        /// <summary>
        /// The share of the format checks that passed.
        /// </summary>
        public required Double           Certainty          { get; init; }

    }

}
