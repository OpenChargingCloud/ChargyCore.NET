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

using System.Text;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.Crypto;
using cloud.charging.open.chargy.EV;
using cloud.charging.open.chargy.IO;

using static cloud.charging.open.chargy.tests.EV.EVTestHelpers;

#endregion

namespace cloud.charging.open.chargy.tests.EV
{

    /// <summary>
    /// CTR-EV milestone 1: EV measurements, clock-offset time series and JCS
    /// signatures, ported from upstream's EVExtensionsM1.tests.ts.
    /// </summary>
    [TestFixture]
    public class EVExtensionsM1Tests
    {

        #region (private) PinJSON(Pin)

        private static JObject PinJSON(DocumentPublicKey Pin)
        {

            var json = new JObject(
                           new JProperty("id",         Pin.Id),
                           new JProperty("subject",    Pin.Subject),
                           new JProperty("algorithm",  Pin.Algorithm),
                           new JProperty("encodings",  new JArray(Pin.Encodings.ToArray())),
                           new JProperty("value",      Pin.Value)
                       );

            if (Pin.CertificateRole is not null)
                json.Add("certificateRole", Pin.CertificateRole);

            json.Add("keyUsage", new JArray(Pin.KeyUsage.ToArray()));

            if (Pin.EnergyMeterIds is not null)
                json.Add("energyMeterIds", new JArray(Pin.EnergyMeterIds.ToArray()));

            return json;

        }

        #endregion


        #region ChecksASignedMeasurementThroughThePublicImporter(Scenario, Status, Authorization)

        /// <summary>
        /// A signed EV measurement goes through the public importer, and the
        /// signature policy assesses its authority per scenario.
        /// </summary>
        [TestCase("authorized",                 "valid",    "authorized")]
        [TestCase("wrong role",                 "invalid",  "rejected")]
        [TestCase("wrong key usage",            "invalid",  "rejected")]
        [TestCase("wrong meter",                "invalid",  "rejected")]
        [TestCase("other direction",            "invalid",  "rejected")]
        [TestCase("meter names different key",  "invalid",  "rejected")]
        [TestCase("duplicate vehicle",          "invalid",  "rejected")]
        [TestCase("document keys only",         "warning",  "unproven")]
        [TestCase("conflicting key",            "invalid",  "rejected")]
        [TestCase("missing context",            "warning",  "unproven")]
        [TestCase("other session",              "invalid",  "rejected")]
        [TestCase("excluded value",             "invalid",  "rejected")]
        [TestCase("counter excludes signature", "invalid",  "authorized")]
        public async Task ChecksASignedMeasurementThroughThePublicImporter(String  Scenario,
                                                                           String  Status,
                                                                           String  Authorization)
        {

            var suite       = SignatureSuites.Get("ECDSA-P256");
            var ev          = suite.GenerateKeyPair();
            var station     = suite.GenerateKeyPair();

            var evPin       = Pin("ev-key",
                                  "ev",
                                  "ECDSA-secp256r1",
                                  ev.PublicKey,
                                  Scenario == "wrong role"      ? "station"              : "oem-measurement",
                                  Scenario == "wrong key usage" ? [ "scheduleReadings" ] : [ "signEVMeasurements" ],
                                  Scenario == "wrong meter"     ? [ "another-meter" ]    : [ "meter" ]);

            var stationPin  = Pin("station-key", "station", "ECDSA-secp256r1", station.PublicKey, "station", [ "countersignEV" ]);

            var sample      = Sample("2026-12-01T10:00:00Z", "1.000 kWh");

            var series      = new JObject(
                                  new JProperty("energyMeterId",      "meter"),
                                  new JProperty("electricVehicleId",  "ev"),
                                  new JProperty("name",               "EV_ENERGY_CHARGED"),
                                  new JProperty("obis",               "1-0:1.8.0*255"),
                                  new JProperty("direction",          "charge"),
                                  new JProperty("measuringPoint",     "inlet"),
                                  new JProperty("independentOfEVSE",  true),
                                  new JProperty("values",             new JArray())
                              );

            var session     = new JObject(
                                  new JProperty("@id",                "session"),
                                  new JProperty("electricVehicleId",  "ev"),
                                  new JProperty("chargingStationId",  "station"),
                                  new JProperty("evMeasurements",     new JArray())
                              );

            if (Scenario != "missing context")
                sample["signatureContext"] = EVSignaturePolicy.CreateEVSignatureContext(EVReceipt.Measurement, session, series);

            String[] primaryExclusions = Scenario == "excluded value"
                                             ? [ "signatures", "stationCountersignatures", "value" ]
                                             : [ "signatures", "stationCountersignatures" ];

            sample["signatures"] = new JArray(SignObjectJCS(sample, evPin.Id!, "ECDSA-secp256r1-SHA256", ev.PrivateKey, primaryExclusions, "vehicle"));

            String[] counterExclusions = Scenario == "counter excludes signature"
                                             ? [ "stationCountersignatures", "signatures" ]
                                             : [ "stationCountersignatures" ];

            sample["stationCountersignatures"] = new JArray(SignObjectJCS(sample, stationPin.Id!, "ECDSA-secp256r1-SHA256", station.PrivateKey, counterExclusions, "chargingStation"));

            if (Scenario == "other session")
                session["@id"] = "other-session";

            if (Scenario == "other direction")
                series["direction"] = "discharge";

            ((JArray) series ["values"]!).        Add(sample);
            ((JArray) session["evMeasurements"]!).Add(series);

            var vehicle     = new JObject(
                                  new JProperty("@id",           "ev"),
                                  new JProperty("energyMeters",  new JArray(new JObject(
                                      new JProperty("@id",           "meter"),
                                      new JProperty("publicKeyIds",  new JArray(Scenario == "meter names different key" ? "other-key" : evPin.Id!))
                                  )))
                              );

            var evKeyJSON       = PinJSON(evPin);
            evKeyJSON["@id"]    = evPin.Id;

            var stationKeyJSON  = PinJSON(stationPin);
            stationKeyJSON["@id"] = Scenario == "conflicting key" ? evPin.Id : stationPin.Id;

            // ChargyCore.NET requires an "@id" on every charge transparency record.
            var document    = new JObject(
                                  new JProperty("@id",               "urn:ctr:ev"),
                                  new JProperty("@context",          "https://open.charging.cloud/contexts/CTR+json"),
                                  new JProperty("begin",             sample["timestamp"]),
                                  new JProperty("electricVehicles",  Scenario == "duplicate vehicle" ? new JArray(vehicle, vehicle.DeepClone()) : new JArray(vehicle)),
                                  new JProperty("publicKeys",        Scenario == "conflicting key"   ? new JArray(stationKeyJSON)                 : new JArray(evKeyJSON, stationKeyJSON)),
                                  new JProperty("chargingSessions",  new JArray(session))
                              );

            var pins        = Scenario == "document keys only" ? null : new[] { evPin, stationPin };

            var record      = await new ContentFormatDetector(
                                        I18NDictionary.Default(),
                                        ChargeTransparencyFormats.All(I18NDictionary.Default()),
                                        EVPublicKeys: pins
                                    ).DetectAndConvertContentFormat([ new FileInfo("ev.json", Encoding.UTF8.GetBytes(document.ToString(Formatting.None))) ]);

            Assert.That(record, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(record));

            var result      = ((ChargeTransparencyRecord) record).ChargingSessions[0].EVVerificationResult;
            var value       = result?.EVMeasurementResults[0].ValueResults[0];

            Assert.That(result?.Status.AsText(),                                                 Is.EqualTo(Status));
            Assert.That(value?.SignatureVerification.Status,                                     Is.EqualTo(DocumentSignaturesStatus.AllValid));
            Assert.That(value?.SignatureVerification.Assessments[0].Authorization.AsText(),      Is.EqualTo(Authorization));

            if (Scenario == "authorized")
            {
                var assessment = value?.CountersignatureVerification?.Assessments[0];
                Assert.That(assessment?.Authorization,      Is.EqualTo(EVSignatureAuthorization.Authorized));
                Assert.That(assessment?.IssuerBound,        Is.True);
                Assert.That(assessment?.ContextBound,       Is.True);
                Assert.That(assessment?.CoveredProperties,  Does.Contain("signatures"));
            }

            if (Scenario == "counter excludes signature")
                Assert.That(value?.CountersignatureVerification?.Assessments[0].Authorization,   Is.EqualTo(EVSignatureAuthorization.Rejected));

            if (Scenario == "conflicting key")
                Assert.That(value?.Findings.FirstOrDefault(finding => finding.Code == "EV_SIGNATURE_AMBIGUOUS_KEY")?.Details,  Does.Contain("caller[0], publicKeys[0]"));

        }

