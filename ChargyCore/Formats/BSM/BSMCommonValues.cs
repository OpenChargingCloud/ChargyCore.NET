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

namespace cloud.charging.open.chargy.Formats.BSM
{

    /// <summary>
    /// Everything a sequence of BSM snapshots has to agree about, taken from the
    /// first of them.
    /// </summary>
    public class BSMCommonValues
    {

        #region Properties

        /// <summary>
        /// The JSON-LD context every snapshot declares.
        /// </summary>
        public String   Context                     { get; init; } = "";

        /// <summary>
        /// The firmware version of the meter.
        /// </summary>
        public String   MeterFirmwareVersion        { get; init; } = "";

        /// <summary>
        /// The public key of the meter.
        /// </summary>
        public String   MeterPublicKey              { get; init; } = "";

        /// <summary>
        /// The identification of the meter.
        /// </summary>
        public String   MeterId                     { get; init; } = "";

        /// <summary>
        /// The manufacturer of the meter.
        /// </summary>
        public String   MeterManufacturer           { get; init; } = "";

        /// <summary>
        /// The type of the meter.
        /// </summary>
        public String   MeterType                   { get; init; } = "";

        /// <summary>
        /// The contract the charging session was authorized with.
        /// </summary>
        public String   ContractId                  { get; init; } = "";

        /// <summary>
        /// The kind of contract, e.g. "rfid".
        /// </summary>
        public String?  ContractType                { get; init; }

        /// <summary>
        /// The OBIS code of the energy reading.
        /// </summary>
        public String   MeasurandId                 { get; init; } = "";

        /// <summary>
        /// The name of the energy reading.
        /// </summary>
        public String   MeasurandName               { get; init; } = "";

        /// <summary>
        /// The power of ten the readings are scaled by.
        /// </summary>
        public Int32?   Scale                       { get; init; }

        /// <summary>
        /// The unit of the readings.
        /// </summary>
        public String   Unit                        { get; init; } = "";

        /// <summary>
        /// The unit as a DLMS/COSEM code.
        /// </summary>
        public Int32?   UnitEncoded                 { get; init; }

        /// <summary>
        /// How the readings are encoded.
        /// </summary>
        public String?  ValueType                   { get; init; }

        /// <summary>
        /// An optional display scaling.
        /// </summary>
        public String   DisplayPrefix               { get; init; } = "";

        /// <summary>
        /// An optional number of decimal places to display.
        /// </summary>
        public Int32?   DisplayPrecision            { get; init; }

        /// <summary>
        /// The software version of the charging station, as the header states it.
        /// </summary>
        public String?  ChargePointSoftwareVersion  { get; init; }

        /// <summary>
        /// The meter identification the meter itself signed; filled while walking the snapshots.
        /// </summary>
        public String?  MA1            { get; set; }

        /// <summary>
        /// How often the clock was set; filled while walking the snapshots.
        /// </summary>
        public Int64    EpochSetCnt    { get; set; } = -1;

        /// <summary>
        /// When the clock was last set; filled while walking the snapshots.
        /// </summary>
        public Int64    EpochSetOS     { get; set; } = -1;

        #endregion

        #region (static) From(FirstMeterValue, I18N, Errors)

