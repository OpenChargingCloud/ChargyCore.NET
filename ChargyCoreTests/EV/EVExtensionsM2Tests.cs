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

using System.Numerics;
using System.Security.Cryptography;
using System.Text;

using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.Crypto;
using cloud.charging.open.chargy.EV;

using static cloud.charging.open.chargy.tests.EV.EVTestHelpers;

#endregion

namespace cloud.charging.open.chargy.tests.EV
{

    /// <summary>
    /// CTR-EV milestone 2: EV confirmations, scheduled readings, CP events,
    /// reconciliation and the dual-CTR merge, ported from upstream's
    /// EVExtensionsM2.tests.ts.
    /// </summary>
    [TestFixture]
    public class EVExtensionsM2Tests
    {

        #region (private) At(Milliseconds)

        /// <summary>
        /// 2026-12-01T00:00:00Z plus the given milliseconds, like JavaScript's toISOString().
        /// </summary>
        private static String At(Int64 Milliseconds)

            => new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(Milliseconds).ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'");

        #endregion


        #region VerifiesHashChainedEVConfirmations()

        /// <summary>
        /// Hash-chained EV confirmations (accepted, and rejected with errorCode,
        /// I18N and countersignature) verify; broken chains and a missing
        /// errorCode are caught.
        /// </summary>
        [Test]
        public void VerifiesHashChainedEVConfirmations()
        {

            var evKeyPair       = SignatureSuites.Get("ECDSA-P521").GenerateKeyPair();
            var stationKeyPair  = SignatureSuites.Get("ECDSA-P256").GenerateKeyPair();
            var evKeyId         = "urn:key:ev:m2:veh";
            var stationKeyId    = "urn:key:station:m2";

            var confirm1 = ParseJSON("""
                           {
                               "@id":                      "urn:ev-confirm:4711:1",
                               "sequenceNumber":           1,
                               "previousConfirmationHash": null,
                               "timestamp":                "2026-12-01T22:00:00.380Z",
                               "electricVehicleId":        "urn:ev:m2",
                               "protocol":                 "ISO15118-20",
                               "decision":                 "accepted",
                               "stationReadingRef": {
                                   "energyMeterId":  "urn:meter:240008S",
                                   "paginationId":   "T2",
                                   "timestamp":      "2026-12-01T22:00:00.005Z",
                                   "reading":        "1268.920 kWh",
                                   "rawPayloadHash": "sha256:c0535e"
                               },
                               "evReadingRef": {
                                   "energyMeterId": "urn:ev-meter:m2:inlet",
                                   "paginationId":  "EV2",
                                   "timestamp":     "2026-12-01T22:00:00.012Z",
                                   "reading":       "48244.812 kWh"
                               }
                           }
                           """);

            confirm1["signatures"]                = new JArray(SignObjectJCS(confirm1, evKeyId,      "ECDSA-secp521r1-SHA512", evKeyPair.PrivateKey,      [ "signatures", "stationCountersignatures", "verificationResult" ], "vehicle", "iso15118-20-vehicle"));
            confirm1["stationCountersignatures"]  = new JArray(SignObjectJCS(confirm1, stationKeyId, "ECDSA-secp256r1-SHA256", stationKeyPair.PrivateKey, [ "stationCountersignatures", "verificationResult" ],               "chargingStation"));

            var hash1 = DocumentSignatures.ComputeCanonicalObjectHash(confirm1, [ "stationCountersignatures", "verificationResult", "result", "errors", "warnings" ]);

            var confirm2 = ParseJSON("""
                           {
                               "@id":                      "urn:ev-confirm:4711:2",
                               "sequenceNumber":           2,
                               "previousConfirmationHash": "",
                               "timestamp":                "2026-12-01T22:15:00.410Z",
                               "electricVehicleId":        "urn:ev:m2",
                               "protocol":                 "ISO15118-20",
                               "decision":                 "rejected",
                               "errorCode":                "METERING_DEVIATION_EXCEEDED",
                               "errorUrn":                 "urn:openchargingcloud:EVConfirmationError:MeteringDeviationExceeded",
                               "description": {
                                   "en": "Station meter exceeds vehicle inlet measurement beyond k=2.",
                                   "de": "Stationszähler überschreitet Fahrzeugmessung außerhalb k=2."
                               },
                               "stationReadingRef": {
                                   "energyMeterId":  "urn:meter:240008S",
                                   "paginationId":   "T3",
                                   "timestamp":      "2026-12-01T22:15:00.004Z",
                                   "reading":        "1307.620 kWh",
                                   "rawPayloadHash": "sha256:e5c1f4"
                               }
                           }
                           """);

            confirm2["previousConfirmationHash"]  = hash1;
            confirm2["signatures"]                = new JArray(SignObjectJCS(confirm2, evKeyId, "ECDSA-secp521r1-SHA512", evKeyPair.PrivateKey, [ "signatures", "stationCountersignatures", "verificationResult" ], "vehicle", "iso15118-20-vehicle"));

            var session = ParseJSON("""
                          {
                              "@id":               "urn:session:4711",
                              "electricVehicleId": "urn:ev:m2",
                              "measurements": [
                                  {
                                      "energyMeterId": "urn:meter:240008S",
                                      "name":          "ENERGY_TOTAL",
                                      "obis":          "1-0:1.8.0*255",
                                      "unit":          "kWh",
                                      "scale":         0,
                                      "alreadyScaled": true,
                                      "values": [
                                          { "timestamp": "2026-12-01T22:00:00.005Z", "value": 0, "paginationId": "T2" },
                                          { "timestamp": "2026-12-01T22:15:00.004Z", "value": 0, "paginationId": "T3" }
                                      ]
                                  }
                              ],
                              "evMeasurements": [
                                  {
                                      "energyMeterId":     "urn:ev-meter:m2:inlet",
                                      "measuringPoint":    "inlet",
                                      "direction":         "charge",
                                      "independentOfEVSE": true,
                                      "name":              "EV_ENERGY_CHARGED",
                                      "obis":              "1-0:1.8.0*255",
                                      "values": [
                                          { "timestamp": "2026-12-01T22:00:00.012Z", "value": "48244.812 kWh", "paginationId": "EV2" }
                                      ]
                                  }
                              ]
                          }
                          """);

            session["measurements"]![0]!["values"]![0]!["value"] = new JValue(1268.920m);
            session["measurements"]![0]!["values"]![1]!["value"] = new JValue(1307.620m);
            session["evConfirmations"] = new JArray(confirm1.DeepClone(), confirm2.DeepClone());

            var doc = new JObject(
                          new JProperty("chargingStations", new JArray(new JObject(
                              new JProperty("@id",         "urn:station:m2"),
                              new JProperty("publicKeys",  new JArray(BuildKeyEntry(stationKeyId, "urn:station:m2", "ECDSA-secp256r1", stationKeyPair.PublicKey, "station", [ "countersignEV" ])))
                          ))),
                          new JProperty("electricVehicles", new JArray(new JObject(
                              new JProperty("@id",           "urn:ev:m2"),
                              new JProperty("energyMeters",  new JArray(new JObject(new JProperty("@id", "urn:ev-meter:m2:inlet"), new JProperty("measuringPoint", "inlet")))),
                              new JProperty("publicKeys",    new JArray(BuildKeyEntry(evKeyId, "urn:ev:m2", "ECDSA-secp521r1", evKeyPair.PublicKey, "iso15118-20-vehicle", [ "signEVConfirmations" ])))
                          )))
                      );

            var results = EVConfirmationVerification.VerifyEVConfirmations(new JArray(confirm1.DeepClone(), confirm2.DeepClone()), session, doc);

            Assert.That(results,  Has.Count.EqualTo(2));

            Assert.Multiple(() => {
                Assert.That(results[0].Status,                                                                       Is.EqualTo(EVVerificationStatus.Warning));
                Assert.That(results[0].Decision?.Value<String>(),                                                    Is.EqualTo("accepted"));
                Assert.That(results[0].StationReadingMatched,                                                        Is.Null);
                Assert.That(results[0].Findings.Any(finding => finding.Code == "EV_CONFIRMATION_ORIGINAL_UNAVAILABLE"),  Is.True);
                Assert.That(results[0].EVReadingMatched,                                                             Is.True);
                Assert.That(results[0].ChainValid,                                                                   Is.True);
                Assert.That(results[0].CountersignatureVerification?.Status,                                         Is.EqualTo(DocumentSignaturesStatus.AllValid));

                Assert.That(results[1].Status,                                                                       Is.EqualTo(EVVerificationStatus.Warning));
                Assert.That(results[1].Decision?.Value<String>(),                                                    Is.EqualTo("rejected"));
                Assert.That(results[1].ErrorCode?.Value<String>(),                                                   Is.EqualTo("METERING_DEVIATION_EXCEEDED"));
                Assert.That(results[1].ChainValid,                                                                   Is.True);
            });

            foreach (var (property, mismatch) in new[] { ("paginationId", "EV3"), ("timestamp", "2026-12-01T22:00:00.013Z"), ("energyMeterId", "other") })
            {
                var changed = (JObject) confirm1.DeepClone();
                changed["evReadingRef"]![property] = mismatch;
                Assert.That(EVConfirmationVerification.VerifyEVConfirmations(new JArray(changed), session, doc)[0].EVReadingMatched,  Is.False);
            }

            var boundSession       = (JObject) session.DeepClone();
            boundSession["electricVehicleId"] = "urn:ev:m2";

            var boundConfirmation  = (JObject) confirm1.DeepClone();
            boundConfirmation["stationCountersignatures"]  = new JArray();
            boundConfirmation["signatureContext"]          = EVSignaturePolicy.CreateEVSignatureContext(EVReceipt.Confirmation, boundSession);
            boundConfirmation["signatures"]                = new JArray(SignObjectJCS(boundConfirmation, evKeyId, "ECDSA-secp521r1-SHA512", evKeyPair.PrivateKey, [ "signatures" ], "vehicle"));

            var bound = EVConfirmationVerification.VerifyEVConfirmations(new JArray(boundConfirmation),
                                                                         boundSession,
                                                                         doc,
                                                                         [ Pin(evKeyId, "urn:ev:m2", "ECDSA-secp521r1", evKeyPair.PublicKey, "iso15118-20-vehicle", [ "signEVConfirmations" ]) ]);

            Assert.That(bound[0].SignatureVerification.Assessments[0].Authorization,  Is.EqualTo(EVSignatureAuthorization.Authorized));

            // Rejected confirmation without errorCode must fail!
            var invalidReject = (JObject) confirm2.DeepClone();
            invalidReject.Remove("errorCode");
            invalidReject["@id"] = "urn:ev-confirm:4711:bad";

            var badResults = EVConfirmationVerification.VerifyEVConfirmations(new JArray(confirm1.DeepClone(), invalidReject), session, doc);

            Assert.That(badResults[1].Status,                                                                     Is.EqualTo(EVVerificationStatus.Invalid));
            Assert.That(badResults[1].Findings.Any(finding => finding.Code == "EV_CONFIRMATION_MISSING_ERROR_CODE"),  Is.True);

            // Receipt-only "acknowledged" stays explicitly labeled as receipt-only
            var ackOnly = ParseJSON("""
                          {
                              "@id":       "urn:ev-confirm:legacy",
                              "timestamp": "2026-12-01T22:00:00.380Z",
                              "decision":  "acknowledged",
                              "stationReadingRef": {
                                  "energyMeterId":  "urn:meter:240008S",
                                  "paginationId":   "T2",
                                  "timestamp":      "2026-12-01T22:00:00.005Z",
                                  "reading":        "1268.920 kWh",
                                  "rawPayloadHash": "sha256:c0535e"
                              }
                          }
                          """);

            var ackResults = EVConfirmationVerification.VerifyEVConfirmations(new JArray(ackOnly), session, doc);

            Assert.That(ackResults[0].Decision?.Value<String>(),                                            Is.EqualTo("acknowledged"));
            Assert.That(ackResults[0].Findings.Any(finding => finding.Code == "EV_CONFIRMATION_RECEIPT_ONLY"),  Is.True);

        }