        #endregion

        #region VerifiesISO15118_20_P521VehicleSignedMeasurementsWithChainAndCountersignature()

        /// <summary>
        /// ISO 15118-20 ECDSA-P521 vehicle-signed EV measurements verify with
        /// their hash chain and a station countersignature, and survive a JSON
        /// round trip with their trailing-zero decimal strings intact.
        /// </summary>
        [Test]
        public void VerifiesISO15118_20_P521VehicleSignedMeasurementsWithChainAndCountersignature()
        {

            var evKeyPair       = SignatureSuites.Get("ECDSA-P521").GenerateKeyPair();
            var stationKeyPair  = SignatureSuites.Get("ECDSA-P256").GenerateKeyPair();
            var evKeyId         = "urn:key:ev:7f9c2a1e:vehicle-cert-2026";
            var stationKeyId    = "urn:key:station:DE*GEF*S12345678";

            var v1 = ParseJSON("""
                     {
                         "timestamp":                 "2026-12-01T21:45:02.110Z",
                         "value":                     "(48210.000 ±0.190) kWh, k=2",
                         "statusMeter":               "OK",
                         "uptime":                    "918204 s",
                         "paginationId":              "EV1",
                         "trigger":                   "B",
                         "pairedStationPaginationId": "T1",
                         "previousValueHash":         null
                     }
                     """);

            v1["signatures"]                = new JArray(SignObjectJCS(v1, evKeyId,      "ECDSA-secp521r1-SHA512", evKeyPair.PrivateKey,      [ "signatures", "stationCountersignatures", "result" ], "vehicle", "iso15118-20-vehicle"));
            v1["stationCountersignatures"]  = new JArray(SignObjectJCS(v1, stationKeyId, "ECDSA-secp256r1-SHA256", stationKeyPair.PrivateKey, [ "stationCountersignatures", "result" ],               "chargingStation"));

            var v2 = ParseJSON("""
                     {
                         "timestamp":                 "2026-12-01T22:00:00.012Z",
                         "value":                     "(48244.812 ±0.193) kWh, k=2",
                         "statusMeter":               "OK",
                         "uptime":                    "919102 s",
                         "paginationId":              "EV2",
                         "trigger":                   "T",
                         "scheduledRequestId":        "urn:meter-req:4711:tariff-2200",
                         "pairedStationPaginationId": "T2"
                     }
                     """);

            v2["previousValueHash"]  = DocumentSignatures.ComputeCanonicalObjectHash(v1);
            v2["signatures"]         = new JArray(SignObjectJCS(v2, evKeyId, "ECDSA-secp521r1-SHA512", evKeyPair.PrivateKey, [ "signatures", "stationCountersignatures", "result" ], "vehicle", "iso15118-20-vehicle"));

            var evSeries = ParseJSON("""
                           {
                               "@context":          "https://open.charging.cloud/contexts/CTR-EV/MeasurementSeries/v1+json",
                               "energyMeterId":     "urn:ev-meter:7f9c2a1e:dc-inlet",
                               "electricVehicleId": "urn:ev:pseudonym:7f9c2a1e",
                               "measuringPoint":    "inlet",
                               "direction":         "charge",
                               "signConvention":    "iso15118-20",
                               "clockId":           "urn:clock:ev:7f9c2a1e",
                               "independentOfEVSE": true,
                               "name":              "EV_ENERGY_CHARGED",
                               "obis":              "1-0:1.8.0*255",
                               "valueType":         "counter",
                               "verifyChain":       true
                           }
                           """);

            evSeries["values"] = new JArray(v1, v2);

            var ctr = ParseJSON("""
                      {
                          "@id":       "urn:ctr:test-p521",
                          "begin":     "2026-12-01T21:45:00Z",
                          "end":       "2026-12-01T22:30:00Z",
                          "certainty": 1,
                          "chargingStations": [ { "@id": "urn:station:DE*GEF*S12345678" } ],
                          "electricVehicles": [
                              {
                                  "@id":          "urn:ev:pseudonym:7f9c2a1e",
                                  "pseudonymous": true,
                                  "role":         "consumerVehicle",
                                  "clockId":      "urn:clock:ev:7f9c2a1e",
                                  "energyMeters": [
                                      {
                                          "@id":            "urn:ev-meter:7f9c2a1e:dc-inlet",
                                          "measuringPoint": "inlet",
                                          "powerType":      "DC",
                                          "calibrated":     false
                                      }
                                  ]
                              }
                          ],
                          "chargingSessions": [
                              {
                                  "@id":               "urn:charging-session:4711",
                                  "electricVehicleId": "urn:ev:pseudonym:7f9c2a1e"
                              }
                          ]
                      }
                      """);

            ctr.AddFirst(new JProperty("@context", new JArray("https://open.charging.cloud/contexts/CTR+json", ChargeTransparencyRecord.CTREVExtensionContext)));
            ctr["chargingStations"]![0]!["publicKeys"]  = new JArray(BuildKeyEntry(stationKeyId, "urn:station:DE*GEF*S12345678", "ECDSA-secp256r1", stationKeyPair.PublicKey, "station",             [ "countersignEV" ]));
            ctr["electricVehicles"]![0]!["publicKeys"]  = new JArray(BuildKeyEntry(evKeyId,      "urn:ev:pseudonym:7f9c2a1e",    "ECDSA-secp521r1", evKeyPair.PublicKey,      "iso15118-20-vehicle", [ "signEVMeasurements" ]));
            ctr["chargingSessions"]![0]!["evMeasurements"] = new JArray(evSeries);

            // A JSON round trip must preserve trailing-zero decimal strings, so that JCS signatures stay valid!
            var cloned        = ParseJSON(ctr.ToString(Formatting.None));
            var clonedSeries  = (JObject) cloned["chargingSessions"]![0]!["evMeasurements"]![0]!;

            Assert.That(clonedSeries["values"]?[0]?["value"]?.Value<String>(),  Is.EqualTo("(48210.000 ±0.190) kWh, k=2"));

            var result = EVMeasurementVerification.VerifyEVMeasurementSeries(clonedSeries, cloned);

            Assert.Multiple(() => {
                Assert.That(result.Status,                                                  Is.EqualTo(EVVerificationStatus.Warning));
                Assert.That(result.MeterResolved,                                           Is.True);
                Assert.That(result.Calibrated?.Value<Boolean>(),                            Is.False);
                Assert.That(result.ChainValid,                                              Is.True);
                Assert.That(result.MonotonicValid,                                          Is.True);
                Assert.That(result.Delta,                                                   Is.EqualTo("34.812 kWh"));
                Assert.That(result.ValueResults[0].SignatureVerification.Status,            Is.EqualTo(DocumentSignaturesStatus.AllValid));
                Assert.That(result.ValueResults[0].CountersignatureVerification?.Status,    Is.EqualTo(DocumentSignaturesStatus.AllValid));
                Assert.That(result.ValueResults[1].SignatureVerification.Status,            Is.EqualTo(DocumentSignaturesStatus.AllValid));
            });

        }

