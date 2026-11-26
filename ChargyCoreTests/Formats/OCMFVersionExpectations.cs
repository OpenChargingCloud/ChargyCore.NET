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

namespace cloud.charging.open.chargy.tests.Formats
{

    /// <summary>
    /// What the reading of one generated OCMF document has to produce.
    /// </summary>
    internal class OCMFVersionExpectations
    {

        #region Properties

        /// <summary>
        /// What the signing gateway calls itself.
        /// </summary>
        public String?   GatewayInformation             { get; init; }

        /// <summary>
        /// The serial number of the gateway.
        /// </summary>
        public String?   GatewaySerial                  { get; init; }

        /// <summary>
        /// The software version of the gateway.
        /// </summary>
        public String?   GatewayVersion                 { get; init; }

        /// <summary>
        /// The manufacturer of the energy meter.
        /// </summary>
        public String?   MeterVendor                    { get; init; }

        /// <summary>
        /// The model of the energy meter.
        /// </summary>
        public String?   MeterModel                     { get; init; }

        /// <summary>
        /// The serial number of the energy meter.
        /// </summary>
        public String?   MeterSerial                    { get; init; }

        /// <summary>
        /// The firmware version of the energy meter.
        /// </summary>
        public String?   MeterFirmware                  { get; init; }

        /// <summary>
        /// Whether the driver's identification was present and complete.
        /// </summary>
        public Boolean?  IdentificationStatus           { get; init; }

        /// <summary>
        /// The meter's own word for that, where it wrote one.
        /// </summary>
        public String?   IdentificationStatusText       { get; init; }

        /// <summary>
        /// How the identification was assured.
        /// </summary>
        public String?   IdentificationLevel            { get; init; }

        /// <summary>
        /// How the driver identified themselves.
        /// </summary>
        public String?   IdentificationType             { get; init; }

        /// <summary>
        /// What they identified themselves with.
        /// </summary>
        public String?   IdentificationData             { get; init; }

        /// <summary>
        /// The tariff, as free text.
        /// </summary>
        public String?   TariffText                     { get; init; }

        /// <summary>
        /// Which Bonn profile that text follows.
        /// </summary>
        public String?   TariffProfile                  { get; init; }

        /// <summary>
        /// The firmware version of the charging controller.
        /// </summary>
        public String?   ControllerFirmwareVersion      { get; init; }

        /// <summary>
        /// The name of the cable loss compensation.
        /// </summary>
        public String?   LossCompensationName           { get; init; }

        /// <summary>
        /// The identification of the cable loss compensation.
        /// </summary>
        public Int64?    LossCompensationId             { get; init; }

        /// <summary>
        /// The resistance the meter compensates for.
        /// </summary>
        public Decimal?  LossCompensationOhms           { get; init; }

        /// <summary>
        /// How the charge point identification is to be read.
        /// </summary>
        public String?   ChargePointIdentificationType  { get; init; }

        /// <summary>
        /// The identification of the charge point.
        /// </summary>
        public String?   ChargePointIdentification      { get; init; }

        /// <summary>
        /// The identification of the charging station, where the document names one.
        /// </summary>
        public String?   ChargingStationId              { get; init; }

        /// <summary>
        /// The identification of the EVSE, where the document names one.
        /// </summary>
        public String?   EVSEId                         { get; init; }

        /// <summary>
        /// The identification of the connector, where the document names one.
        /// </summary>
        public String?   ConnectorId                    { get; init; }

        /// <summary>
        /// The pagination counter.
        /// </summary>
        public UInt64    Pagination                     { get; init; }

        /// <summary>
        /// The OBIS code of the readings.
        /// </summary>
        public String?   OBIS                           { get; init; }

        /// <summary>
        /// The unit of the readings.
        /// </summary>
        public String?   Unit                           { get; init; }

        /// <summary>
        /// When the first reading was taken.
        /// </summary>
        public String?   BeginTimestamp                 { get; init; }

        /// <summary>
        /// When the last reading was taken.
        /// </summary>
        public String?   EndTimestamp                   { get; init; }

        /// <summary>
        /// The first reading.
        /// </summary>
        public Decimal   BeginValue                     { get; init; }

        /// <summary>
        /// The last reading.
        /// </summary>
        public Decimal   EndValue                       { get; init; }

        /// <summary>
        /// The energy compensated for the cable by the end.
        /// </summary>
        public Decimal?  CumulatedLoss                  { get; init; }

        /// <summary>
        /// The error index, as OCMF 0.1 wrote it.
        /// </summary>
        public Int64?    ErrorIndex                     { get; init; }

        #endregion

    }

}
