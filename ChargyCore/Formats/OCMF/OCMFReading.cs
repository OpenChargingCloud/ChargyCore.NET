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
    /// One reading of an OCMF document.
    /// </summary>
    /// <param name="Timestamp">When the meter read this value.</param>
    /// <param name="Value">What it read.</param>
    /// <param name="OBIS">Which register it read, as an OBIS code.</param>
    /// <param name="Unit">The unit of the value.</param>
    /// <param name="CurrentType">Whether the charging was AC or DC.</param>
    /// <param name="TimeSync">How far the meter's clock can be trusted.</param>
    /// <param name="Transaction">Where in the charging session the reading was taken.</param>
    /// <param name="ErrorIndex">An error index, as OCMF 0.1 wrote it.</param>
    /// <param name="ErrorFlags">Error flags, as OCMF 1.x writes them.</param>
    /// <param name="CumulatedLoss">The energy compensated for the charging cable so far.</param>
    /// <param name="Status">The status word of the energy meter.</param>
    internal readonly record struct OCMFReading(String    Timestamp,
                                                Decimal   Value,
                                                String    OBIS,
                                                String    Unit,
                                                String?   CurrentType,
                                                String?   TimeSync       = null,
                                                String?   Transaction    = null,
                                                Decimal?  ErrorIndex     = null,
                                                String?   ErrorFlags     = null,
                                                Decimal?  CumulatedLoss  = null,
                                                String?   Status         = null);

}