        #endregion

        #region VerifiesEd448AndP256ContractSignatures()

        /// <summary>
        /// ISO 15118-20 Ed448 and ISO 15118-2 ECDSA-P256 contract signatures verify.
        /// </summary>
        [Test]
        public void VerifiesEd448AndP256ContractSignatures()
        {

            var ed448KeyPair  = SignatureSuites.Get("Ed448").     GenerateKeyPair();
            var p256KeyPair   = SignatureSuites.Get("ECDSA-P256").GenerateKeyPair();

            var edValue       = Sample("2026-12-01T21:45:02Z", "10.500 kWh");
            edValue["trigger"]     = "B";
            edValue["signatures"]  = new JArray(SignObjectJCS(edValue, "urn:key:ev:ed448", "EdDSA-Ed448", ed448KeyPair.PrivateKey, [ "signatures" ], "vehicle", "iso15118-20-vehicle"));

            var p256Value     = Sample("2026-12-01T21:45:02Z", "10.500 kWh");
            p256Value["trigger"]    = "B";
            p256Value["signatures"] = new JArray(SignObjectJCS(p256Value, "urn:key:contract:iso2", "ECDSA-secp256r1-SHA256", p256KeyPair.PrivateKey, [ "signatures" ], "contract", "iso15118-2-contract"));

            var ctr = new JObject(
                          new JProperty("electricVehicles", new JArray(new JObject(
                              new JProperty("@id",           "urn:ev:multi"),
                              new JProperty("energyMeters",  new JArray(new JObject(new JProperty("@id", "urn:ev-meter:inlet"), new JProperty("measuringPoint", "inlet")))),
                              new JProperty("publicKeys",    new JArray(
                                  BuildKeyEntry("urn:key:ev:ed448",      "urn:ev:multi",       "EdDSA-Ed448",     ed448KeyPair.PublicKey, "iso15118-20-vehicle", [ "signEVMeasurements" ]),
                                  BuildKeyEntry("urn:key:contract:iso2", "urn:contract:emaid", "ECDSA-secp256r1", p256KeyPair.PublicKey,  "iso15118-2-contract", [ "signEVMeasurements" ])
                              ))
                          )))
                      );

            static JObject SeriesWith(JObject Value)
            {
                var series = ParseJSON("""
                             {
                                 "energyMeterId":     "urn:ev-meter:inlet",
                                 "electricVehicleId": "urn:ev:multi",
                                 "measuringPoint":    "inlet",
                                 "direction":         "charge",
                                 "independentOfEVSE": true,
                                 "name":              "EV_ENERGY_CHARGED",
                                 "obis":              "1-0:1.8.0*255",
                                 "valueType":         "counter"
                             }
                             """);
                series["values"] = new JArray(Value);
                return series;
            }

            var edResult    = EVMeasurementVerification.VerifyEVMeasurementSeries(SeriesWith(edValue),   ctr);
            var p256Result  = EVMeasurementVerification.VerifyEVMeasurementSeries(SeriesWith(p256Value), ctr);

            Assert.That(edResult.  Status,  Is.EqualTo(EVVerificationStatus.Warning));
            Assert.That(p256Result.Status,  Is.EqualTo(EVVerificationStatus.Warning));

        }

