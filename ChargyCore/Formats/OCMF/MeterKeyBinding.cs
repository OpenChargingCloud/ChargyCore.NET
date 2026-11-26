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
    /// A meter key an authorized caller vouches for, bound to the EVSE and the
    /// meter it measures with.
    ///
    /// The caller verifies its own trust evidence — a roaming network's key
    /// statements, say — before it builds one. Nothing in a charge transparency
    /// file can make one: importing JSON that carries these fields never grants
    /// any trust.
    /// </summary>
    /// <param name="EVSEId">The EVSE the key measures for.</param>
    /// <param name="ChargingStationId">The charging station of that EVSE.</param>
    /// <param name="MeterId">The meter's identifier in the roaming network.</param>
    /// <param name="MeterSerialNumber">The serial number the meter signs its readings with, OCMF "MS".</param>
    /// <param name="Key">The key.</param>
    /// <param name="Evidence">Where the binding comes from, and how long it may be relied on.</param>
    public sealed record MeterKeyBinding(String                   EVSEId,
                                         String                   ChargingStationId,
                                         String                   MeterId,
                                         String                   MeterSerialNumber,
                                         AuthorizedMeterKey       Key,
                                         MeterKeyBindingEvidence  Evidence);

}
