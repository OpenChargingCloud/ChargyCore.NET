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

namespace cloud.charging.open.chargy.Formats.OCMF
{

    /// <summary>
    /// Everything an OCMF payload states that a charge transparency record has no
    /// field of its own for.
    ///
    /// A charge transparency record is deliberately format-agnostic: it says which
    /// meter measured what, when, and whether the signature holds. OCMF says more
    /// than that — which gateway relayed the readings, what the meter's firmware
    /// version is, which tariff text was signed alongside them — and none of it is
    /// noise. It is what an EV driver would have to be shown to check the receipt
    /// against the standard rather than against Chargy's summary of it.
    /// </summary>
    public class OCMFInfo
    {

        #region Properties

        /// <summary>
        /// The OCMF version the document declares, OCMF "FV".
        /// </summary>
        public String?           FormatVersion                    { get; init; }

        /// <summary>
        /// What the signing gateway calls itself, OCMF "GI" or "VI".
        /// </summary>
        public String?           GatewayInformation               { get; init; }

        /// <summary>
        /// The serial number of the gateway, OCMF "GS".
        /// </summary>
        public String?           GatewaySerial                    { get; init; }

        /// <summary>
        /// The software version of the gateway, OCMF "GV" or "VV".
        /// </summary>
        public String?           GatewayVersion                   { get; init; }

        /// <summary>
        /// The manufacturer of the energy meter, OCMF "MV".
        /// </summary>
        public String?           MeterVendor                      { get; init; }

        /// <summary>
        /// The model of the energy meter, OCMF "MM".
        /// </summary>
        public String?           MeterModel                       { get; init; }

        /// <summary>
        /// The serial number of the energy meter, OCMF "MS".
        /// </summary>
        public String?           MeterSerial                      { get; init; }

        /// <summary>
        /// The firmware version of the energy meter, OCMF "MF".
        /// </summary>
        public String?           MeterFirmware                    { get; init; }

        /// <summary>
        /// The tariff, as free text, OCMF "TT".
        /// </summary>
        public String?           TariffText                       { get; init; }

        /// <summary>
        /// What the tariff text means, when it is a Bonn tariff.
        /// </summary>
        public OCMFBonnTariff?   TariffTextInterpretation         { get; init; }

        /// <summary>
        /// The firmware version of the charging controller, OCMF "CF".
        /// </summary>
        public String?           ControllerFirmwareVersion        { get; init; }

        /// <summary>
        /// What the meter compensates for the charging cable, OCMF "LC".
        /// </summary>
        public OCMFLossCompensation?  LossCompensation            { get; init; }

        /// <summary>
        /// How the charge point identification is to be read, OCMF "CT".
        /// </summary>
        public String?           ChargePointIdentificationType    { get; init; }

        /// <summary>
        /// The identification of the charge point, OCMF "CI".
        /// </summary>
        public String?           ChargePointIdentification        { get; init; }

        #endregion


        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this OCMF information.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            void Add(String Name, String? Value)
            {
                if (Value is not null)
                    json.Add(new JProperty(Name, Value));
            }

            Add("formatVersion",                  FormatVersion);
            Add("gatewayInformation",             GatewayInformation);
            Add("gatewaySerial",                  GatewaySerial);
            Add("gatewayVersion",                 GatewayVersion);
            Add("meterVendor",                    MeterVendor);
            Add("meterModel",                     MeterModel);
            Add("meterSerial",                    MeterSerial);
            Add("meterFirmware",                  MeterFirmware);
            Add("tariffText",                     TariffText);

            if (TariffTextInterpretation is not null)
                json.Add(new JProperty("tariffTextInterpretation",  TariffTextInterpretation.ToJSON()));

            Add("controllerFirmwareVersion",      ControllerFirmwareVersion);

            if (LossCompensation         is not null)
                json.Add(new JProperty("lossCompensation",          LossCompensation.        ToJSON()));

            Add("chargePointIdentificationType",  ChargePointIdentificationType);
            Add("chargePointIdentification",      ChargePointIdentification);

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this OCMF information.
        /// </summary>
        public override String ToString()

            => $"OCMF {FormatVersion ?? "?"}: {MeterVendor} {MeterModel} {MeterSerial}";

        #endregion


    }

}