        #endregion

        #region ChecksTheEnergyRegister(First, Last, Expected)

        /// <summary>
        /// The energy register delta needs energy on both ends, and keeps exact
        /// precision for huge counters.
        /// </summary>
        [TestCase("1 kWh",                              "2 kW",                               null)]
        [TestCase("2 W",                                "3 W",                                null)]
        [TestCase("1 Wh",                               "7200 J",                             "0.001 kWh")]
        [TestCase("123456789012345678901234567890 Wh",  "123456789012345678901234567891 Wh",  "0.001 kWh")]
        public void ChecksTheEnergyRegister(String First, String Last, String? Expected)
        {

            var series = ParseJSON("""
                         {
                             "energyMeterId":     "meter",
                             "name":              "EV_ENERGY_CHARGED",
                             "measuringPoint":    "inlet",
                             "direction":         "charge",
                             "independentOfEVSE": true,
                             "obis":              "1-0:1.8.0*255"
                         }
                         """);

            series["values"] = new JArray(Sample("2026-12-01T10:00:00Z", First), Sample("2026-12-01T10:00:00Z", Last));

            var result = EVMeasurementVerification.VerifyEVMeasurementSeries(series, new JObject());

            Assert.That(result.Delta,  Is.EqualTo(Expected));

            if (Expected is null)
            {
                Assert.That(result.Status,                                                                   Is.EqualTo(EVVerificationStatus.Invalid));
                Assert.That(result.ValueResults.SelectMany(value => value.Findings.Select(finding => finding.Code)),  Does.Contain("EV_VALUE_DIMENSION_MISMATCH"));
            }

        }

        #endregion

        #region EnforcesSignConventionAuxiliarySeriesMonotonicityAndIndependence()

