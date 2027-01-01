/*
 * Copyright (c) 2018-2027 GraphDefined GmbH <achim.friedland@graphdefined.com>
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

using cloud.charging.open.chargy.IO;
using cloud.charging.open.chargy.Formats.Alfen;
using cloud.charging.open.chargy.Formats.BSM;
using cloud.charging.open.chargy.Formats.ChargeIT;
using cloud.charging.open.chargy.Formats.OCPI;

#endregion

namespace cloud.charging.open.chargy.tests.Formats
{

    /// <summary>
    /// What the readers of the chargeIT containers refuse, and which member they
    /// name: ChargyCore.TS "ChargeITContainer.tests.ts".
    /// </summary>
    [TestFixture]
    public class ChargeITContainerTests : AChargyTests
    {

        #region Data

        private static readonly I18NDictionary     i18n      = I18NDictionary.Default([ Languages.en, Languages.de ]);
        private static readonly JObject            texts     = ChargyResources.GetI18NJSON();
        private static readonly ChargeITContainer  chargeIT  = new (i18n, new AlfenFormat(i18n), new BSMFormat(i18n));

        private static JObject OldContainer
            => ChargyLib.ParseJSON(ReadTextFixture("chargeIT/chargeIT-Testdata-02.chargy"));

        private static JObject NewContainer
            => ChargyLib.ParseJSON(ReadTextFixture("chargeIT/new_container_format/bsm-ws36a-good-new-style-header.json"));

        /// <summary>
        /// Readings of an unknown format, so that the errors of the container are
        /// the result.
        /// </summary>
        private static JObject NewContainerWithUnknownReadings
        {
            get
            {
                var container = Change(NewContainer, "chargePointInfo.placeInfo.address.country", "Deutschland");
                container["signedMeterValues"] = new JArray(new JObject { ["format"] = "other" }, new JObject { ["format"] = "other" });
                return container;
            }
        }

        #endregion

        #region Helpers

        /// <summary>
        /// A copy with another value at the path, or without it when the value is null.
        /// </summary>
        private static JObject Change(JObject Record, String Path, JToken? Value = null)
        {

            var copy   = (JObject) Record.DeepClone();
            var names  = Path.Split('.');
            var parent = (JToken) copy;

            foreach (var name in names[..^1])
                parent = parent is JArray list
                             ? list[Int32.Parse(name)]
                             : parent[name] ?? (parent[name] = new JObject());

            if (Value is null)  ((JObject) parent).Remove(names[^1]);
            else                parent[names[^1]] = Value;

            return copy;

        }

        /// <summary>
        /// The JSON type a member must have decides which value is a wrong one.
        /// </summary>
        private static JToken Wrong(String Kind)

            => Kind switch {
                   "text"    => 1,
                   "number"  => "1",
                   _         => "text"
               };

        private static SessionCryptoResult Refused(Object Result, String? Hint = null)
        {
            Assert.That(Result, Is.InstanceOf<SessionCryptoResult>(), Hint);
            var refused = (SessionCryptoResult) Result;
            Assert.That(refused.Status, Is.EqualTo(SessionVerificationResult.InvalidSessionFormat), Hint);
            // Every message is known in both languages.
            foreach (var error in refused.Errors)
                Assert.That(error.Message[Languages.de], Is.Not.EqualTo(error.Message[Languages.en]), Hint);
            return refused;
        }

        /// <summary>
        /// The English texts of the errors of a container that must be refused.
        /// </summary>
        private static String[] Messages(JObject Container, String? Hint = null)
            => [.. Refused(chargeIT.TryParseJSON(Container), Hint).Errors.Select(error => error.Message[Languages.en]!)];

        private static void Accepted(JObject Container, String? Hint = null)
            => Assert.That(chargeIT.TryParseJSON(Container), Is.InstanceOf<ChargeTransparencyRecord>(), Hint);

        private static String[] Message(String Key, Int32 Parameter = 2)
            => [ ((String?) texts[Key]?["en"] ?? throw new KeyNotFoundException("Missing text " + Key)).Replace("%p", Parameter.ToString()) ];

        #endregion


        #region The older container

        private static readonly (String Path, String Kind, String MessageKey)[] reading = [
            ("measurementId",                             "text",   "MissingOrInvalid_SignedMeterValue_MeasurementIdP"),
            ("timestamp",                                 "number", "MissingOrInvalid_SignedMeterValue_TimestampP"),
            ("transactionId",                             "text",   "MissingOrInvalid_SignedMeterValue_TransactionIdP"),
            ("signature",                                 "text",   "MissingOrInvalid_SignedMeterValue_SignatureP"),
            ("meterInfo",                                 "object", "MissingOrInvalid_SignedMeterValue_MeterInfoP"),
            ("meterInfo.meterId",                         "text",   "MissingOrInvalid_SignedMeterValue_MeterInfo_MeterIdP"),
            ("meterInfo.type",                            "text",   "MissingOrInvalid_SignedMeterValue_MeterInfo_TypeP"),
            ("meterInfo.firmwareVersion",                 "text",   "MissingOrInvalid_SignedMeterValue_MeterInfo_FirmwareVersionP"),
            ("meterInfo.publicKey",                       "text",   "MissingOrInvalid_SignedMeterValue_MeterInfo_PublicKeyP"),
            ("meterInfo.manufacturer",                    "text",   "MissingOrInvalid_SignedMeterValue_MeterInfo_ManufacturerP"),
            ("contract",                                  "object", "MissingOrInvalid_SignedMeterValue_ContractP"),
            ("contract.id",                               "text",   "MissingOrInvalid_SignedMeterValue_Contract_IdP"),
            ("contract.type",                             "text",   "MissingOrInvalid_SignedMeterValue_Contract_TypeP"),
            ("contract.timestamp",                        "number", "MissingOrInvalid_SignedMeterValue_Contract_TimestampP"),
            ("contract.timestampLocal",                   "object", "MissingOrInvalid_SignedMeterValue_Contract_TimestampLocalP"),
            ("contract.timestampLocal.timestamp",         "number", "MissingOrInvalid_SignedMeterValue_Contract_TimestampLocal_TimestampP"),
            ("contract.timestampLocal.localOffset",       "number", "MissingOrInvalid_SignedMeterValue_Contract_TimestampLocal_LocalOffsetP"),
            ("contract.timestampLocal.seasonOffset",      "number", "MissingOrInvalid_SignedMeterValue_Contract_TimestampLocal_SeasonOffsetP"),
            ("measuredValue",                             "object", "MissingOrInvalid_SignedMeterValue_MeasuredValueP"),
            ("measuredValue.value",                       "text",   "MissingOrInvalid_SignedMeterValue_MeasuredValue_ValueP"),
            ("measuredValue.unit",                        "text",   "MissingOrInvalid_SignedMeterValue_MeasuredValue_UnitP"),
            ("measuredValue.scale",                       "number", "MissingOrInvalid_SignedMeterValue_MeasuredValue_ScaleP"),
            ("measuredValue.valueType",                   "text",   "MissingOrInvalid_SignedMeterValue_MeasuredValue_ValueTypeP"),
            ("measuredValue.unitEncoded",                 "number", "MissingOrInvalid_SignedMeterValue_MeasuredValue_UnitEncodedP"),
            ("measuredValue.timestampLocal",              "object", "MissingOrInvalidMeasuredValueTimestampLocalP"),
            ("measuredValue.timestampLocal.timestamp",    "number", "MissingOrInvalidMeasuredValueTimestampLocalTimestampP"),
            ("measuredValue.timestampLocal.localOffset",  "number", "MissingOrInvalidMeasuredValueTimestampLocalOffsetP"),
            ("measuredValue.timestampLocal.seasonOffset", "number", "MissingOrInvalidMeasuredValueTimestampSeasonOffsetP"),
            ("measurand",                                 "object", "MissingOrInvalid_SignedMeterValue_MeasurandP"),
            ("measurand.id",                              "text",   "MissingOrInvalid_SignedMeterValue_Measurand_IdP"),
            ("measurand.name",                            "text",   "MissingOrInvalid_SignedMeterValue_Measurand_NameP"),
            ("additionalInfo",                            "object", "MissingOrInvalid_SignedMeterValue_AdditionalInformationP"),
            ("additionalInfo.status",                     "text",   "MissingOrInvalid_SignedMeterValue_AdditionalInformation_StatusP"),
            ("additionalInfo.indexes",                    "object", "MissingOrInvalid_SignedMeterValue_AdditionalInformation_IndexesP"),
            ("additionalInfo.indexes.timer",              "number", "MissingOrInvalid_SignedMeterValue_AdditionalInformation_Indexes_TimerP"),
            ("additionalInfo.indexes.logBook",            "text",   "MissingOrInvalid_SignedMeterValue_AdditionalInformation_Indexes_LogBookP")
        ];

        [Test]
        public void AReadingThatMissesAMemberOrStatesItWithAWrongType_RefusesTheContainer()
        {
            foreach (var (path, kind, key) in reading)
                foreach (var value in new[] { null, Wrong(kind) })
                {
                    var refused = Refused(chargeIT.TryParseJSON(Change(OldContainer, "signedMeterValues.1."+path, value)), path);
                    Assert.That(refused.Errors.Select(error => error.Message[Languages.en]),  Is.EqualTo(Message(key)),                     path);
                    // Still the best match among the formats without an identifier.
                    Assert.That(refused.Certainty,                                            Is.GreaterThan(0.8).And.LessThan(1.0),        path);
                }
        }

        /// <summary>
        /// This port used to leave such a reading out, and verified the others as if
        /// the file held nothing else.
        /// </summary>
        [Test]
        public void AnUnreadableReading_IsNamedAndNotLeftOut()
        {

            var valid    = OldContainer;
            var readings = (JArray) valid["signedMeterValues"]!;

            JObject With(params JToken[] values)
            {
                var container = (JObject) valid.DeepClone();
                container["signedMeterValues"] = new JArray(values.Select(value => value.DeepClone()).ToArray());
                return container;
            }

            Accepted(With(readings[0], readings[1], readings[1]));
            Assert.That(Messages(With(readings[0], readings[1], Change((JObject) readings[1], "signature"))),
                        Is.EqualTo(Message("MissingOrInvalid_SignedMeterValue_SignatureP", 3)));
            Assert.That(Messages(With(readings[0], "text")),
                        Is.EqualTo(Message("MissingOrInvalidSignedMeterValueP")));
            Assert.That(Messages(With(readings[0], readings[1], Change((JObject) readings[1], "measuredValue.value", "many"))),
                        Is.EqualTo(Message("MissingOrInvalid_SignedMeterValue_MeasuredValue_ValueP", 3)));

        }

        [Test]
        public void AnIncompletePlace_RefusesTheContainer()
        {
            foreach (var (path, kind, key) in new (String, String, String)[] {
                         ("placeInfo",                 "object", "MissingOrInvalidPlaceInfo"),
                         ("placeInfo.evseId",          "text",   "MissingOrInvalidEVSEId"),
                         ("placeInfo.address",         "object", "MissingOrInvalidAddress"),
                         ("placeInfo.address.street",  "text",   "MissingOrInvalidAddressStreetName"),
                         ("placeInfo.address.zipCode", "text",   "MissingOrInvalidAddressZIPCode"),
                         ("placeInfo.address.town",    "text",   "MissingOrInvalidAddressCityName"),
                         ("placeInfo.geoLocation",     "object", "MissingOrInvalidGeoLocation"),
                         ("placeInfo.geoLocation.lat", "number", "MissingOrInvalidGeoLocationLatitude"),
                         ("placeInfo.geoLocation.lon", "number", "MissingOrInvalidGeoLocationLongitude")
                     })
                foreach (var value in new[] { null, Wrong(kind) })
                    Assert.That(Messages(Change(OldContainer, path, value), path), Is.EqualTo(Message(key)), path);
        }

        [Test]
        public void FewerThanTwoReadingsAndDifferentFormats_AreRefused()
        {

            var valid    = OldContainer;
            var readings = (JArray) valid["signedMeterValues"]!;

            foreach (var values in new JToken?[] { null, "text", new JArray(), new JArray { readings[0].DeepClone() } })
                Assert.That(Messages(Change(valid, "signedMeterValues", values)), Is.EqualTo(Message("MissingOrInvalidSignedMeterValues")));

            var mixed    = Change(valid, "signedMeterValues.1.@context", "https://example.org/other");
            Assert.That(Messages(mixed), Is.EqualTo(Message("InconsistentJSONContextInformation")));
            Assert.That(Messages(Change(mixed, "signedMeterValues.0.@context", "https://example.org/other")), Is.Empty);

        }

        [Test]
        public void TheOptionalMembersOfAReading_AreChecked()
        {

            const String signatures = "signedMeterValues.1.meterInfo.publicKeySignatures";
            Assert.That(Messages(Change(OldContainer, signatures, "text")),
                        Is.EqualTo(Message("Invalid_SignedMeterValue_MeterInfo_PublicKeySignaturesP")));
            Accepted(Change(OldContainer, signatures, new JArray()));

            const String station = "signedMeterValues.1.chargePoint";
            foreach (var value in new JToken[] { "text", JValue.CreateNull() })
                Assert.That(Messages(Change(OldContainer, station, value)),
                            Is.EqualTo(Message("MissingOrInvalid_SignedMeterValue_ChargePointInformationP")));
            Assert.That(Messages(Change(OldContainer, station, new JObject())),
                        Is.EqualTo(Message("MissingOrInvalid_SignedMeterValue_ChargePointInformation_SoftwareVersionP")));
            Accepted(Change(OldContainer, station, new JObject { ["softwareVersion"] = "1.0" }));

        }

        [Test]
        public void ACompleteContainer_IsReadWithoutAVerdictOnItsSignatures()
        {
            Accepted(OldContainer);
            Assert.That(((ChargeTransparencyRecord) chargeIT.TryParseJSON(OldContainer)).Status, Is.EqualTo(SessionVerificationResult.Unvalidated));
        }

        #endregion

        #region The newer container

        [Test]
        public void TheContextsOfAllOperators_AreAcceptedAndNoOthers()
        {

            foreach (var name in new[] { "lichtblick.de", "eneco.com", "chargeit-mobility.com" })
                foreach (var version in new[] { "v0", "v1" })
                {
                    var context = $"https://www.{name}/contexts/charging-station-json-{version}";
                    Accepted(Change(NewContainer, "@context", context), context);
                }

            Assert.That(Refused(chargeIT.TryParseJSON(Change(NewContainer, "@context", "https://www.example.org/contexts/charging-station-json-v1"))).Certainty,
                        Is.Zero);

        }

        [Test]
        public void EachMandatoryMember_IsNamed()
        {

            var complete = NewContainerWithUnknownReadings;
            Assert.That(Messages(complete), Is.Empty);

            foreach (var (path, kind, key) in new (String, String, String)[] {
                         ("chargePointInfo",                           "object", "MissingOrInvalidChargePointInfo"),
                         ("chargePointInfo.evseId",                    "text",   "MissingOrInvalidEVSEIdentification"),
                         ("chargePointInfo.placeInfo",                 "object", "MissingOrInvalidPlaceInfo"),
                         ("chargePointInfo.placeInfo.geoLocation",     "object", "MissingOrInvalidGeoLocation"),
                         ("chargePointInfo.placeInfo.geoLocation.lat", "number", "MissingOrInvalidGeoLocationLatitude"),
                         ("chargePointInfo.placeInfo.geoLocation.lon", "number", "MissingOrInvalidGeoLocationLongitude"),
                         ("chargePointInfo.placeInfo.address",         "object", "MissingOrInvalidAddress"),
                         ("chargePointInfo.placeInfo.address.street",  "text",   "MissingOrInvalidAddressStreetName"),
                         ("chargePointInfo.placeInfo.address.zipCode", "text",   "MissingOrInvalidAddressZIPCode"),
                         ("chargePointInfo.placeInfo.address.town",    "text",   "MissingOrInvalidAddressCityName"),
                         ("chargingStationInfo",                       "object", "MissingOrInvalidChargingStationInfo")
                     })
                foreach (var value in new[] { null, Wrong(kind) })
                    Assert.That(Messages(Change(complete, path, value), path), Is.EqualTo(Message(key)), path);

            // A missing country is none, but it may not be anything else than text.
            Assert.That(Messages(Change(complete, "chargePointInfo.placeInfo.address.country")),     Is.Empty);
            Assert.That(Messages(Change(complete, "chargePointInfo.placeInfo.address.country", 1)),  Is.EqualTo(Message("MissingOrInvalidAddressCountryName")));
            Assert.That(Messages(Change(complete, "@id")),                                           Is.EqualTo(new[] { "Missing or invalid charge transparency record identification!" }));

        }

        private static readonly (String Path, String Name)[] parts = [
            ("meterInfo.meterId",           "energy meter identification"),
            ("meterInfo.manufacturer",      "energy meter manufacturer"),
            ("meterInfo.manufacturerURL",   "energy meter manufacturer URL"),
            ("meterInfo.model",             "energy meter model"),
            ("meterInfo.modelURL",          "energy meter model URL"),
            ("meterInfo.firmwareVersion",   "energy meter firmware version"),
            ("meterInfo.hardwareVersion",   "energy meter hardware version"),
            ("meterInfo.publicKey",         "energy meter public key"),
            ("meterInfo.publicKeyFormat",   "energy meter public key format"),
            ("meterInfo.publicKeyEncoding", "energy meter public key encoding"),
            ("meterInfo.signatureFormat",   "energy meter signature format"),
            ("meterInfo.signatureEncoding", "energy meter signature encoding"),
            ("connectorInfo.type",          "connector type"),
            ("connectorInfo.losses",        "connector losses")
        ];

        private static readonly String[] station = [
            "manufacturer", "type", "serialNumber", "controllerSoftwareVersion", "compliance", "complianceURL", "conformity",
            "conformityURL", "conformityCertificateId", "calibration", "calibrationURL", "calibrationCertificateId"
        ];

        private static readonly String[] prices = [
            "total", "currency", "flat.cost",
            .. new[] { "reservation", "energy", "time", "idle" }.SelectMany(name => new[] { name+".cost", name+".unit" })
        ];

        private static JObject Costs
            => new () {
                   ["total"]  = 5, ["currency"] = "EUR",
                   ["flat"]   = new JObject { ["cost"] = 1 },                       ["reservation"] = new JObject { ["cost"] = 1, ["unit"] = "min" },
                   ["energy"] = new JObject { ["cost"] = 1, ["unit"] = "kWh" },     ["time"]        = new JObject { ["cost"] = 1, ["unit"] = "min" },
                   ["idle"]   = new JObject { ["cost"] = 1, ["unit"] = "min" }
               };

        /// <summary>
        /// The "ocpi-2.1" container describes the same things, and calls the costs
        /// "chargingCostsInfo".
        /// </summary>
        [TestCase(false, "totalCosts")]
        [TestCase(true,  "chargingCostsInfo")]
        public void EachOptionalMemberAndEachPrice_IsNamed(Boolean OCPI, String CostsMember)
        {

            var reader   = OCPI ? new OCPIFormat(i18n, ChargeIT: chargeIT) : (IJSONChargeTransparencyFormat) chargeIT;
            var complete = NewContainerWithUnknownReadings;
            if (OCPI)
                complete["@context"] = OCPIFormat.ContainerContext;

            String[] Errors(JObject Container, String Hint)
                => [.. Refused(reader.TryParseJSON(Container), Hint).Errors.Select(error => error.Message[Languages.en]!)];

            foreach (var name in station)
                Assert.That(Errors(Change(complete, "chargingStationInfo."+name, 1), name),
                            Has.Length.EqualTo(1).And.All.StartsWith("Invalid charging station "), name);

            foreach (var (path, name) in parts)
            {
                Assert.That(Errors(Change(complete, path, "text"), path),  Is.Empty,                                    path);
                Assert.That(Errors(Change(complete, path, 1),      path),  Is.EqualTo(new[] { $"Invalid {name}!" }),    path);
            }

            // An identification such as DE-MTP-20-B-012-M is text, not a URL.
            foreach (var name in new[] { "conformityCertificateId", "calibrationCertificateId" })
                Assert.That(Errors(Change(complete, "chargingStationInfo."+name, "DE-MTP-20-B-012-M"), name), Is.Empty, name);
            foreach (var name in new[] { "complianceURL", "conformityURL", "calibrationURL" })
                Assert.That(Errors(Change(complete, "chargingStationInfo."+name, "DE-MTP-20-B-012-M"), name), Has.Length.EqualTo(1), name);

            var priced = Change(Change(complete, CostsMember, Costs), "chargingTariffs", new JArray());
            Assert.That(Errors(priced, CostsMember), Is.Empty);
            foreach (var path in prices)
                Assert.That(Errors(Change(priced, CostsMember+"."+path), path),
                            Has.Length.EqualTo(1).And.All.Match("^Missing or invalid .+ within the charging costs!$"), path);

        }

        [Test]
        public void FewerThanTwoReadingsAndMixedFormats_AreRefusedInTheNewerContainer()
        {

            foreach (var values in new JToken?[] { null, "text", new JArray(), new JArray { new JObject { ["format"] = "other" } } })
                Assert.That(Messages(Change(NewContainer, "signedMeterValues", values)), Does.Contain(Message("MissingOrInvalidSignedMeterValues")[0]));

            var mixed = Refused(chargeIT.TryParseJSON(Change(NewContainer, "signedMeterValues", new JArray(
                            new JObject { ["format"] = "ALFEN" }, new JObject { ["format"] = "other" }))));
            Assert.That(mixed.Message?[Languages.en], Is.EqualTo("Inconsistent signed meter value format!"));

            // Only the older container carries readings that name no format.
            Assert.That(Messages(Change(NewContainer, "signedMeterValues", OldContainer["signedMeterValues"]!.DeepClone())), Is.Empty);

        }

        [Test]
        public void AlfenReadings_AreReadFromBothContainers()
        {

            var payloads = ReadTextFixture("ALFEN/signed-negative-scale.alfen").Trim().Split((Char[]?) null, StringSplitOptions.RemoveEmptyEntries)[..2];

            JArray Readings(Func<String, String> payload)
                => new (payloads.Select(text => new JObject { ["@context"] = "ALFEN", ["format"] = "ALFEN", ["payload"] = payload(text) }));

            foreach (var container in new[] { NewContainer, OldContainer })
            {
                Accepted(Change(container, "signedMeterValues", Readings(text => text)));
                Assert.That(chargeIT.TryParseJSON(Change(container, "signedMeterValues", Readings(text => text[..20]))),
                            Is.Not.InstanceOf<ChargeTransparencyRecord>());
            }

        }

        #endregion

    }

}
