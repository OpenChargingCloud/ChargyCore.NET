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

using org.GraphDefined.Vanaheimr.Illias;
using org.GraphDefined.Vanaheimr.Aegir;

using cloud.charging.open.chargy.IO;
using cloud.charging.open.chargy.Formats.ChargeIT;
using cloud.charging.open.chargy.Formats.OCMF;

#endregion

namespace cloud.charging.open.chargy.Formats.OCPI
{

    /// <summary>
    /// The OCPI charge transparency container.
    ///
    /// Two shapes travel under this name. The older one is a thin envelope around
    /// signed OCMF documents — "encoding_method", "public_key", "signed_values" —
    /// plus what the roaming protocol knows and the signed data does not: which
    /// EVSE was used, where it stands, and what kind of meter is installed there.
    /// Every entry is verified, and all of them must be complete documents of one
    /// charging session (ChargyCore.TS d83e637).
    ///
    /// The newer one declares itself as "ocpi-2.1". Its nested objects are
    /// validated before anything is dispatched, only the chargeIT BSM profiles and
    /// Alfen are accepted by their exact names, and the wrapper, which has no
    /// authenticated operator identity or keys, is given none.
    ///
    /// The interesting part is the meter. The container describes it and so does
    /// the signed payload, and the two are not equal: what the meter signed about
    /// itself wins, and the container may only fill the gaps. OCMF has no field
    /// for a manufacturer's web address or a hardware revision, so those can only
    /// come from the container — while its idea of the model must never override
    /// the signed one.
    /// </summary>
    /// <param name="I18N">The dictionary used to describe what went wrong.</param>
    /// <param name="OCMF">The OCMF format, which reads the signed values.</param>
    /// <param name="ChargeIT">The chargeIT container, which reads the BSM and Alfen values of "ocpi-2.1".</param>
    public class OCPIFormat(I18NDictionary     I18N,
                            OCMFFormat?        OCMF      = null,
                            ChargeITContainer? ChargeIT  = null) : IJSONChargeTransparencyFormat
    {

        #region Data

        /// <summary>
        /// The JSON-LD context of the newer OCPI container.
        /// </summary>
        public const String ContainerContext = "https://open.charging.cloud/contexts/ocpi-2.1";

        private readonly I18NDictionary      i18n      = I18N;
        private readonly OCMFFormat?         ocmf      = OCMF;
        private readonly ChargeITContainer?  chargeIT  = ChargeIT;

        #endregion

        #region Properties

        /// <summary>
        /// The name of the data format.
        /// </summary>
        public String Name
            => "OCPI";

        #endregion


        #region TryParseJSON(JSON)

        /// <summary>
        /// Try to read a charge transparency record from an OCPI container.
        /// </summary>
        /// <param name="JSON">A JSON object.</param>
        public Object TryParseJSON(JObject JSON)
        {

            try
            {

                var context = Text(JSON, "@context")?.Trim() ?? "";

                // Only a missing or textual context may stand for the older
                // envelope; null, an array or an object do not (ChargyCore.TS d83e637).
                if (context.Length == 0 &&
                   (JSON.Property("@context") is null || JSON["@context"]!.Type == JTokenType.String))
                {
                    return ParseOldContainer(JSON);
                }

                if (context == ContainerContext)
                    return ParseOCPI21Container(JSON);

                return Invalid("No chargeIT charge transparency record");

            }
            catch (Exception exception)
            {
                return new SessionCryptoResult(
                           SessionVerificationResult.InvalidSessionFormat,
                           i18n.GetMultilanguageText($"Exception occured: {exception.Message}"),
                           Exception: exception
                       );
            }

        }

        #endregion


        #region (private) ParseOldContainer(JSON)

        /// <summary>
        /// Read the older OCPI envelope, which carries a single signed meter value.
        /// </summary>
        /// <param name="JSON">A JSON object.</param>
        private Object ParseOldContainer(JObject JSON)
        {

            var errors = new List<Error>();

            var encodingMethod  = Text(JSON, "encoding_method");
            var publicKey       = Text(JSON, "public_key");
            var signedValues    = JSON["signed_values"] as JArray;

            if (encodingMethod is null || encodingMethod.Length == 0)
                errors.Add(new Error(i18n.GetMultilanguageText("MissingOrInvalidEncodingMethod")));

            if (publicKey      is null || publicKey.Trim().Length == 0)
                errors.Add(new Error(i18n.GetMultilanguageText("MissingOrInvalidPublicKey")));

            if (signedValues   is null)
                errors.Add(new Error(i18n.GetMultilanguageText("MissingOrInvalidSignedValues")));

            if (errors.Count > 0)
            {

                var result = new SessionCryptoResult(SessionVerificationResult.InvalidSessionFormat);

                foreach (var error in errors)
                    result.AddError(error);

                return result;

            }

            #region Only OCMF is carried this way, and every entry must be one complete document

            // Every signed value is verified, not only the first, and all of them
            // must be complete OCMF documents of one charging session: a prefix is
            // never silently returned (ChargyCore.TS d83e637).
            var documents = signedValues!.
                                Select(value => Text(value as JObject, "signed_data") ?? "").
                                ToArray();

            if (encodingMethod != "OCMF"  ||
                documents.Length == 0     ||
                documents.Any(document => document.Trim().Length == 0))
            {
                return Invalid("No chargeIT charge transparency record");
            }

            if (ocmf is null)
                return Unsupported();

            #endregion

            return ocmf.TryParse(
                       documents,
                       publicKey!,
                       null,
                       BuildContainerInfos(JSON),
                       ExactEnvelope: true
                   );

        }

        #endregion

        #region (private) ParseOCPI21Container(JSON)

        /// <summary>
        /// Read an "ocpi-2.1" container (ChargyCore.TS d83e637).
        ///
        /// Every nested object is validated before anything is dispatched, and the
        /// signed meter values are only read when no error was found. Only the
        /// chargeIT BSM profiles and Alfen are accepted, by their exact names. The
        /// wrapper has no authenticated operator identity or keys, so none is
        /// invented for it.
        /// </summary>
        /// <param name="JSON">A JSON object.</param>
        private Object ParseOCPI21Container(JObject JSON)
        {

            const Int32 numberOfFormatChecks = 81;

            var errors           = new List<Error>();
            var secondaryErrors  = 0;

            void Fail(String MessageKey)
                => errors.Add(new Error(i18n.GetMultilanguageText(MessageKey)));

            void FailP(String MessageKey)
                => errors.Add(new Error(i18n.GetMultilanguageTextWithParameter(MessageKey, 1)));

            Double Certainty()
                => Math.Max(0, (numberOfFormatChecks - errors.Count - secondaryErrors) / (Double) numberOfFormatChecks);

            try
            {

                var chargePointInfo      = JSON["chargePointInfo"]              as JObject;
                var placeInfo            = chargePointInfo?["placeInfo"]        as JObject;
                var geoLocation          = placeInfo?["geoLocation"]            as JObject;
                var address              = placeInfo?["address"]                as JObject;
                var chargingStationInfo  = JSON["chargingStationInfo"]          as JObject;
                var meterInfo            = JSON["meterInfo"]                    as JObject;
                var connectorInfo        = JSON["connectorInfo"]                as JObject;
                var chargingCostsInfo    = JSON["chargingCostsInfo"]            as JObject;
                var signedMeterValues    = JSON["signedMeterValues"];

                foreach (var (container, fields) in new (JObject?, String[])[] {
                             (JSON,               [ "meterInfo", "connectorInfo", "chargingCostsInfo" ]),
                             (chargingCostsInfo,  [ "reservation", "energy", "time", "idle", "flat" ])
                         })
                {
                    foreach (var field in fields)
                        if (container?.Property(field) is JProperty property && property.Value is not JObject)
                            Fail("Invalid OCPI object: " + field);
                }

                if (!IsString(JSON["@id"]))
                    Fail("Missing or invalid charge transparency record identification!");

                #region chargePointInfo

                if (chargePointInfo is null)
                {
                    Fail("MissingOrInvalidChargePointInfo");
                    secondaryErrors += 19;
                }
                else
                {

                    if (!IsString(chargePointInfo["evseId"]))
                        Fail("MissingOrInvalidEVSEIdentification");

                    if (placeInfo is null)
                    {
                        Fail("MissingOrInvalidPlaceInfo");
                        secondaryErrors += 8;
                    }
                    else
                    {

                        if (geoLocation is null)
                        {
                            Fail("MissingOrInvalidGeoLocation");
                            secondaryErrors += 2;
                        }
                        else
                        {
                            if (!IsNumber(geoLocation["lat"]))  Fail("MissingOrInvalidGeoLocationLatitude");
                            if (!IsNumber(geoLocation["lon"]))  Fail("MissingOrInvalidGeoLocationLongitude");
                        }

                        if (address is null)
                        {
                            Fail("MissingOrInvalidAddress");
                            secondaryErrors += 4;
                        }
                        else
                        {
                            if (!IsString(address["street"]))   Fail("MissingOrInvalidAddressStreetName");
                            if (!IsString(address["zipCode"]))  Fail("MissingOrInvalidAddressZIPCode");
                            if (!IsString(address["town"]))     Fail("MissingOrInvalidAddressCityName");
                            // A missing country defaults to "".
                            if (!IsString(address["country"]) && !IsMissing(address["country"]))
                                Fail("MissingOrInvalidAddressCountryName");
                        }

                    }

                }

                #endregion

                #region chargingStationInfo

                if (chargingStationInfo is null)
                {
                    Fail("MissingOrInvalidChargingStationInfo");
                    secondaryErrors += 5;
                }
                else
                {

                    var info = chargingStationInfo;

                    if (!IsOptionalString(info["manufacturer"]))               Fail("Invalid charging station manufacturer!");
                    if (!IsOptionalString(info["type"]))                       Fail("Invalid charging station type!");
                    if (!IsOptionalString(info["serialNumber"]))               Fail("Invalid charging station serial number!");
                    if (!IsOptionalString(info["controllerSoftwareVersion"]))  Fail("Invalid charging station controller software version!");
                    if (!IsOptionalString(info["compliance"]))                 Fail("Invalid charging station compliance!");
                    if (!IsOptionalURL   (info["complianceURL"]))              Fail("Invalid charging station compliance URL!");
                    if (!IsOptionalString(info["conformity"]))                 Fail("Invalid charging station conformity!");
                    if (!IsOptionalURL   (info["conformityURL"]))              Fail("Invalid charging station conformity URL!");
                    if (!IsOptionalURL   (info["conformityCertificateId"]))    Fail("Invalid charging station conformity certificate identification!");
                    if (!IsOptionalString(info["calibration"]))                Fail("Invalid charging station calibration!");
                    if (!IsOptionalURL   (info["calibrationURL"]))             Fail("Invalid charging station calibration URL!");
                    if (!IsOptionalURL   (info["calibrationCertificateId"]))   Fail("Invalid charging station calibration certificate identification!");

                }

                #endregion

                #region meterInfo and connectorInfo

                if (meterInfo is not null)
                {
                    if (!IsOptionalString(meterInfo["meterId"]))            FailP("MissingOrInvalid_SignedMeterValue_MeterInfo_MeterIdP");
                    if (!IsOptionalString(meterInfo["manufacturer"]))       FailP("MissingOrInvalid_SignedMeterValue_MeterInfo_ManufacturerP");
                    if (!IsOptionalString(meterInfo["manufacturerURL"]))    FailP("MissingOrInvalid_SignedMeterValue_MeterInfo_ManufacturerP");
                    if (!IsOptionalString(meterInfo["model"]))              FailP("MissingOrInvalid_SignedMeterValue_MeterInfo_ManufacturerP");
                    if (!IsOptionalString(meterInfo["modelURL"]))           FailP("MissingOrInvalid_SignedMeterValue_MeterInfo_ManufacturerP");
                    if (!IsOptionalString(meterInfo["firmwareVersion"]))    FailP("MissingOrInvalid_SignedMeterValue_MeterInfo_FirmwareVersionP");
                    if (!IsOptionalString(meterInfo["hardwareVersion"]))    FailP("MissingOrInvalid_SignedMeterValue_MeterInfo_FirmwareVersionP");
                    if (!IsOptionalString(meterInfo["publicKey"]))          FailP("MissingOrInvalid_SignedMeterValue_MeterInfo_PublicKeyP");
                    if (!IsOptionalString(meterInfo["publicKeyFormat"]))    FailP("MissingOrInvalid_SignedMeterValue_MeterInfo_PublicKeyP");
                    if (!IsOptionalString(meterInfo["publicKeyEncoding"]))  FailP("MissingOrInvalid_SignedMeterValue_MeterInfo_PublicKeyP");
                    if (!IsOptionalString(meterInfo["signatureFormat"]))    FailP("MissingOrInvalid_SignedMeterValue_MeterInfo_PublicKeyP");
                    if (!IsOptionalString(meterInfo["signatureEncoding"]))  FailP("MissingOrInvalid_SignedMeterValue_MeterInfo_PublicKeyP");
                }

                if (connectorInfo is not null)
                {
                    if (!IsOptionalString(connectorInfo["type"]))    FailP("MissingOrInvalid_SignedMeterValue_MeterInfo_MeterIdP");
                    if (!IsOptionalString(connectorInfo["losses"]))  FailP("MissingOrInvalid_SignedMeterValue_MeterInfo_MeterIdP");
                }

                #endregion

                #region chargingCostsInfo

                if (chargingCostsInfo is not null)
                {

                    if (!IsNumber(chargingCostsInfo["total"]))
                        Fail("Missing or invalid total costs within the charging costs!");

                    if (!IsString(chargingCostsInfo["currency"]))
                        Fail("Missing or invalid currency within the charging costs!");

                    foreach (var component in new[] { "reservation", "energy", "time", "idle" })
                        if (chargingCostsInfo[component] is JObject item)
                        {
                            if (!IsNumber(item["cost"]))  Fail($"Missing or invalid {component} cost within the charging costs!");
                            if (!IsString(item["unit"]))  Fail($"Missing or invalid {component} unit within the charging costs!");
                        }

                    if (chargingCostsInfo["flat"] is JObject flat && !IsNumber(flat["cost"]))
                        Fail("Missing or invalid flat cost within the charging costs!");

                }

                #endregion

                #region signedMeterValues, read only when everything else is in order

                if (signedMeterValues is not JArray values || values.Count < 2)
                {
                    Fail("MissingOrInvalidSignedMeterValues");
                    secondaryErrors += 2 * 39;
                }
                else if (errors.Count == 0)
                {

                    static String? ContextOf(JToken? Value)
                        => Text(Value as JObject, "@context")?.Trim() ??
                           Text(Value as JObject, "format")?.  Trim();

                    var context = ContextOf(values[0]);

                    if (values.Any(value => ContextOf(value) != context))
                        return new SessionCryptoResult(
                                   SessionVerificationResult.InvalidSessionFormat,
                                   i18n.GetMultilanguageText("Inconsistent signed meter value format!"),
                                   Certainty: 1
                               );

                    if (chargeIT is null)
                        return Unsupported();

                    var result = chargeIT.TryParseOCPIMeterValues(
                                     context,
                                     values,
                                     Text(chargePointInfo, "evseId") ?? "",
                                     placeInfo,
                                     Text(chargingStationInfo, "controllerSoftwareVersion")
                                 );

                    if (result is not null)
                        return result;

                }

                #endregion

                return Failed(errors, Certainty());

            }
            catch (Exception exception)
            {
                return Failed(
                           errors,
                           Certainty(),
                           i18n.GetMultilanguageText("Exception occured: " + exception.Message),
                           exception
                       );
            }

        }

        #endregion

        #region (private) Failed(Errors, Certainty, Message = null, Exception = null)

        /// <summary>
        /// Report that this is no valid "ocpi-2.1" container, and how close it came.
        /// </summary>
        private static SessionCryptoResult Failed(IEnumerable<Error>  Errors,
                                                  Double              Certainty,
                                                  I18NString?         Message    = null,
                                                  Exception?          Exception  = null)
        {

            var result = new SessionCryptoResult(
                             SessionVerificationResult.InvalidSessionFormat,
                             Message,
                             Certainty:  Certainty,
                             Exception:  Exception
                         );

            foreach (var error in Errors)
                result.AddError(error);

            return result;

        }

        #endregion

        #region (private, static) BuildContainerInfos(JSON)

        /// <summary>
        /// What the OCPI envelope knows and the signed meter value does not.
        /// </summary>
        /// <param name="JSON">A JSON object.</param>
        private static ContainerInfos BuildContainerInfos(JObject JSON)
        {

            var containerInfos  = new ContainerInfos();

            var placeInfo       = JSON["placeInfo"]   as JObject;
            var meterInfo       = JSON["meterInfo"]   as JObject;
            var geoLocation     = placeInfo?["geoLocation"] as JObject;
            var address         = placeInfo?["address"]     as JObject;

            var evseId          = Text(placeInfo, "evseId");

            #region The meter, which the signed payload will override wherever the two overlap

            if (meterInfo is not null)
                containerInfos.EnergyMeter = new EnergyMeter(
                                                 Text(meterInfo, "meterId") ?? "",
                                                 Manufacturer:  new Manufacturer(
                                                                    Text(meterInfo, "manufacturer"),
                                                                    Text(meterInfo, "manufacturerURL")
                                                                ),
                                                 Model:         new DeviceModel(
                                                                    Text(meterInfo, "model"),
                                                                    Text(meterInfo, "modelURL")
                                                                ),
                                                 Hardware:      Text(meterInfo, "hardwareVersion") is String hardwareVersion
                                                                    ? new Hardware(Revision: hardwareVersion)
                                                                    : null,
                                                 Firmware:      Text(meterInfo, "firmwareVersion") is String firmwareVersion
                                                                    ? new Firmware(firmwareVersion)
                                                                    : null
                                             );

            #endregion

            #region ..., and the place, which it never states at all

            if (evseId is not null)
                containerInfos.AddChargingStation(
                    new ChargingStation(
                        ChargeITOperator.ChargingStationIdOf(evseId),
                        Address:      address is not null
                                          ? new Address(
                                                Street:      Text(address, "street"),
                                                PostalCode:  Text(address, "zipCode") ?? "",
                                                City:        Text(address, "town"),
                                                Country:     Text(address, "country") ?? ""
                                            )
                                          : null,
                        GeoLocation:  Number(geoLocation, "lat") is Decimal latitude &&
                                      Number(geoLocation, "lon") is Decimal longitude
                                          ? GeoCoordinate.Create(
                                                Latitude. Parse((Double) latitude),
                                                Longitude.Parse((Double) longitude)
                                            )
                                          : null,
                        EVSEs:        [ new EVSE(evseId) ]
                    )
                );

            #endregion

            return containerInfos;

        }

        #endregion


        #region (private) Invalid    (MessageKey)

        /// <summary>
        /// Report that the data is not a valid OCPI container.
        /// </summary>
        /// <param name="MessageKey">The i18n key of the reason.</param>
        private SessionCryptoResult Invalid(String MessageKey)

            => new (
                   SessionVerificationResult.InvalidSessionFormat,
                   i18n.GetMultilanguageText(MessageKey)
               );

        #endregion

        #region (private) Unsupported()

        /// <summary>
        /// Report that the container carries a format Chargy was not built with.
        /// </summary>
        private SessionCryptoResult Unsupported()

            => new (
                   SessionVerificationResult.UnknownCTRFormat,
                   i18n.GetMultilanguageText("UnknownOrInvalidChargingSessionFormat")
               );

        #endregion

        #region (private, static) JSON helpers

        /// <summary>
        /// A string property, or null when it is absent or not a string.
        /// </summary>
        private static String? Text(JObject?  JSON,
                                    String    Key)

            => JSON?[Key]?.Type == JTokenType.String
                   ? JSON[Key]!.Value<String>()
                   : null;

        private static Boolean IsMissing       (JToken? Value)
            => Value is null || Value.Type is JTokenType.Null or JTokenType.Undefined;

        private static Boolean IsString        (JToken? Value)
            => Value?.Type == JTokenType.String;

        private static Boolean IsOptionalString(JToken? Value)
            => IsMissing(Value) || IsString(Value);

        private static Boolean IsOptionalURL   (JToken? Value)
            => IsMissing(Value) || (IsString(Value) && Value!.Value<String>()!.StartsWith("https://", StringComparison.Ordinal));

        private static Boolean IsNumber        (JToken? Value)
            => Value?.Type is JTokenType.Integer or JTokenType.Float;

        /// <summary>
        /// A numeric property, or null when it is absent or not a number.
        /// </summary>
        private static Decimal? Number(JObject?  JSON,
                                       String    Key)

            => JSON?[Key]?.Type == JTokenType.Integer ||
               JSON?[Key]?.Type == JTokenType.Float
                   ? JSON[Key]!.AsDecimal()
                   : null;

        #endregion


    }

}