        /// <summary>
        /// ISO 15118-20 V2G sign convention, auxiliary series, non-monotonic
        /// counter rejection and the independentOfEVSE warning.
        /// </summary>
        [Test]
        public void EnforcesSignConventionAuxiliarySeriesMonotonicityAndIndependence()
        {

            var doc = ParseJSON("""
                      {
                          "electricVehicles": [
                              {
                                  "@id": "urn:ev:v2g",
                                  "energyMeters": [
                                      { "@id": "urn:ev-meter:v2g:inlet", "measuringPoint": "inlet" },
                                      { "@id": "urn:ev-meter:v2g:aux",   "measuringPoint": "auxiliary" }
                                  ]
                              }
                          ]
                      }
                      """);

            // Bidirectional signed power: + charging, - discharging
            var powerResult = EVMeasurementVerification.VerifyEVMeasurementSeries(ParseJSON("""
                              {
                                  "energyMeterId":     "urn:ev-meter:v2g:inlet",
                                  "electricVehicleId": "urn:ev:v2g",
                                  "measuringPoint":    "inlet",
                                  "direction":         "bidirectional",
                                  "signConvention":    "iso15118-20",
                                  "independentOfEVSE": true,
                                  "name":              "EV_POWER_ACTIVE",
                                  "obis":              "1-0:1.7.0*255",
                                  "valueType":         "gauge",
                                  "values": [
                                      { "timestamp": "2026-12-01T21:45:00Z", "value": "11.0 kW"  },
                                      { "timestamp": "2026-12-01T22:00:00Z", "value": "-10.5 kW" }
                                  ]
                              }
                              """), doc);

            Assert.That(powerResult.Status,    Is.EqualTo(EVVerificationStatus.Unsigned));
            Assert.That(powerResult.Findings,  Is.Empty);

            // Auxiliary energy counter (mixed Wh and kWh proves native SI prefix arithmetic!)
            var auxResult = EVMeasurementVerification.VerifyEVMeasurementSeries(ParseJSON("""
                            {
                                "energyMeterId":     "urn:ev-meter:v2g:aux",
                                "electricVehicleId": "urn:ev:v2g",
                                "measuringPoint":    "auxiliary",
                                "direction":         "auxiliary",
                                "independentOfEVSE": true,
                                "name":              "EV_ENERGY_AUXILIARY",
                                "obis":              "1-0:1.8.0*255",
                                "valueType":         "counter",
                                "values": [
                                    { "timestamp": "2026-12-01T21:45:00Z", "value": "0 Wh"      },
                                    { "timestamp": "2026-12-01T22:30:00Z", "value": "0.620 kWh" }
                                ]
                            }
                            """), doc);

            Assert.That(auxResult.Status,  Is.EqualTo(EVVerificationStatus.Unsigned));
            Assert.That(auxResult.Delta,   Is.EqualTo("0.62 kWh"));

            // Non-monotonic cumulative counter & independentOfEVSE=false
            var badCounterResult = EVMeasurementVerification.VerifyEVMeasurementSeries(ParseJSON("""
                                   {
                                       "energyMeterId":     "urn:ev-meter:v2g:inlet",
                                       "electricVehicleId": "urn:ev:v2g",
                                       "measuringPoint":    "inlet",
                                       "direction":         "discharge",
                                       "independentOfEVSE": false,
                                       "name":              "EV_ENERGY_DISCHARGED",
                                       "obis":              "1-0:2.8.0*255",
                                       "valueType":         "counter",
                                       "values": [
                                           { "timestamp": "2026-12-01T21:45:00Z", "value": "20.000 kWh" },
                                           { "timestamp": "2026-12-01T22:00:00Z", "value": "19.500 kWh" }
                                       ]
                                   }
                                   """), doc);

            Assert.That(badCounterResult.Status,                                                                     Is.EqualTo(EVVerificationStatus.Invalid));
            Assert.That(badCounterResult.MonotonicValid,                                                             Is.False);
            Assert.That(badCounterResult.Findings.Any(finding => finding.Code == "EV_MEASUREMENT_NOT_INDEPENDENT"),                  Is.True);
            Assert.That(badCounterResult.ValueResults[1].Findings.Any(finding => finding.Code == "EV_COUNTER_NON_MONOTONIC"),        Is.True);

        }

        #endregion

        #region VerifiesClockOffsetTimeSeries()