        /// <summary>
        /// Take from the first snapshot everything the others have to agree about.
        ///
        /// A missing mandatory field is recorded as an error rather than thrown:
        /// the caller counts them, and the count is what tells an EV driver
        /// whether this is a broken BSM record or not a BSM record at all.
        /// </summary>
        /// <param name="FirstMeterValue">The first signed meter value.</param>
        /// <param name="I18N">The dictionary used to describe what went wrong.</param>
        /// <param name="Errors">Where to record what is missing.</param>
        public static BSMCommonValues From(JObject         FirstMeterValue,
                                           I18NDictionary  I18N,
                                           List<Error>     Errors)
        {

            void Missing(String MessageKey)
                => Errors.Add(new Error(I18N.GetMultilanguageTextWithParameter(MessageKey, 1)));

            if (BSMFormat.Text(FirstMeterValue, "@context") is null)
                Missing("MissingOrInvalid_SignedMeterValue_JSONContextP");

            #region The meter

            var meterInfo = BSMFormat.Object(FirstMeterValue, "meterInfo");

            if (meterInfo is null)
                Missing("MissingOrInvalid_SignedMeterValue_MeterInfoP");

            else
            {
                if (BSMFormat.Text(meterInfo, "firmwareVersion") is null)  Missing("MissingOrInvalid_SignedMeterValue_MeterInfo_FirmwareVersionP");
                if (BSMFormat.Text(meterInfo, "publicKey")       is null)  Missing("MissingOrInvalid_SignedMeterValue_MeterInfo_PublicKeyP");
                if (BSMFormat.Text(meterInfo, "meterId")         is null)  Missing("MissingOrInvalid_SignedMeterValue_MeterInfo_MeterIdP");
                if (BSMFormat.Text(meterInfo, "manufacturer")    is null)  Missing("MissingOrInvalid_SignedMeterValue_MeterInfo_ManufacturerP");
                if (BSMFormat.Text(meterInfo, "type")            is null)  Missing("MissingOrInvalid_SignedMeterValue_MeterInfo_TypeP");
            }

            #endregion

            #region The contract

            var contract = BSMFormat.Object(FirstMeterValue, "contract");

            if (contract is null)
                Missing("MissingOrInvalid_SignedMeterValue_ContractP");

            else if (BSMFormat.Text(contract, "id") is null)
                Missing("MissingOrInvalid_SignedMeterValue_Contract_IdP");

            #endregion

            #region What was measured

            var value          = BSMFormat.Object(FirstMeterValue, "value");
            var measurand      = BSMFormat.Object(value, "measurand");
            var measuredValue  = BSMFormat.Object(value, "measuredValue");

            if (value is null)
                Missing("MissingOrInvalid_SignedMeterValue_ValueP");

            else
            {

                if (measurand is null)
                    Missing("MissingOrInvalid_SignedMeterValue_MeasurandP");

                else
                {
                    if (BSMFormat.Text(measurand, "id")   is null)  Missing("MissingOrInvalid_Measurand_IdentificationP");
                    if (BSMFormat.Text(measurand, "name") is null)  Missing("MissingOrInvalid_Measurand_NameP");
                }

                if (measuredValue is null)
                    Missing("MissingOrInvalid_SignedMeterValue_MeasuredValueP");

            }

            #endregion

            var displayedFormat = BSMFormat.Object(value, "displayedFormat");
            var chargePoint     = BSMFormat.Object(FirstMeterValue, "chargePoint");

            return new BSMCommonValues {

                       Context                     = BSMFormat.Text(FirstMeterValue, "@context")        ?? "",

                       MeterFirmwareVersion        = BSMFormat.Text(meterInfo,       "firmwareVersion")  ?? "",
                       MeterPublicKey              = BSMFormat.Text(meterInfo,       "publicKey")        ?? "",
                       MeterId                     = BSMFormat.Text(meterInfo,       "meterId")          ?? "",
                       MeterManufacturer           = BSMFormat.Text(meterInfo,       "manufacturer")     ?? "",
                       MeterType                   = BSMFormat.Text(meterInfo,       "type")             ?? "",

                       ContractId                  = BSMFormat.Text(contract,        "id")               ?? "",
                       ContractType                = BSMFormat.Text(contract,        "type"),

                       MeasurandId                 = BSMFormat.Text(measurand,       "id")               ?? "",
                       MeasurandName               = BSMFormat.Text(measurand,       "name")             ?? "",

                       Scale                       = (Int32?) BSMFormat.Number(measuredValue,   "scale"),
                       Unit                        = BSMFormat.Text  (measuredValue,   "unit")           ?? "",
                       UnitEncoded                 = (Int32?) BSMFormat.Number(measuredValue,   "unitEncoded"),
                       ValueType                   = BSMFormat.Text  (measuredValue,   "valueType"),

                       DisplayPrefix               = BSMFormat.Text  (displayedFormat, "prefix")         ?? "",
                       DisplayPrecision            = (Int32?) BSMFormat.Number(displayedFormat, "precision"),

                       ChargePointSoftwareVersion  = BSMFormat.Text  (chargePoint,     "softwareVersion")

                   };

        }

        #endregion

    }

}