        #endregion

        #region BindsTheOCMFReadingToItsOriginalBytes(Scenario)

        /// <summary>
        /// A confirmation binds the OCMF station reading to its original bytes.
        /// </summary>
        [TestCase("original")]
        [TestCase("payload")]
        [TestCase("wrong hash")]
        [TestCase("unknown algorithm")]
        [TestCase("missing bytes")]
        [TestCase("wrong register")]
        [TestCase("wrong timestamp")]
        [TestCase("wrong trigger")]
        [TestCase("wrong pagination")]
        [TestCase("wrong meter")]
        [TestCase("changed projection")]
        [TestCase("duplicate")]
        public void BindsTheOCMFReadingToItsOriginalBytes(String Scenario)
        {

            var timestamp  = "2026-12-01T22:00:00.005Z";
            var obis       = "1-0:1.8.0*255";
            var payload    = $$"""{"MS":"meter","PG":"T2","RD":[{"TM":"2026-12-01T22:00:00,005+0000 S","TX":"T","RI":"{{obis}}","RV":{{(Scenario == "changed projection" ? 11 : 10)}},"RU":"Wh"}]}""";
            var raw        = $$"""OCMF|{{payload}}|{"SD":"01"}""";

            var value      = new JObject(
                                 new JProperty("timestamp",     timestamp),
                                 new JProperty("value",         new JValue(10m)),
                                 new JProperty("paginationId",  "T2"),
                                 new JProperty("trigger",       "T")
                             );

            if (Scenario != "missing bytes")
                value["ocmfDocument"] = new JObject(
                                            new JProperty("raw",         raw),
                                            new JProperty("rawPayload",  payload)
                                        );

            var session    = new JObject(
                                 new JProperty("@id",           "session"),
                                 new JProperty("measurements",  new JArray(new JObject(
                                     new JProperty("energyMeterId",  "meter"),
                                     new JProperty("obis",           obis),
                                     new JProperty("name",           "ENERGY_TOTAL"),
                                     new JProperty("unit",           "Wh"),
                                     new JProperty("scale",          0),
                                     new JProperty("values",         Scenario == "duplicate" ? new JArray(value, value.DeepClone()) : new JArray(value))
                                 )))
                             );

            var digest     = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Scenario == "payload" ? payload : raw)));

            var confirmation = new JObject(
                                   new JProperty("@id",                "receipt"),
                                   new JProperty("decision",           "accepted"),
                                   new JProperty("timestamp",          timestamp),
                                   new JProperty("stationReadingRef",  new JObject(
                                       new JProperty("timestamp",         Scenario == "wrong timestamp"   ? "2026-12-01T22:00:00.006Z" : timestamp),
                                       new JProperty("energyMeterId",     Scenario == "wrong meter"       ? "other"                    : "meter"),
                                       new JProperty("reading",           "0.010 kWh"),
                                       new JProperty("trigger",           Scenario == "wrong trigger"     ? "E"                        : "T"),
                                       new JProperty("obis",              Scenario == "wrong register"    ? "2.8.0"                    : obis),
                                       new JProperty("paginationId",      Scenario == "wrong pagination"  ? "T1"                       : "T2"),
                                       new JProperty("rawPayloadFormat",  Scenario == "payload"           ? "OCMF-PAYLOAD"             : "OCMF"),
                                       new JProperty("rawPayloadHash",    Scenario == "unknown algorithm"
                                                                              ? "other:" + digest
                                                                              : "sha256:" + (Scenario == "wrong hash" ? new String('0', 64) : digest))
                                   ))
                               );

            var result = EVConfirmationVerification.VerifyEVConfirmations(new JArray(confirmation), session, new JObject())[0];

            Assert.That(result.StationReadingMatched,  Is.EqualTo(Scenario is "original" or "payload"
                                                                      ? true
                                                                      : Scenario is "unknown algorithm" or "missing bytes"
                                                                            ? null
                                                                            : false));

            if (Scenario == "wrong hash")
                Assert.That(result.Findings.Select(finding => finding.Code),  Does.Contain("EV_CONFIRMATION_HASH_MISMATCH"));

            if (Scenario == "unknown algorithm")
                Assert.That(result.Findings.Select(finding => finding.Code),  Does.Contain("EV_CONFIRMATION_HASH_UNSUPPORTED"));

        }

        #endregion

        #region ResolvesScheduledReadingEvidence(Scenario)

        /// <summary>
        /// Scheduled reading evidence is resolved through the clock comparison
        /// series, the requested clock and the reading's binding.
        /// </summary>
        [TestCase("below")]
        [TestCase("boundary")]
        [TestCase("above")]
        [TestCase("wrong page")]
        [TestCase("wrong request")]
        [TestCase("wrong series")]
        [TestCase("wrong clock")]
        [TestCase("no coverage")]
        [TestCase("clock step")]
        [TestCase("overlap")]
        [TestCase("anonymous miss")]
        public void ResolvesScheduledReadingEvidence(String Scenario)
        {

            var request = new JObject(
                              new JProperty("@id",                      "r"),
                              new JProperty("issuedAt",                 At(0)),
                              new JProperty("targetTimestamp",          At(5000)),
                              new JProperty("reason",                   "TariffChange"),
                              new JProperty("clockReference",           "meter"),
                              new JProperty("maxTimeDeviation",         "100 ms"),
                              new JProperty("issuerRole",               "chargingStation"),
                              new JProperty("targetRole",               "electricVehicle"),
                              new JProperty("clockComparisonSeriesId",  Scenario == "wrong series" ? "missing" : "clocks")
                          );

            if (Scenario == "wrong page")
                request["fulfillment"] = new JObject(
                                             new JProperty("status",                     "Fulfilled"),
                                             new JProperty("evMeasurementPaginationId",  "other")
                                         );

            var requests = new JArray(request);

            if (Scenario == "overlap")
            {
                var other = (JObject) request.DeepClone();
                other["@id"] = "other";
                requests.Add(other);
            }

            var evValue = new JObject(
                              new JProperty("timestamp",     At(Scenario == "below" ? 5089 : Scenario == "above" ? 5091 : 5090)),
                              new JProperty("value",         "1 Wh"),
                              new JProperty("paginationId",  "v")
                          );

            if (Scenario == "wrong request")
                evValue["scheduledRequestId"] = "other";

            var session = new JObject(
                              new JProperty("@id",               "session"),
                              new JProperty("clockComparisons",  new JArray(new JObject(
                                  new JProperty("@id",          "clocks"),
                                  new JProperty("name",         "offset"),
                                  new JProperty("method",       "four-timestamp-exchange"),
                                  new JProperty("evClock",      new JObject(new JProperty("clockId", "ev-clock"))),
                                  new JProperty("peerClockId",  "meter-clock"),
                                  new JProperty("peerRole",     "energyMeter"),
                                  new JProperty("values",       new JArray(
                                      new JObject(
                                          new JProperty("timestamp",         At(0)),
                                          new JProperty("offset",            "(0 ±10) ms"),
                                          new JProperty("phase",             "sessionStart"),
                                          new JProperty("evSystemUptime",    "0 s"),
                                          new JProperty("peerSystemUptime",  "0 s")
                                      ),
                                      new JObject(
                                          new JProperty("timestamp",         At(Scenario == "no coverage" ? 4000 : 10000)),
                                          new JProperty("offset",            Scenario == "clock step" ? "1 s" : "(0 ±10) ms"),
                                          new JProperty("phase",             "sessionEnd"),
                                          new JProperty("evSystemUptime",    "10 s"),
                                          new JProperty("peerSystemUptime",  "10 s")
                                      )
                                  ))
                              ))),
                              new JProperty("evMeasurements",  new JArray(new JObject(
                                  new JProperty("energyMeterId",      "em"),
                                  new JProperty("independentOfEVSE",  true),
                                  new JProperty("name",               "EV_ENERGY_CHARGED"),
                                  new JProperty("direction",          "charge"),
                                  new JProperty("measuringPoint",     "inlet"),
                                  new JProperty("obis",               "1.8.0"),
                                  new JProperty("clockId",            Scenario == "wrong clock" ? "other" : "ev-clock"),
                                  new JProperty("values",             new JArray(evValue))
                              ))),
                              new JProperty("legallyRelevantLogMessages",  new JArray(new JObject(
                                  new JProperty("code",       "SCHEDULED_READING_MISSED"),
                                  new JProperty("timestamp",  At(6000)),
                                  new JProperty("data",       new JObject())
                              )))
                          );

            var results = ScheduledReadingVerification.VerifyScheduledReadingRequests(requests, session, new JObject());

            Assert.That(results[0].EVFulfilled,          Is.EqualTo(Scenario is "below" or "boundary" or "anonymous miss"));
            Assert.That(results[0].MissedLogEventFound,  Is.False);

            if (Scenario == "overlap")
                Assert.That(results.All(result => result.EVFulfilled != true && result.Findings.Any(finding => finding.Code == "SCHEDULED_READING_AMBIGUOUS")),  Is.True);

            if (Scenario is "wrong series" or "wrong clock" or "no coverage" or "clock step" or "above")
                Assert.That(results[0].Findings.Select(finding => finding.Code),  Does.Contain("SCHEDULED_READING_TIME_UNRESOLVED"));

        }

        #endregion

        #region UsesTheRequestedClockAndPeerIdentity(Reference, ExpectedEV, ExpectedStation, Unsynchronized)

        /// <summary>
        /// A scheduled reading uses the requested clock and peer identity.
        /// </summary>
        [TestCase("ev",     true,   true,   false)]
        [TestCase("evse",   true,   true,   false)]
        [TestCase("meter",  false,  false,  false)]
        [TestCase("utc",    true,   true,   false)]
        [TestCase("utc",    false,  false,  true)]
        public void UsesTheRequestedClockAndPeerIdentity(String   Reference,
                                                         Boolean  ExpectedEV,
                                                         Boolean  ExpectedStation,
                                                         Boolean  Unsynchronized)
        {

            var request = new JObject(
                              new JProperty("@id",                      "request"),
                              new JProperty("issuedAt",                 At(0)),
                              new JProperty("targetTimestamp",          At(Reference == "evse" ? 1100 : 1000)),
                              new JProperty("clockReference",           Reference),
                              new JProperty("clockComparisonSeriesId",  "link"),
                              new JProperty("issuerRole",               "electricVehicle"),
                              new JProperty("targetRole",               "chargingStation"),
                              new JProperty("reason",                   "TariffChange"),
                              new JProperty("maxTimeDeviation",         "5 ms")
                          );

            var session = new JObject(
                              new JProperty("@id",               "s"),
                              new JProperty("clockComparisons",  new JArray(new JObject(
                                  new JProperty("@id",          "link"),
                                  new JProperty("name",         "controller"),
                                  new JProperty("evClock",      new JObject(
                                                                    new JProperty("clockId",               "ev-clock"),
                                                                    new JProperty("synchronized",          !Unsynchronized),
                                                                    new JProperty("estimatedUncertainty",  "2 ms")
                                                                )),
                                  new JProperty("peerClockId",  "controller-clock"),
                                  new JProperty("peerRole",     "stationController"),
                                  new JProperty("method",       "four-timestamp-exchange"),
                                  new JProperty("values",       new JArray(
                                      new JObject(new JProperty("timestamp", At(0)),    new JProperty("offset", "100 ms"), new JProperty("measurementUncertainty", "2 ms"), new JProperty("phase", "sessionStart")),
                                      new JObject(new JProperty("timestamp", At(2000)), new JProperty("offset", "100 ms"), new JProperty("measurementUncertainty", "2 ms"), new JProperty("phase", "sessionEnd"))
                                  ))
                              ))),
                              new JProperty("measurements",  new JArray(new JObject(
                                  new JProperty("name",           "energy"),
                                  new JProperty("energyMeterId",  "station"),
                                  new JProperty("obis",           "1.8.0"),
                                  new JProperty("clockId",        "controller-clock"),
                                  new JProperty("scale",          0),
                                  new JProperty("values",         new JArray(new JObject(new JProperty("timestamp", At(1100)), new JProperty("value", new JValue(1m)))))
                              ))),
                              new JProperty("evMeasurements",  new JArray(new JObject(
                                  new JProperty("name",               "energy"),
                                  new JProperty("energyMeterId",      "ev"),
                                  new JProperty("obis",               "1.8.0"),
                                  new JProperty("clockId",            "ev-clock"),
                                  new JProperty("direction",          "charge"),
                                  new JProperty("measuringPoint",     "inlet"),
                                  new JProperty("independentOfEVSE",  true),
                                  new JProperty("values",             new JArray(new JObject(new JProperty("timestamp", At(1000)), new JProperty("value", "1 Wh"))))
                              )))
                          );

            var result = ScheduledReadingVerification.VerifyScheduledReadingRequests(new JArray(request), session, new JObject())[0];

            Assert.That(result.StationFulfilled,  Is.EqualTo(ExpectedStation));
            Assert.That(result.EVFulfilled,       Is.EqualTo(ExpectedEV));

        }

        #endregion

        #region VerifiesScheduledSignedMeterReadingRequests()

        /// <summary>
        /// Scheduled signed meter reading requests verify with clock-offset
        /// alignment, and a missed reading is detected.
        /// </summary>
        [Test]
        public void VerifiesScheduledSignedMeterReadingRequests()
        {

            var stationKeyPair  = SignatureSuites.Get("ECDSA-P256").GenerateKeyPair();
            var stationKeyId    = "urn:key:station:sched";

            var req = ParseJSON("""
                      {
                          "@id":                     "urn:meter-req:4711:tariff-2200",
                          "issuedAt":                "2026-12-01T21:45:05.000Z",
                          "issuerRole":              "chargingStation",
                          "targetRole":              "electricVehicle",
                          "reason":                  "TariffChange",
                          "triggerCode":             "T",
                          "targetTimestamp":         "2026-12-01T22:00:00.000Z",
                          "clockReference":          "meter",
                          "clockComparisonSeriesId": "urn:clock-cmp:4711:sc",
                          "maxTimeDeviation":        "1000 ms",
                          "acknowledgement": {
                              "status":         "Scheduled",
                              "acknowledgedAt": "2026-12-01T21:45:05.120Z"
                          }
                      }
                      """);

            req["signatures"] = new JArray(SignObjectJCS(req, stationKeyId, "ECDSA-secp256r1-SHA256", stationKeyPair.PrivateKey, [ "acknowledgement", "fulfillment", "signatures" ], "chargingStation"));

            // EV clock is 5000 ms behind station (+5000 ms offset), so EV timestamp 21:59:55.100Z aligns to 22:00:00.100Z (within ±1000 ms!)
            var session = ParseJSON("""
                          {
                              "@id": "urn:session:sched",
                              "clockComparisons": [
                                  {
                                      "@id":         "urn:clock-cmp:4711:sc",
                                      "name":        "CLOCK_OFFSET_STATION_CONTROLLER",
                                      "method":      "four-timestamp-exchange",
                                      "evClock":     { "clockId": "urn:clock:ev:1" },
                                      "peerRole":    "energyMeter",
                                      "peerClockId": "urn:clock:sc:1",
                                      "values": [
                                          { "timestamp": "2026-12-01T21:59:54.000Z", "offset": "5 s", "phase": "sessionStart", "measurementUncertainty": "25 ms" },
                                          { "timestamp": "2026-12-01T21:59:56.000Z", "offset": "5 s", "phase": "sessionEnd",   "measurementUncertainty": "25 ms" }
                                      ]
                                  }
                              ],
                              "measurements": [
                                  {
                                      "energyMeterId": "urn:meter:1",
                                      "clockId":       "urn:clock:sc:1",
                                      "name":          "ENERGY_TOTAL",
                                      "obis":          "1-0:1.8.0*255",
                                      "unit":          "kWh",
                                      "scale":         0,
                                      "alreadyScaled": true,
                                      "values": [
                                          { "timestamp": "2026-12-01T22:00:00.050Z", "value": 0, "paginationId": "T2" }
                                      ]
                                  }
                              ],
                              "evMeasurements": [
                                  {
                                      "energyMeterId":     "urn:ev-meter:1",
                                      "clockId":           "urn:clock:ev:1",
                                      "measuringPoint":    "inlet",
                                      "direction":         "charge",
                                      "independentOfEVSE": true,
                                      "name":              "EV_ENERGY_CHARGED",
                                      "obis":              "1-0:1.8.0*255",
                                      "values": [
                                          { "timestamp": "2026-12-01T21:59:55.100Z", "value": "50.0 kWh", "scheduledRequestId": "urn:meter-req:4711:tariff-2200", "paginationId": "EV2" }
                                      ]
                                  }
                              ]
                          }
                          """);

            session["measurements"]![0]!["values"]![0]!["value"]  = new JValue(100.0m);
            session["scheduledReadingRequests"]                    = new JArray(req.DeepClone());

            var doc = new JObject(
                          new JProperty("chargingStations", new JArray(new JObject(
                              new JProperty("@id",         "urn:station:sched"),
                              new JProperty("publicKeys",  new JArray(BuildKeyEntry(stationKeyId, "urn:station:sched", "ECDSA-secp256r1", stationKeyPair.PublicKey, "station", [ "scheduleReadings" ])))
                          )))
                      );

            var results = ScheduledReadingVerification.VerifyScheduledReadingRequests(new JArray(req.DeepClone()), session, doc);

            Assert.Multiple(() => {
                Assert.That(results[0].Status,                    Is.EqualTo(EVVerificationStatus.Warning));
                Assert.That(results[0].StationFulfilled,          Is.True);
                Assert.That(results[0].EVFulfilled,               Is.True);
                Assert.That(results[0].StationObservedDeviation,  Is.EqualTo("50 ms"));
                Assert.That(results[0].EVObservedDeviation,       Is.EqualTo("100 ms"));
            });

            var issuingSession = (JObject) session.DeepClone();
            issuingSession["chargingStationId"] = "urn:station:sched";

            var boundRequest = (JObject) req.DeepClone();
            boundRequest["signatureContext"]  = EVSignaturePolicy.CreateEVSignatureContext(EVReceipt.ScheduledReading, issuingSession);
            boundRequest["signatures"]        = new JArray(SignObjectJCS(boundRequest, stationKeyId, "ECDSA-secp256r1-SHA256", stationKeyPair.PrivateKey, [ "signatures", "acknowledgement", "fulfillment" ], "chargingStation"));

            var bound = ScheduledReadingVerification.VerifyScheduledReadingRequests(new JArray(boundRequest),
                                                                                   issuingSession,
                                                                                   doc,
                                                                                   [ Pin(stationKeyId, "urn:station:sched", "ECDSA-secp256r1", stationKeyPair.PublicKey, "station", [ "scheduleReadings" ]) ]);

            Assert.That(bound[0].Status,                                                Is.EqualTo(EVVerificationStatus.Valid));
            Assert.That(bound[0].SignatureVerification.Assessments[0].CoveredProperties,  Does.Not.Contain("fulfillment"));

            // Missed reading documented by SCHEDULED_READING_MISSED
            var missedSession = (JObject) session.DeepClone();
            missedSession["evMeasurements"]              = new JArray();
            missedSession["legallyRelevantLogMessages"]  = ParseJSON("""
                                                           {
                                                               "messages": [
                                                                   {
                                                                       "timestamp": "2026-12-01T22:00:02.000Z",
                                                                       "code":      "SCHEDULED_READING_MISSED",
                                                                       "data":      { "requestId": "urn:meter-req:4711:tariff-2200" }
                                                                   }
                                                               ]
                                                           }
                                                           """)["messages"];

            var missedResults = ScheduledReadingVerification.VerifyScheduledReadingRequests(new JArray(req.DeepClone()), missedSession, doc);

            Assert.That(missedResults[0].Status,               Is.EqualTo(EVVerificationStatus.Warning));
            Assert.That(missedResults[0].EVFulfilled,          Is.False);
            Assert.That(missedResults[0].MissedLogEventFound,  Is.True);

        }

        #endregion

        #region VerifiesControlPilotEventsWithClockAlignment()

        /// <summary>
        /// CP_STATE_CHANGED events in the legally relevant log messages verify
        /// with clock alignment.
        /// </summary>
        [Test]
        public void VerifiesControlPilotEventsWithClockAlignment()
        {

            var evKeyPair  = SignatureSuites.Get("Ed448").GenerateKeyPair();
            var evKeyId    = "urn:key:ev:cp";

            var evPlugIn = ParseJSON("""
                           {
                               "@id":      "urn:event:4711:ev-cp-1",
                               "@context": "https://open.charging.cloud/contexts/legallyRelevantLogMessages/evControlPilot/1.0",
                               "timestamp": "2026-12-01T21:44:45.000Z",
                               "code":      "CP_STATE_CHANGED",
                               "data": {
                                   "issuerRole":    "electricVehicle",
                                   "previousState": "A",
                                   "currentState":  "B",
                                   "milestone":     "plugIn"
                               }
                           }
                           """);

            evPlugIn["signatures"] = new JArray(SignObjectJCS(evPlugIn, evKeyId, "EdDSA-Ed448", evKeyPair.PrivateKey, [ "signatures" ], "vehicle", "iso15118-20-vehicle"));

            var stationPlugIn = ParseJSON("""
                                {
                                    "@id":       "urn:event:4711:sc-cp-1",
                                    "timestamp": "2026-12-01T21:44:45.250Z",
                                    "code":      "CP_STATE_CHANGED",
                                    "data": {
                                        "issuerRole":    "chargingStation",
                                        "previousState": "A",
                                        "currentState":  "B",
                                        "milestone":     "plugIn"
                                    }
                                }
                                """);

            var session = ParseJSON("""
                          {
                              "@id": "urn:session:cp",
                              "clockComparisons": [
                                  {
                                      "@id":         "urn:clock-cmp:cp",
                                      "name":        "CLOCK_OFFSET_STATION_CONTROLLER",
                                      "method":      "four-timestamp-exchange",
                                      "evClock":     { "clockId": "urn:clock:ev:cp" },
                                      "peerRole":    "stationController",
                                      "peerClockId": "urn:clock:sc:cp",
                                      "values": [
                                          { "timestamp": "2026-12-01T21:44:45.000Z", "offset": "200 ms", "phase": "sessionStart", "measurementUncertainty": "20 ms" }
                                      ]
                                  }
                              ]
                          }
                          """);

            session["legallyRelevantLogMessages"] = new JArray(evPlugIn, stationPlugIn);

            var doc = new JObject(
                          new JProperty("electricVehicles", new JArray(new JObject(
                              new JProperty("@id",         "urn:ev:cp"),
                              new JProperty("publicKeys",  new JArray(BuildKeyEntry(evKeyId, "urn:ev:cp", "EdDSA-Ed448", evKeyPair.PublicKey, "iso15118-20-vehicle", [ "signCPEvents" ])))
                          )))
                      );

            var cpResult = EVReconciliation.VerifyControlPilotEvents(session, doc);

            Assert.That(cpResult,                                                       Is.Not.Null);
            Assert.That(cpResult!.Events,                                               Has.Count.EqualTo(2));
            Assert.That(cpResult.Events[0].SignatureVerification.Status,                Is.EqualTo(DocumentSignaturesStatus.AllValid));

            // EV 21:44:45.000Z + 200ms = 21:44:45.200Z vs station 21:44:45.250Z => +50ms difference!
            Assert.That(cpResult.MilestoneComparisons[0].Milestone?.ToString(),         Is.EqualTo("plugIn"));
            Assert.That(cpResult.MilestoneComparisons[0].EVAlignedTimestamp,            Is.EqualTo("2026-12-01T21:44:45.200Z"));
            Assert.That(cpResult.MilestoneComparisons[0].Difference,                    Is.EqualTo("50 ms"));

            // The event inside the session is the same object, like upstream's shared reference.
            var sessionEvent = (JObject) session["legallyRelevantLogMessages"]![0]!;
            var boundSession = (JObject) session.DeepClone();
            boundSession["electricVehicleId"] = "urn:ev:cp";

            sessionEvent["signatureContext"]  = EVSignaturePolicy.CreateEVSignatureContext(EVReceipt.ControlPilot, boundSession);
            sessionEvent["signatures"]        = new JArray(SignObjectJCS(sessionEvent, evKeyId, "EdDSA-Ed448", evKeyPair.PrivateKey, [ "signatures" ], "vehicle"));
            boundSession["legallyRelevantLogMessages"]![0]!.Replace(sessionEvent.DeepClone());

            var bound = EVReconciliation.VerifyControlPilotEvents(boundSession,
                                                                 doc,
                                                                 [ Pin(evKeyId, "urn:ev:cp", "EdDSA-Ed448", evKeyPair.PublicKey, "iso15118-20-vehicle", [ "signCPEvents" ]) ]);

            Assert.That(bound?.Events[0].SignatureVerification.Assessments[0].Authorization,  Is.EqualTo(EVSignatureAuthorization.Authorized));

        }

        #endregion

        #region NormalizesStationReadingsInReconciliation(Label, ...)

        /// <summary>
        /// Station readings are normalized to energy in the reconciliation.
        /// </summary>
        [TestCase("positive scale",        2,   null,  null,   null,  null,     false,  "0.1 kWh")]
        [TestCase("negative scale",        -1,  null,  null,   null,  null,     false,  "0.0001 kWh")]
        [TestCase("already scaled",        2,   true,  null,   null,  null,     false,  "0.001 kWh")]
        [TestCase("encoded Wh",            0,   null,  null,   30,    null,     false,  "0.001 kWh")]
        [TestCase("power with encoded Wh", 0,   null,  "W",    30,    null,     false,  null)]
        [TestCase("legacy EDL40",          2,   null,  null,   null,  "EDL40",  false,  "0.001 kWh")]
        [TestCase("legacy PCDF",           2,   null,  null,   null,  "PCDF",   false,  "0.001 kWh")]
        [TestCase("explicit raw PCDF",     2,   false, null,   null,  "PCDF",   false,  "0.1 kWh")]
        [TestCase("BSM sample scales",     0,   null,  null,   null,  null,     true,   "0.01 kWh")]
        public void NormalizesStationReadingsInReconciliation(String    Label,
                                                              Int32     Scale,
                                                              Boolean?  AlreadyScaled,
                                                              String?   Unit,
                                                              Int32?    UnitEncoded,
                                                              String?   Context,
                                                              Boolean   BSM,
                                                              String?   Delta)
        {

            var measurement = new JObject(
                                  new JProperty("energyMeterId",  "station"),
                                  new JProperty("name",           "ENERGY_TOTAL"),
                                  new JProperty("obis",           "1-0:1.8.0*255")
                              );

            var unit = Unit ?? (UnitEncoded == 30 ? null : "Wh");

            if (unit        is not null) measurement["unit"]           = unit;
            if (UnitEncoded is not null) measurement["unitEncoded"]    = UnitEncoded.Value;
                                         measurement["scale"]          = Scale;
            if (AlreadyScaled is not null) measurement["alreadyScaled"]  = AlreadyScaled.Value;

            if (BSM)
                measurement["phenomena"] = new JArray(new JObject(
                                               new JProperty("value",  "value"),
                                               new JProperty("unit",   "Wh"),
                                               new JProperty("scale",  3)
                                           ));

            var first   = new JObject(new JProperty("timestamp", "2026-12-01T10:00:00Z"), new JProperty("value", new JValue(10m)));
            var second  = new JObject(new JProperty("timestamp", "2026-12-01T11:00:00Z"), new JProperty("value", new JValue(BSM ? 2m : 11m)));

            if (BSM)
            {
                first ["RCR_SF"] = 0;
                second["RCR_SF"] = 1;
            }

            measurement["values"] = new JArray(first, second);

            var session = new JObject(new JProperty("@id", "session"));

            if (Context is not null)
                session["@context"] = $"https://open.charging.cloud/contexts/SessionSignatureFormats/{Context}+json";

            session["measurements"]    = new JArray(measurement);
            session["evMeasurements"]  = ParseJSON("""
                                         {
                                             "evMeasurements": [
                                                 {
                                                     "energyMeterId":     "ev",
                                                     "name":              "EV_ENERGY_CHARGED",
                                                     "direction":         "charge",
                                                     "measuringPoint":    "inlet",
                                                     "obis":              "1-0:1.8.0*255",
                                                     "independentOfEVSE": true,
                                                     "values":            []
                                                 }
                                             ]
                                         }
                                         """)["evMeasurements"];

            Assert.That(EVMeasurementVerification.VerifySessionEVData(session, new JObject())?.ReconciliationResult?.Charge?.StationEnergy,  Is.EqualTo(Delta), Label);

        }

        #endregion

        #region SubtractsExactJoules()

        /// <summary>
        /// Exact joules are subtracted even when both displayed kWh totals
        /// round to the same value.
        /// </summary>
        [Test]
        public void SubtractsExactJoules()
        {

            var timestamp  = "2026-12-01T10:00:00Z";
            var base10     = BigInteger.Pow(10, 40);

            var session    = new JObject(
                                 new JProperty("@id",           "session"),
                                 new JProperty("measurements",  new JArray(new JObject(
                                     new JProperty("name",           "ENERGY_TOTAL"),
                                     new JProperty("obis",           "1-0:1.8.0*255"),
                                     new JProperty("unit",           "J"),
                                     new JProperty("scale",          0),
                                     new JProperty("energyMeterId",  "station"),
                                     new JProperty("values",         new JArray(
                                         new JObject(new JProperty("timestamp", timestamp),              new JProperty("value", new JValue(BigInteger.Zero))),
                                         new JObject(new JProperty("timestamp", "2026-12-01T11:00:00Z"), new JProperty("value", new JValue(base10 + 2)))
                                     ))
                                 ))),
                                 new JProperty("evMeasurements",  new JArray(new JObject(
                                     new JProperty("name",               "EV_ENERGY_CHARGED"),
                                     new JProperty("obis",               "1-0:1.8.0*255"),
                                     new JProperty("energyMeterId",      "ev"),
                                     new JProperty("direction",          "charge"),
                                     new JProperty("measuringPoint",     "inlet"),
                                     new JProperty("independentOfEVSE",  true),
                                     new JProperty("values",             new JArray(
                                         new JObject(new JProperty("timestamp", timestamp),              new JProperty("value", "0 J")),
                                         new JObject(new JProperty("timestamp", "2026-12-01T11:00:00Z"), new JProperty("value", $"{base10 + 1} J"))
                                     ))
                                 )))
                             );

            var charge = EVMeasurementVerification.VerifySessionEVData(session, new JObject())?.ReconciliationResult?.Charge;

            Assert.That(charge?.EVEnergy,    Is.EqualTo(charge?.StationEnergy));
            Assert.That(charge?.Difference,  Is.EqualTo("0.0000002777777777777777777777777777777778 kWh"));

        }

        #endregion

        #region ReconcilesV2GAndDetectsOmittedRejections()

        /// <summary>
        /// V2G charge, discharge and auxiliary energy reconcile, and
        /// ReconcileDualCTRs detects omitted rejections.
        /// </summary>
        [Test]
        public void ReconcilesV2GAndDetectsOmittedRejections()
        {

            var evKeyPair  = SignatureSuites.Get("ECDSA-P521").GenerateKeyPair();
            var evKeyId    = "urn:key:ev:dual";

            var rejectedConfirm = ParseJSON("""
                                  {
                                      "@id":                      "urn:ev-confirm:dual:reject-1",
                                      "sequenceNumber":           1,
                                      "previousConfirmationHash": null,
                                      "timestamp":                "2026-12-01T22:15:00.410Z",
                                      "electricVehicleId":        "urn:ev:dual",
                                      "protocol":                 "ISO15118-20",
                                      "decision":                 "rejected",
                                      "errorCode":                "METERING_DEVIATION_EXCEEDED",
                                      "description": {
                                          "en": "Station meter reading is 11% too high.",
                                          "de": "Stationszähler liegt 11 % zu hoch."
                                      },
                                      "stationReadingRef": {
                                          "energyMeterId":  "urn:meter:dual",
                                          "paginationId":   "T2",
                                          "timestamp":      "2026-12-01T22:15:00.000Z",
                                          "reading":        "1307.620 kWh",
                                          "rawPayloadHash": "sha256:abc123"
                                      }
                                  }
                                  """);

            rejectedConfirm["signatures"] = new JArray(SignObjectJCS(rejectedConfirm, evKeyId, "ECDSA-secp521r1-SHA512", evKeyPair.PrivateKey, [ "signatures", "stationCountersignatures", "verificationResult" ], "vehicle", "iso15118-20-vehicle"));

            var stationCTR = ParseJSON("""
                             {
                                 "@id":       "urn:ctr:station-invoice",
                                 "@context":  "https://open.charging.cloud/contexts/CTR+json",
                                 "begin":     "2026-12-01T21:45:00Z",
                                 "end":       "2026-12-01T22:15:00Z",
                                 "certainty": 1,
                                 "chargingSessions": [
                                     {
                                         "@id":    "urn:session:dual-1",
                                         "EVSEId": "DE*GEF*E1*1",
                                         "measurements": [
                                             {
                                                 "energyMeterId": "urn:meter:dual",
                                                 "name":          "ENERGY_TOTAL",
                                                 "obis":          "1-0:1.8.0*255",
                                                 "unit":          "kWh",
                                                 "scale":         -3,
                                                 "alreadyScaled": false,
                                                 "values": [
                                                     { "timestamp": "2026-12-01T21:45:00.000Z", "value": 1234000, "paginationId": "T1" },
                                                     { "timestamp": "2026-12-01T22:15:00.000Z", "value": 1307620, "paginationId": "T2" }
                                                 ]
                                             }
                                         ]
                                     }
                                 ]
                             }
                             """);

            var vehicleCTR = ParseJSON("""
                             {
                                 "@id":       "urn:ctr:vehicle-export",
                                 "@context":  [ "https://open.charging.cloud/contexts/CTR+json", "https://open.charging.cloud/contexts/CTR-EV/v1+json" ],
                                 "begin":     "2026-12-01T21:45:00Z",
                                 "end":       "2026-12-01T22:15:00Z",
                                 "certainty": 1,
                                 "electricVehicles": [
                                     {
                                         "@id": "urn:ev:dual",
                                         "energyMeters": [
                                             { "@id": "urn:ev-meter:dual:inlet", "measuringPoint": "inlet",     "calibrated": false },
                                             { "@id": "urn:ev-meter:dual:aux",   "measuringPoint": "auxiliary", "calibrated": false }
                                         ]
                                     }
                                 ],
                                 "chargingSessions": [
                                     {
                                         "@id":               "urn:session:dual-1",
                                         "EVSEId":            "DE*GEF*E1*1",
                                         "electricVehicleId": "urn:ev:dual",
                                         "evMeasurements": [
                                             {
                                                 "energyMeterId":     "urn:ev-meter:dual:inlet",
                                                 "electricVehicleId": "urn:ev:dual",
                                                 "measuringPoint":    "inlet",
                                                 "direction":         "charge",
                                                 "independentOfEVSE": true,
                                                 "name":              "EV_ENERGY_CHARGED",
                                                 "obis":              "1-0:1.8.0*255",
                                                 "valueType":         "counter",
                                                 "values": [
                                                     { "timestamp": "2026-12-01T21:45:00.000Z", "value": "48210.000 kWh" },
                                                     { "timestamp": "2026-12-01T22:15:00.000Z", "value": "48276.000 kWh" }
                                                 ]
                                             },
                                             {
                                                 "energyMeterId":     "urn:ev-meter:dual:aux",
                                                 "electricVehicleId": "urn:ev:dual",
                                                 "measuringPoint":    "auxiliary",
                                                 "direction":         "auxiliary",
                                                 "independentOfEVSE": true,
                                                 "name":              "EV_ENERGY_AUXILIARY",
                                                 "obis":              "1-0:1.8.0*255",
                                                 "valueType":         "counter",
                                                 "values": [
                                                     { "timestamp": "2026-12-01T21:45:00.000Z", "value": "0.000 kWh" },
                                                     { "timestamp": "2026-12-01T22:15:00.000Z", "value": "0.500 kWh" }
                                                 ]
                                             }
                                         ]
                                     }
                                 ]
                             }
                             """);

            vehicleCTR["electricVehicles"]![0]!["publicKeys"]       = new JArray(BuildKeyEntry(evKeyId, "urn:ev:dual", "ECDSA-secp521r1", evKeyPair.PublicKey, "iso15118-20-vehicle", [ "signEVConfirmations" ]));
            vehicleCTR["chargingSessions"]![0]!["evConfirmations"]  = new JArray(rejectedConfirm);

            var mergeResult = EVDualCTRMerge.ReconcileDualCTRs(stationCTR, vehicleCTR);

            Assert.That(mergeResult.SessionComparisons[0].ConflictingStationReadings,                                                   Is.Empty);
            Assert.That(mergeResult.Status,                                                                                             Is.EqualTo(EVVerificationStatus.Warning));
            Assert.That(mergeResult.SessionComparisons[0].OmittedRejectionIds.Select(id => id?.ToString()),                             Is.EqualTo(new[] { "urn:ev-confirm:dual:reject-1" }));
            Assert.That(mergeResult.SessionComparisons[0].Findings.Any(finding => finding.Code == "DUAL_CTR_OMITTED_REJECTION_UNPROVEN"),  Is.True);

            var mergedCTR      = mergeResult.MergedCTR;
            var mergedSession  = mergedCTR["chargingSessions"]?[0] as JObject;

            Assert.That(mergedSession,  Is.Not.Null);

            var evVerif = EVMeasurementVerification.VerifySessionEVData(mergedSession!, mergedCTR);

            Assert.That(evVerif,  Is.Not.Null);

            Assert.Multiple(() => {
                Assert.That(evVerif!.EVConfirmationResults?[0].StationReadingMatched,     Is.Null);
                Assert.That(evVerif.ReconciliationResult?.Charge?.StationEnergy,          Is.EqualTo("73.62 kWh"));
                Assert.That(evVerif.ReconciliationResult?.Charge?.EVEnergy,               Is.EqualTo("66 kWh"));
                Assert.That(evVerif.ReconciliationResult?.Charge?.Difference,             Is.EqualTo("7.62 kWh"));
                Assert.That(evVerif.ReconciliationResult?.AuxiliaryEnergy,                Is.EqualTo("0.5 kWh"));
            });

            var summary = EVMeasurementVerification.BuildEVSessionDetailSummary(evVerif!);

            Assert.That(summary.RejectedConfirmations,  Is.EqualTo(1));
            Assert.That(summary.EVSeriesCount,          Is.EqualTo(2));

        }

        #endregion

        #region DetectsConflictingConfirmationsAndMergesCountersignatures()

        /// <summary>
        /// Conflicting independently signed confirmations (accepted vs.
        /// rejected) are detected with both originals preserved, while
        /// identical confirmations merge their extra countersignatures.
        /// </summary>
        [Test]
        public void DetectsConflictingConfirmationsAndMergesCountersignatures()
        {

            var evKeyPair  = SignatureSuites.Get("ECDSA-P256").GenerateKeyPair();
            var stKeyPair  = SignatureSuites.Get("ECDSA-P256").GenerateKeyPair();

            var evKey      = new DocumentPublicKey("ECDSA-secp256r1", [ "SubjectPublicKeyInfo", "DER", "base64" ], Convert.ToBase64String(evKeyPair.PublicKey), [ "signEVConfirmations" ]) {
                                 Id               = "ev-p5",
                                 Subject          = "urn:ev:p5",
                                 CertificateRole  = "iso15118-20-vehicle"
                             };

            var stKey      = new DocumentPublicKey("ECDSA-secp256r1", [ "SubjectPublicKeyInfo", "DER", "base64" ], Convert.ToBase64String(stKeyPair.PublicKey), [ "countersignEV" ]) {
                                 Id               = "st-p5",
                                 Subject          = "urn:station:p5",
                                 CertificateRole  = "station"
                             };

            var sessionId  = "urn:session:p5-conflict";
            var ctx        = EVSignaturePolicy.CreateEVSignatureContext(EVReceipt.Confirmation, new JObject(
                                                                                                    new JProperty("@id",                sessionId),
                                                                                                    new JProperty("electricVehicleId",  "urn:ev:p5"),
                                                                                                    new JProperty("chargingStationId",  "urn:station:p5")
                                                                                                ));

            JObject Confirmation(String Id, String Timestamp, String Decision, String Reading, String? ErrorCode = null)
            {

                var confirmation = new JObject(
                                       new JProperty("@id",        Id),
                                       new JProperty("timestamp",  Timestamp),
                                       new JProperty("decision",   Decision)
                                   );

                if (ErrorCode is not null)
                    confirmation["errorCode"] = ErrorCode;

                confirmation["signatureContext"]   = ctx.DeepClone();
                confirmation["stationReadingRef"]  = new JObject(
                                                         new JProperty("energyMeterId",   "M1"),
                                                         new JProperty("timestamp",       Timestamp),
                                                         new JProperty("reading",         Reading),
                                                         new JProperty("rawPayloadHash",  "sha256:" + String.Concat(Enumerable.Repeat("00", 32)))
                                                     );

                confirmation["signatures"]         = new JArray(SignObjectJCS(confirmation, "ev-p5", "ECDSA-secp256r1-SHA256", evKeyPair.PrivateKey, [ "signatures", "stationCountersignatures", "result" ], "electricVehicle", "iso15118-20-vehicle"));

                return confirmation;

            }

            var acceptedConfirm    = Confirmation("urn:confirm:same-id", "2026-12-01T22:00:00Z", "accepted", "10 kWh");
            var rejectedConfirm    = Confirmation("urn:confirm:same-id", "2026-12-01T22:00:00Z", "rejected", "10 kWh", "ENERGY_MISMATCH");
            var sharedConfirm      = Confirmation("urn:confirm:shared",  "2026-12-01T21:50:00Z", "accepted", "5 kWh");

            var sharedWithCounter  = (JObject) sharedConfirm.DeepClone();
            sharedWithCounter["stationCountersignatures"] = new JArray(SignObjectJCS(sharedWithCounter, "st-p5", "ECDSA-secp256r1-SHA256", stKeyPair.PrivateKey, [ "stationCountersignatures", "result" ], "chargingStation", "station"));

            JObject CTR(String Id, params JObject[] Confirmations)

                => new (
                       new JProperty("@id",               Id),
                       new JProperty("@context",          new JArray("https://open.charging.cloud/contexts/CTR+json", ChargeTransparencyRecord.CTREVExtensionContext)),
                       new JProperty("begin",             "2026-12-01T21:45:00Z"),
                       new JProperty("end",               "2026-12-01T22:15:00Z"),
                       new JProperty("certainty",         1),
                       new JProperty("chargingSessions",  new JArray(new JObject(
                           new JProperty("@id",                sessionId),
                           new JProperty("chargingStationId",  "urn:station:p5"),
                           new JProperty("electricVehicleId",  "urn:ev:p5"),
                           new JProperty("evConfirmations",    new JArray(Confirmations))
                       )))
                   );

            var stationCTR  = CTR("urn:ctr:st-p5", acceptedConfirm, sharedConfirm);
            var vehicleCTR  = CTR("urn:ctr:ev-p5", rejectedConfirm, sharedWithCounter);

            var res         = EVDualCTRMerge.ReconcileDualCTRs(stationCTR, vehicleCTR, [ evKey, stKey ]);
            var comp        = res.SessionComparisons[0];

            Assert.Multiple(() => {
                Assert.That(res.Status,                                                                      Is.EqualTo(EVVerificationStatus.Invalid));
                Assert.That(comp.Status,                                                                     Is.EqualTo(EVVerificationStatus.Invalid));
                Assert.That(comp.Findings.Any(finding => finding.Code == "DUAL_CTR_CONFIRMATION_CONFLICT"),  Is.True);
                Assert.That(comp.ConfirmationConflicts,                                                      Has.Count.EqualTo(1));
                Assert.That(comp.ConfirmationConflicts?[0].ConfirmationId?.ToString(),                       Is.EqualTo("urn:confirm:same-id"));
                Assert.That(comp.ConfirmationConflicts?[0].Station[0]["decision"]?.Value<String>(),          Is.EqualTo("accepted"));
                Assert.That(comp.ConfirmationConflicts?[0].Vehicle[0]["decision"]?.Value<String>(),          Is.EqualTo("rejected"));
            });

            var mergedShared = (res.MergedCTR["chargingSessions"]?[0]?["evConfirmations"] as JArray)?.
                                   OfType<JObject>().
                                   FirstOrDefault(confirmation => confirmation["@id"]?.Value<String>() == "urn:confirm:shared");

            Assert.That((mergedShared?["stationCountersignatures"] as JArray)?.Count,  Is.EqualTo(1));

        }

        #endregion

        #region ReportsAmbiguousSessionMatchingAndUnsignedStatus()

        /// <summary>
        /// Ambiguous EVSE session matching is reported, and an unsigned-only
        /// dual-CTR status propagates.
        /// </summary>
        [Test]
        public void ReportsAmbiguousSessionMatchingAndUnsignedStatus()
        {

            var ambiguousStation = ParseJSON("""
                                   {
                                       "@id": "urn:ctr:ambig-st", "@context": "https://open.charging.cloud/contexts/CTR+json",
                                       "begin": "2026-12-01T10:00:00Z", "end": "2026-12-01T11:00:00Z", "certainty": 1,
                                       "chargingSessions": [
                                           { "@id": "s-a", "EVSEId": "DE*TEST*E1", "begin": "2026-12-01T10:00:00Z", "end": "2026-12-01T10:40:00Z" },
                                           { "@id": "s-b", "EVSEId": "DE*TEST*E1", "begin": "2026-12-01T10:20:00Z", "end": "2026-12-01T11:00:00Z" }
                                       ]
                                   }
                                   """);

            var vehicleWithOverlap = ParseJSON("""
                                     {
                                         "@id": "urn:ctr:ambig-ev", "@context": [ "https://open.charging.cloud/contexts/CTR+json", "https://open.charging.cloud/contexts/CTR-EV/v1+json" ],
                                         "begin": "2026-12-01T10:00:00Z", "end": "2026-12-01T11:00:00Z", "certainty": 1,
                                         "chargingSessions": [
                                             { "@id": "ev-only-id", "EVSEId": "DE*TEST*E1", "begin": "2026-12-01T10:15:00Z", "end": "2026-12-01T10:45:00Z" }
                                         ]
                                     }
                                     """);

            var ambigRes = EVDualCTRMerge.ReconcileDualCTRs(ambiguousStation, vehicleWithOverlap);

            Assert.That(ambigRes.Status,                                                                              Is.EqualTo(EVVerificationStatus.Warning));
            Assert.That(ambigRes.SessionComparisons[0].MatchedInBoth,                                                 Is.False);
            Assert.That(ambigRes.SessionComparisons[0].Findings.Any(finding => finding.Code == "DUAL_CTR_SESSION_AMBIGUOUS"),  Is.True);

            var unsignedStation = ParseJSON("""
                                  {
                                      "@id": "urn:ctr:uns-st", "@context": "https://open.charging.cloud/contexts/CTR+json",
                                      "begin": "2026-12-01T10:00:00Z", "end": "2026-12-01T11:00:00Z", "certainty": 1,
                                      "chargingSessions": [ { "@id": "s-uns", "EVSEId": "DE*TEST*E1" } ]
                                  }
                                  """);

            var unsignedVehicle = ParseJSON("""
                                  {
                                      "@id": "urn:ctr:uns-ev", "@context": [ "https://open.charging.cloud/contexts/CTR+json", "https://open.charging.cloud/contexts/CTR-EV/v1+json" ],
                                      "begin": "2026-12-01T10:00:00Z", "end": "2026-12-01T11:00:00Z", "certainty": 1,
                                      "chargingSessions": [ { "@id": "s-uns", "EVSEId": "DE*TEST*E1" } ]
                                  }
                                  """);

            var unsRes = EVDualCTRMerge.ReconcileDualCTRs(unsignedStation, unsignedVehicle);

            Assert.That(unsRes.Status,                        Is.EqualTo(EVVerificationStatus.Unsigned));
            Assert.That(unsRes.SessionComparisons[0].Status,  Is.EqualTo(EVVerificationStatus.Unsigned));

        }

        #endregion

        #region ReconcilesBMSChargeAuxiliaryAndV2GDischarge()

        /// <summary>
        /// BMS charge, auxiliary and V2G discharge reconcile with clock
        /// uncertainty; two meters per direction are disambiguated, and a
        /// falsely declared withinTolerance is flagged.
        /// </summary>
        [Test]
        public void ReconcilesBMSChargeAuxiliaryAndV2GDischarge()
        {

            var session = ParseJSON("""
                          {
                              "@id": "urn:session:p5-balance",
                              "clockComparisons": [
                                  {
                                      "@id": "urn:clk:p5",
                                      "name": "CLOCK_OFFSET_ENERGY_METER",
                                      "protocol": "ISO15118-20",
                                      "method": "four-timestamp-exchange",
                                      "evClock": { "clockId": "clk-ev", "referenceSource": "GNSS", "synchronized": true },
                                      "peerRole": "energyMeter",
                                      "peerClockId": "clk-meter",
                                      "values": [
                                          { "timestamp": "2026-12-01T10:00:00.000Z", "offset": "(100 ±15) ms", "phase": "sessionStart" },
                                          { "timestamp": "2026-12-01T10:30:00.000Z", "offset": "(100 ±15) ms", "phase": "sessionEnd" }
                                      ]
                                  }
                              ],
                              "measurements": [
                                  {
                                      "energyMeterId": "ST-CHARGE-1", "clockId": "clk-meter", "name": "ENERGY_TOTAL", "obis": "1-b:1.8.0", "unit": "kWh", "scale": 0,
                                      "values": [
                                          { "timestamp": "2026-12-01T10:00:00.105Z", "value": 100.000, "measurementUncertainty": "0.050 kWh" },
                                          { "timestamp": "2026-12-01T10:30:00.095Z", "value": 110.000, "measurementUncertainty": "0.050 kWh" }
                                      ]
                                  },
                                  {
                                      "energyMeterId": "ST-CHARGE-2", "clockId": "clk-meter", "name": "ENERGY_TOTAL", "obis": "1-b:1.8.0", "unit": "kWh", "scale": 0,
                                      "values": [
                                          { "timestamp": "2026-12-01T10:00:00.105Z", "value": 0.000, "measurementUncertainty": "0.050 kWh" },
                                          { "timestamp": "2026-12-01T10:30:00.095Z", "value": 1.000, "measurementUncertainty": "0.050 kWh" }
                                      ]
                                  },
                                  {
                                      "energyMeterId": "ST-CHARGE-1", "clockId": "clk-meter", "name": "ENERGY_DISCHARGED", "obis": "1-b:2.8.0", "unit": "kWh", "scale": 0,
                                      "values": [
                                          { "timestamp": "2026-12-01T10:00:00.105Z", "value": 50.000, "measurementUncertainty": "0.050 kWh" },
                                          { "timestamp": "2026-12-01T10:30:00.095Z", "value": 54.500, "measurementUncertainty": "0.050 kWh" }
                                      ]
                                  }
                              ],
                              "evMeasurements": [
                                  {
                                      "energyMeterId": "EV-BMS-1", "clockId": "clk-ev", "measuringPoint": "bms", "direction": "charge",
                                      "independentOfEVSE": true, "name": "EV_ENERGY_CHARGED", "obis": "1-0:1.8.0*255", "valueType": "counter",
                                      "values": [
                                          { "timestamp": "2026-12-01T10:00:00.000Z", "value": "(10.000 ±0.050) kWh, k=2" },
                                          { "timestamp": "2026-12-01T10:30:00.000Z", "value": "(19.000 ±0.050) kWh, k=2" }
                                      ]
                                  },
                                  {
                                      "energyMeterId": "EV-BMS-2", "clockId": "clk-ev", "measuringPoint": "bms", "direction": "charge",
                                      "independentOfEVSE": true, "name": "EV_ENERGY_CHARGED", "obis": "1-0:1.8.0*255", "valueType": "counter",
                                      "values": [
                                          { "timestamp": "2026-12-01T10:00:00.000Z", "value": "(0.000 ±0.050) kWh, k=2" },
                                          { "timestamp": "2026-12-01T10:30:00.000Z", "value": "(1.000 ±0.050) kWh, k=2" }
                                      ]
                                  },
                                  {
                                      "energyMeterId": "EV-AUX-1", "clockId": "clk-ev", "measuringPoint": "auxiliary", "direction": "auxiliary",
                                      "independentOfEVSE": true, "name": "EV_ENERGY_AUXILIARY", "obis": "1-0:1.8.0*255", "valueType": "counter",
                                      "values": [
                                          { "timestamp": "2026-12-01T10:00:00.000Z", "value": "(0.000 ±0.020) kWh, k=2" },
                                          { "timestamp": "2026-12-01T10:30:00.000Z", "value": "(0.500 ±0.020) kWh, k=2" }
                                      ]
                                  },
                                  {
                                      "energyMeterId": "EV-BMS-1", "clockId": "clk-ev", "measuringPoint": "inlet", "direction": "discharge",
                                      "independentOfEVSE": true, "name": "EV_ENERGY_DISCHARGED", "obis": "1-0:2.8.0*255", "valueType": "counter",
                                      "values": [
                                          { "timestamp": "2026-12-01T10:00:00.000Z", "value": "(20.000 ±0.050) kWh, k=2" },
                                          { "timestamp": "2026-12-01T10:30:00.000Z", "value": "(25.000 ±0.050) kWh, k=2" }
                                      ]
                                  }
                              ],
                              "evReconciliation": {
                                  "stationEnergyMeterId": "ST-CHARGE-1",
                                  "evPrimaryEnergyMeterId": "EV-BMS-1",
                                  "evAuxiliaryEnergyMeterId": "EV-AUX-1",
                                  "clockComparisonSeriesIds": [ "urn:clk:p5" ],
                                  "directions": {
                                      "charge": {
                                          "stationEnergy":      "10.000 kWh",
                                          "evEnergy":           "9.000 kWh",
                                          "estimatedCableLoss": "(0.200 ±0.050) kWh, k=2",
                                          "estimatedObcLoss":   "(0.300 ±0.050) kWh, k=2",
                                          "verdict":            "withinTolerance"
                                      },
                                      "discharge": {
                                          "stationEnergy":      "4.500 kWh",
                                          "evEnergy":           "5.000 kWh",
                                          "estimatedCableLoss": "(0.050 ±0.050) kWh, k=2",
                                          "verdict":            "withinTolerance"
                                      }
                                  }
                              }
                          }
                          """);

            // Charge:    10.0 - 9.0 - 0.5 (aux) - 0.2 (cable) - 0.3 (obc) = 0.0 kWh
            // Discharge: (5.0 - 4.5) - 0.05 (cable) = 0.45 kWh, declared withinTolerance
            // Since ChargyCore.TS 0.23.0 neither the station uncertainty nor the declared
            // losses are used: none of them is covered by a signature.

            var evResults = EVJSON.Objects(session["evMeasurements"]).
                                   Select(series => EVMeasurementVerification.VerifyEVMeasurementSeries(series, new JObject())).
                                   ToArray();

            var rec = EVReconciliation.VerifyEVReconciliation(session, evResults);

            Assert.That(rec,  Is.Not.Null);

            Assert.Multiple(() => {
                // The station uncertainty is unsigned, so no endpoint bound and no verdict exist.
                Assert.That(rec!.Charge?.Verdict,                                                                                               Is.EqualTo("unknown"));
                Assert.That(rec.Charge?.UncertaintyBound,                                                                                       Is.Null);
                Assert.That(rec.Charge?.Findings.Any(finding => finding.Code == "RECONCILIATION_STATION_UNCERTAINTY_UNSIGNED"),               Is.True);
                // The declared cable and OBC losses are unsigned, so the BMS balance keeps them open.
                Assert.That(rec.Charge?.Difference,                                                                                             Is.EqualTo("1 kWh"));
                Assert.That(rec.Charge?.Residual,                                                                                               Is.Null);
                Assert.That(rec.Charge?.EVAuxiliaryEnergy,                                                                                      Is.EqualTo("0.5 kWh"));
                Assert.That(rec.Charge?.Findings.Select(finding => finding.Details),                                                           Is.SupersetOf(new[] {
                                "Unsigned interval estimate: estimatedCableLoss", "Unsigned interval estimate: estimatedObcLoss" }));
                Assert.That(rec.Discharge?.Findings.Select(finding => finding.Details),                                                        Does.Contain("Unsigned interval estimate: estimatedCableLoss"));

                var policy = new BalancePolicy("250 Wh", "1", "independent", AlignmentUncertainty: "1 Wh");
                foreach (var direction in new[] { rec.Charge, rec.Discharge })
                {
                    var budget = direction!.Metrology(policy)["budget"]!;
                    Assert.That(budget["terms"]!.Count(),                                                                                       Is.Zero);
                    Assert.That(budget["residual"]!.Type,                                                                                       Is.EqualTo(JTokenType.Null));
                    Assert.That((String?) budget["reason"],                                                                                     Is.EqualTo("BALANCE_UNAVAILABLE"));
                }

                Assert.That(rec.Discharge?.Verdict,                                                                                             Is.EqualTo("unknown"));
                Assert.That(rec.Discharge?.DeclaredVerdict?.ToString(),                                                                         Is.EqualTo("withinTolerance"));
                Assert.That(rec.Discharge?.Status,                                                                                              Is.EqualTo(EVVerificationStatus.Warning));
                Assert.That(rec.Discharge?.Findings.Any(finding => finding.Code == "RECONCILIATION_VERDICT_MISMATCH" && finding.Severity == EVFindingSeverity.Warning),  Is.True);
            });

            // Without evReconciliation disambiguation, two charge meters on both sides must be reported as unresolved
            var ambigSession = (JObject) session.DeepClone();
            ambigSession.Remove("evReconciliation");

            var ambigRec = EVReconciliation.VerifyEVReconciliation(ambigSession, evResults);

            Assert.That(ambigRec?.Charge?.Verdict,                                                         Is.EqualTo("unknown"));
            Assert.That(ambigRec?.Charge?.Findings.Any(finding => finding.Code == "RECONCILIATION_UNRESOLVED"),  Is.True);

        }

        #endregion

        #region KeepsUnsignedLossEstimatesOutOfTheResidualAndTheEnergyBudget()

        /// <summary>
        /// A declared loss that would exactly hide 1 kWh of overbilling enters neither
        /// the residual nor the energy budget (ChargyCore.TS 8420106).
        /// </summary>
        [Test]
        public void KeepsUnsignedLossEstimatesOutOfTheResidualAndTheEnergyBudget()
        {

            static JObject Session(String MeasuringPoint)

                => ParseJSON($$"""
                   {
                       "@id": "urn:session:losses",
                       "clockComparisons": [{
                           "@id": "urn:clk:losses", "name": "CLOCK_OFFSET_ENERGY_METER", "protocol": "ISO15118-20",
                           "method": "four-timestamp-exchange", "evClock": { "clockId": "clk-ev", "referenceSource": "GNSS", "synchronized": true },
                           "peerRole": "energyMeter", "peerClockId": "clk-meter",
                           "values": [
                               { "timestamp": "2026-12-01T10:00:00.000Z", "offset": "(100 ±15) ms", "phase": "sessionStart" },
                               { "timestamp": "2026-12-01T10:30:00.000Z", "offset": "(100 ±15) ms", "phase": "sessionEnd" }
                           ]
                       }],
                       "measurements": [{
                           "energyMeterId": "ST", "clockId": "clk-meter", "name": "ENERGY_TOTAL", "obis": "1-b:1.8.0", "unit": "kWh", "scale": 0,
                           "values": [
                               { "timestamp": "2026-12-01T10:00:00.105Z", "value": 100.000, "measurementUncertainty": "0.050 kWh" },
                               { "timestamp": "2026-12-01T10:30:00.095Z", "value": 110.000, "measurementUncertainty": "0.050 kWh" }
                           ]
                       }],
                       "evMeasurements": [{
                           "energyMeterId": "EV", "clockId": "clk-ev", "measuringPoint": "{{MeasuringPoint}}", "direction": "charge", "independentOfEVSE": true,
                           "name": "EV_ENERGY_CHARGED", "obis": "1-0:1.8.0*255", "valueType": "counter",
                           "values": [
                               { "timestamp": "2026-12-01T10:00:00.000Z", "value": "(10.000 ±0.050) kWh, k=2" },
                               { "timestamp": "2026-12-01T10:30:00.000Z", "value": "(19.000 ±0.050) kWh, k=2" }
                           ]
                       }],
                       "evReconciliation": {
                           "stationEnergyMeterId": "ST", "evPrimaryEnergyMeterId": "EV", "clockComparisonSeriesIds": [ "urn:clk:losses" ],
                           "directions": { "charge": { "stationEnergy": "10.000 kWh", "evEnergy": "9.000 kWh",
                               "estimatedCableLoss": "(1.000 ±0.050) kWh, k=2", "verdict": "withinTolerance" } }
                       }
                   }
                   """);

            static EVDirectionReconciliationVerification? Check(String MeasuringPoint)
            {
                var session = Session(MeasuringPoint);
                return EVReconciliation.VerifyEVReconciliation(session,
                           EVJSON.Objects(session["evMeasurements"]).
                                  Select(series => EVMeasurementVerification.VerifyEVMeasurementSeries(series, new JObject())).
                                  ToArray())?.Charge;
            }

            var energyBalance = new BalancePolicy("250 Wh", "2", "independent", AlignmentUncertainty: "1 Wh");

            // A reference meter needs no loss term: the residual is the plain difference.
            var reference = Check("referenceMeter");
            Assert.That(reference, Is.Not.Null);

            var budget = reference!.Metrology(energyBalance)["budget"]!;

            Assert.Multiple(() => {
                Assert.That(reference.Residual,                                     Is.EqualTo("1 kWh"));
                Assert.That(reference.Verdict,                                      Is.EqualTo("unknown"));
                Assert.That((String?) budget["residual"],                           Is.EqualTo("3600000 J"));
                Assert.That((String?) budget["decision"],                           Is.EqualTo("notEvaluated"));
                Assert.That((String?) budget["reason"],                             Is.EqualTo("UNCERTAINTY_UNAVAILABLE"));
                Assert.That(budget["terms"]!.Select(term => (String?) term["id"]),  Is.EqualTo(new[] {
                                "station.begin", "station.end", "vehicle.begin", "vehicle.end", "alignment" }));
                foreach (var station in budget["terms"]!.Take(2))
                {
                    Assert.That(station["uncertainty"]!.Type,                       Is.EqualTo(JTokenType.Null));
                    Assert.That(station["source"]!.Type,                            Is.EqualTo(JTokenType.Null));
                }
                // The clock match within ±15 ms needs an explicit alignment term.
                Assert.That((String?) reference.Metrology(energyBalance with { AlignmentUncertainty = null })["budget"]!["reason"],
                                                                                    Is.EqualTo("ALIGNMENT_UNCERTAINTY_UNAVAILABLE"));
            });

            // At the inlet the cable loss is required, and the declared one is unsigned.
            var inlet = Check("inlet");
            Assert.That(inlet, Is.Not.Null);

            var inletBudget = inlet!.Metrology(energyBalance)["budget"]!;

            Assert.Multiple(() => {
                Assert.That(inlet.Difference,                                       Is.EqualTo("1 kWh"));
                Assert.That(inlet.Residual,                                         Is.Null);
                Assert.That(inlet.Findings.Any(finding => finding.Code     == "RECONCILIATION_UNRESOLVED" &&
                                                          finding.Severity == EVFindingSeverity.Warning   &&
                                                          finding.Details  == "Unsigned interval estimate: estimatedCableLoss"),  Is.True);
                Assert.That(inletBudget["terms"]!.Count(),                          Is.Zero);
                Assert.That((String?) inletBudget["decision"],                      Is.EqualTo("notEvaluated"));
                Assert.That((String?) inletBudget["reason"],                        Is.EqualTo("BALANCE_UNAVAILABLE"));
            });

        }

        #endregion

    }

}