        /// <summary>
        /// Clock-offset time series: t1..t4 arithmetic, drift, interpolation,
        /// the station-to-meter offset and mid-session clock step detection.
        /// </summary>
        [Test]
        public void VerifiesClockOffsetTimeSeries()
        {

            Assert.That(EVMetrologicalCBOR.ParseMetrologicalDurationToMs("P2DT4H11M12.340S")?.ToString(),  Is.EqualTo("187872340"));
            Assert.That(EVMetrologicalCBOR.ParseMetrologicalDurationToMs("12.034 s")?.ToString(),          Is.EqualTo("12034"));
            Assert.That(EVMetrologicalCBOR.ParseMetrologicalDurationToMs("(120 ±25) ms")?.ToString(),      Is.EqualTo("120"));
            Assert.That(EVMetrologicalCBOR.ParseMetrologicalDurationToMs("invalid"),                        Is.Null);

            var evKeyPair  = SignatureSuites.Get("ECDSA-P521").GenerateKeyPair();
            var evKeyId    = "urn:key:ev:clk";

            var c1 = ParseJSON("""
                     {
                         "timestamp":        "2026-12-01T21:44:58.420Z",
                         "offset":           "(120 ±25) ms",
                         "phase":            "sessionStart",
                         "trigger":          "B",
                         "paginationId":     "CLK-SC-1",
                         "evSystemUptime":   "187872.340 s",
                         "peerSystemUptime": "1488991.540 s",
                         "timestamps": {
                             "t1_evRequestSentAt":          "2026-12-01T21:44:58.100Z",
                             "t2_stationRequestReceivedAt": "2026-12-01T21:44:58.245Z",
                             "t3_stationResponseSentAt":    "2026-12-01T21:44:58.255Z",
                             "t4_evResponseReceivedAt":     "2026-12-01T21:44:58.160Z"
                         },
                         "roundTripDelay":         "50 ms",
                         "measurementUncertainty": "25 ms",
                         "withinTolerance":        true,
                         "previousValueHash":      null
                     }
                     """);

            c1["signatures"] = new JArray(SignObjectJCS(c1, evKeyId, "ECDSA-secp521r1-SHA512", evKeyPair.PrivateKey, [ "signatures", "stationCountersignatures", "result" ], "vehicle"));

            var c2 = ParseJSON("""
                     {
                         "timestamp":              "2026-12-01T22:28:12.100Z",
                         "offset":                 "(124 ±24) ms",
                         "phase":                  "sessionEnd",
                         "trigger":                "E",
                         "paginationId":           "CLK-SC-2",
                         "evSystemUptime":         "190466.020 s",
                         "peerSystemUptime":       "1491585.224 s",
                         "roundTripDelay":         "48 ms",
                         "measurementUncertainty": "24 ms",
                         "withinTolerance":        true
                     }
                     """);

            c2["previousValueHash"]  = DocumentSignatures.ComputeCanonicalObjectHash(c1);
            c2["signatures"]         = new JArray(SignObjectJCS(c2, evKeyId, "ECDSA-secp521r1-SHA512", evKeyPair.PrivateKey, [ "signatures", "stationCountersignatures", "result" ], "vehicle"));

            var controllerSeries = ParseJSON("""
                                   {
                                       "@id":         "urn:clock-cmp:4711:station-controller",
                                       "name":        "CLOCK_OFFSET_STATION_CONTROLLER",
                                       "protocol":    "ISO15118-20",
                                       "method":      "four-timestamp-exchange",
                                       "tolerance":   "2000 ms",
                                       "verifyChain": true,
                                       "evClock":     { "clockId": "urn:clock:ev:clk", "referenceSource": "GNSS+NTS", "synchronized": true, "estimatedUncertainty": "15 ms" },
                                       "peerRole":    "stationController",
                                       "peerClockId": "urn:clock:station-controller:1"
                                   }
                                   """);

            controllerSeries["values"] = new JArray(c1, c2);

            var meterSeries = ParseJSON("""
                              {
                                  "@id":         "urn:clock-cmp:4711:energy-meter",
                                  "name":        "CLOCK_OFFSET_ENERGY_METER",
                                  "protocol":    "ISO15118-20",
                                  "method":      "iso15118-header-rtt",
                                  "tolerance":   "2 s",
                                  "evClock":     { "clockId": "urn:clock:ev:clk", "referenceSource": "GNSS+NTS", "synchronized": true },
                                  "peerRole":    "energyMeter",
                                  "peerClockId": "urn:clock:energy-meter:1",
                                  "values": [
                                      {
                                          "timestamp":              "2026-12-01T21:44:58.310Z",
                                          "offset":                 "-310 ms",
                                          "phase":                  "sessionStart",
                                          "peerTimestamp":          "2026-12-01T21:44:58Z",
                                          "meterSyncFlag":          "S",
                                          "measurementUncertainty": "1025 ms",
                                          "withinTolerance":        true
                                      }
                                  ]
                              }
                              """);

            var doc = new JObject(
                          new JProperty("electricVehicles", new JArray(new JObject(
                              new JProperty("@id",         "urn:ev:clk"),
                              new JProperty("publicKeys",  new JArray(BuildKeyEntry(evKeyId, "urn:ev:clk", "ECDSA-secp521r1", evKeyPair.PublicKey, "iso15118-20-vehicle", [ "signClockComparisons" ])))
                          )))
                      );

            var ctrlResult = EVClockAlignment.VerifyClockComparisonSeries(controllerSeries, doc);

            Assert.Multiple(() => {
                Assert.That(ctrlResult.Status,                                     Is.EqualTo(EVVerificationStatus.Warning));
                Assert.That(ctrlResult.ChainValid,                                 Is.True);
                Assert.That(ctrlResult.InitialOffset,                              Is.EqualTo("120 ms"));
                Assert.That(ctrlResult.FinalOffset,                                Is.EqualTo("124 ms"));
                Assert.That(ctrlResult.ObservedDrift,                              Is.EqualTo("4 ms"));
                Assert.That(ctrlResult.ClockStepsDetected,                         Is.Empty);
                Assert.That(ctrlResult.ValueResults[0].ComputedOffset,             Is.EqualTo("120 ms"));
                Assert.That(ctrlResult.ValueResults[0].ComputedRoundTripDelay,     Is.EqualTo("50 ms"));
            });

            var clockSession = new JObject(
                                   new JProperty("@id",                "session"),
                                   new JProperty("electricVehicleId",  "urn:ev:clk")
                               );

            var boundSample  = (JObject) c1.DeepClone();
            boundSample["signatureContext"]  = EVSignaturePolicy.CreateEVSignatureContext(EVReceipt.ClockComparison, clockSession, controllerSeries);
            boundSample["signatures"]        = new JArray(SignObjectJCS(boundSample, evKeyId, "ECDSA-secp521r1-SHA512", evKeyPair.PrivateKey, [ "signatures" ], "vehicle"));

            var boundClock   = (JObject) controllerSeries.DeepClone();
            boundClock["values"] = new JArray(boundSample);

            var clockResult  = EVClockAlignment.VerifyClockComparisonSeries(boundClock,
                                                                             doc,
                                                                             clockSession,
                                                                             [ Pin(evKeyId, "urn:ev:clk", "ECDSA-secp521r1", evKeyPair.PublicKey, "iso15118-20-vehicle", [ "signClockComparisons" ]) ]);

            Assert.That(clockResult.Status,  Is.EqualTo(EVVerificationStatus.Valid));

            // Midpoint interpolation: halfway between 21:44:58.420Z (120ms) and 22:28:12.100Z (124ms) => ~122ms
            var midInterp = EVClockAlignment.InterpolateClockOffset(controllerSeries, "2026-12-01T22:06:35.260Z");

            Assert.That(midInterp?.Interpolated,          Is.True);
            Assert.That(midInterp?.OffsetMs.ToDouble(),   Is.EqualTo(122).Within(0.05));

            // Timestamp alignment
            Assert.That(EVClockAlignment.AlignEVTimestampToPeer("2026-12-01T22:06:35.260Z", controllerSeries),  Is.EqualTo("2026-12-01T22:06:35.382Z"));

            // The meter series ends 110 ms before the target.
            Assert.That(EVClockAlignment.ComputeStationToMeterOffset(controllerSeries, meterSeries, "2026-12-01T21:44:58.420Z"),  Is.Null);

            // Mid-session clock step detection: wall offset jumps by -1700 ms while uptimes match!
            var steppedSeries = (JObject) controllerSeries.DeepClone();
            steppedSeries["verifyChain"]  = false;
            steppedSeries["values"]       = ParseJSON("""
                                            {
                                                "values": [
                                                    {
                                                        "timestamp":              "2026-12-01T21:45:00.000Z",
                                                        "offset":                 "100 ms",
                                                        "phase":                  "sessionStart",
                                                        "evSystemUptime":         "3600 s",
                                                        "peerSystemUptime":       "36000 s",
                                                        "measurementUncertainty": "20 ms"
                                                    },
                                                    {
                                                        "timestamp":              "2026-12-01T22:00:00.000Z",
                                                        "offset":                 "-1.6 s",
                                                        "phase":                  "tariffBoundary",
                                                        "evSystemUptime":         "4500 s",
                                                        "peerSystemUptime":       "36900 s",
                                                        "measurementUncertainty": "20 ms"
                                                    }
                                                ]
                                            }
                                            """)["values"];

            var steppedResult = EVClockAlignment.VerifyClockComparisonSeries(steppedSeries, doc);

            Assert.That(steppedResult.Status,                                  Is.EqualTo(EVVerificationStatus.Warning));
            Assert.That(steppedResult.ClockStepsDetected,                      Has.Count.EqualTo(1));
            Assert.That(steppedResult.ClockStepsDetected[0].UptimeDiscrepancy, Is.EqualTo("-1700 ms"));

        }

        #endregion

        #region DetectsBrokenChainsAndTamperedValues()

        /// <summary>
        /// Broken previousValueHash chains and tampered EV values are detected,
        /// and a session without EV data yields no EV verification at all.
        /// </summary>
        [Test]
        public void DetectsBrokenChainsAndTamperedValues()
        {

            var evKeyPair  = SignatureSuites.Get("ECDSA-P521").GenerateKeyPair();
            var evKeyId    = "urn:key:ev:tamper";

            var v1 = Sample("2026-12-01T21:45:00Z", "100.000 kWh");
            v1["previousValueHash"]  = JValue.CreateNull();
            v1["signatures"]         = new JArray(SignObjectJCS(v1, evKeyId, "ECDSA-secp521r1-SHA512", evKeyPair.PrivateKey, [ "signatures" ], "vehicle"));

            var v2 = Sample("2026-12-01T22:00:00Z", "110.000 kWh");
            v2["previousValueHash"]  = "sha256:0000000000000000000000000000000000000000000000000000000000000000";
            v2["signatures"]         = new JArray(SignObjectJCS(v2, evKeyId, "ECDSA-secp521r1-SHA512", evKeyPair.PrivateKey, [ "signatures" ], "vehicle"));

            var doc = new JObject(
                          new JProperty("electricVehicles", new JArray(new JObject(
                              new JProperty("@id",           "urn:ev:tamper"),
                              new JProperty("energyMeters",  new JArray(new JObject(new JProperty("@id", "urn:ev-meter:tamper"), new JProperty("measuringPoint", "inlet")))),
                              new JProperty("publicKeys",    new JArray(BuildKeyEntry(evKeyId, "urn:ev:tamper", "ECDSA-secp521r1", evKeyPair.PublicKey, "iso15118-20-vehicle", [ "signEVMeasurements" ])))
                          )))
                      );

            var series = ParseJSON("""
                         {
                             "energyMeterId":     "urn:ev-meter:tamper",
                             "electricVehicleId": "urn:ev:tamper",
                             "measuringPoint":    "inlet",
                             "direction":         "charge",
                             "independentOfEVSE": true,
                             "name":              "EV_ENERGY_CHARGED",
                             "obis":              "1-0:1.8.0*255",
                             "valueType":         "counter",
                             "verifyChain":       true
                         }
                         """);

            series["values"] = new JArray(v1, v2);

            var session = new JObject(
                              new JProperty("@id",                "urn:session:tamper"),
                              new JProperty("electricVehicleId",  "urn:ev:tamper"),
                              new JProperty("evMeasurements",     new JArray(series))
                          );

            var sessionResult = EVMeasurementVerification.VerifySessionEVData(session, doc);

            Assert.That(sessionResult,                                                                                              Is.Not.Null);
            Assert.That(sessionResult?.Status,                                                                                      Is.EqualTo(EVVerificationStatus.Invalid));
            Assert.That(sessionResult?.EVMeasurementResults[0].ChainValid,                                                          Is.False);
            Assert.That(sessionResult?.EVMeasurementResults[0].ValueResults[1].Findings.Any(finding => finding.Code == "EV_CHAIN_BROKEN"),  Is.True);

            // Base session without EV data returns null (strict backwards compatibility)
            Assert.That(EVMeasurementVerification.VerifySessionEVData(new JObject(new JProperty("@id", "urn:session:plain")), doc),  Is.Null);

        }

        #endregion

        #region RejectsAmbiguousLowercaseSIPrefixes()

        /// <summary>
        /// Ambiguous lowercase SI prefixes (mwh, mj) are rejected, while the
        /// exact mWh/MWh and mJ/MJ factors are preserved.
        /// </summary>
        [Test]
        public void RejectsAmbiguousLowercaseSIPrefixes()
        {

            Assert.That(EnergyQuantities.StationEnergyJoules("1",    "mWh", 0)?.ToFixed(),  Is.EqualTo("3.6"));
            Assert.That(EnergyQuantities.StationEnergyJoules("1",    "MWh", 0)?.ToFixed(),  Is.EqualTo("3600000000"));
            Assert.That(EnergyQuantities.StationEnergyJoules("1",    "mwh", 0),             Is.Null);
            Assert.That(EnergyQuantities.StationEnergyJoules("1",    "MwH", 0),             Is.Null);

            Assert.That(EnergyQuantities.StationEnergyJoules("1000", "mJ",  0)?.ToFixed(),  Is.EqualTo("1"));
            Assert.That(EnergyQuantities.StationEnergyJoules("1",    "MJ",  0)?.ToFixed(),  Is.EqualTo("1000000"));
            Assert.That(EnergyQuantities.StationEnergyJoules("1",    "mj",  0),             Is.Null);
            Assert.That(EnergyQuantities.StationEnergyJoules("1",    "Mj",  0),             Is.Null);

        }

        #endregion

        #region RejectsUnknownKeyIdsAndNonWhitelistedExclusions()

        /// <summary>
        /// An unknown keyId is rejected against pinned keys, and
        /// non-whitelisted excludedProperties are forbidden even when absent.
        /// </summary>
        [Test]
        public void RejectsUnknownKeyIdsAndNonWhitelistedExclusions()
        {

            var keyPair  = SignatureSuites.Get("ECDSA-P256").GenerateKeyPair();

            var session  = new JObject(
                               new JProperty("@id",                "urn:session:strict-policy"),
                               new JProperty("electricVehicleId",  "urn:ev:strict-policy")
                           );

            var series   = ParseJSON("""
                           {
                               "energyMeterId":     "urn:ev-meter:strict-policy",
                               "electricVehicleId": "urn:ev:strict-policy",
                               "measuringPoint":    "inlet",
                               "direction":         "charge",
                               "independentOfEVSE": true,
                               "name":              "EV_ENERGY_CHARGED",
                               "obis":              "1-0:1.8.0*255",
                               "valueType":         "counter",
                               "values":            []
                           }
                           """);

            var context    = EVSignaturePolicy.CreateEVSignatureContext(EVReceipt.Measurement, session, series);

            // Like upstream's buildKeyEntry(...) cast to a pin: the key names its
            // id only as "@id", so the pin itself carries no id.
            var pinnedKey  = new DocumentPublicKey("ECDSA-secp256r1", [ "raw", "hex" ], Convert.ToHexString(keyPair.PublicKey), [ "signEVMeasurements" ]) {
                                 Subject          = "urn:ev:strict-policy",
                                 CertificateRole  = "iso15118-20-vehicle"
                             };

            var policy     = new EVReceiptPolicy(EVReceipt.Measurement, "electricVehicle", context, "urn:ev-meter:strict-policy");

            // 1) Unknown keyId must not fall back to verifying against another pinned key
            var unknownKeyIdReceipt = Sample("2026-12-01T21:45:00Z", "10.0 kWh");
            unknownKeyIdReceipt["signatureContext"]  = context.DeepClone();
            unknownKeyIdReceipt["signatures"]        = new JArray(SignObjectJCS(unknownKeyIdReceipt, "wrong-key-id", "ECDSA-secp256r1-SHA256", keyPair.PrivateKey, [ "signatures" ], "vehicle"));

            var unknownRes = EVSignaturePolicy.VerifyEVSignatures(unknownKeyIdReceipt, new JObject(), "signatures", [ pinnedKey ], policy);

            Assert.That(unknownRes.Status,                       Is.EqualTo(DocumentSignaturesStatus.NoneValid));
            Assert.That(unknownRes.Assessments[0].Authorization,  Is.EqualTo(EVSignatureAuthorization.Rejected));

            // 2) Non-whitelisted excludedProperties (e.g. absent "errorCode" or "warnings") must be rejected
            var forbiddenExclReceipt = Sample("2026-12-01T21:45:00Z", "10.0 kWh");
            forbiddenExclReceipt["signatureContext"]  = context.DeepClone();
            forbiddenExclReceipt["signatures"]        = new JArray(SignObjectJCS(forbiddenExclReceipt, "ev-key-1", "ECDSA-secp256r1-SHA256", keyPair.PrivateKey, [ "signatures", "warnings" ], "vehicle"));

            var exclRes = EVSignaturePolicy.VerifyEVSignatures(forbiddenExclReceipt, new JObject(), "signatures", [ pinnedKey ], policy);

            Assert.That(exclRes.Assessments[0].Authorization,                                                       Is.EqualTo(EVSignatureAuthorization.Rejected));
            Assert.That(exclRes.Assessments[0].Findings.Any(finding => finding.Code == "EV_SIGNATURE_INCOMPLETE_COVERAGE"),  Is.True);

        }

        #endregion

    }

}
