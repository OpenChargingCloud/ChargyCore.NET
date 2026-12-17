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
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;
using org.GraphDefined.Vanaheimr.COSE;

using cloud.charging.open.chargy.EV;

using static cloud.charging.open.chargy.tests.EV.EVTestHelpers;

#endregion

namespace cloud.charging.open.chargy.tests.EV
{

    /// <summary>
    /// CTR-EV Metrological CBOR (Tag 44252), COSE_Sign1 and RFC 9338
    /// countersignatures, ported from upstream's EVMetrologicalCBOR.tests.ts.
    /// </summary>
    [TestFixture]
    public class EVMetrologicalCBORTests
    {

        #region PreservesUncertaintyAndCoverageFactor()

        /// <summary>
        /// The nominal energy is converted to joules, while the uncertainty and
        /// the coverage factor stay as written.
        /// </summary>
        [Test]
        public void PreservesUncertaintyAndCoverageFactor()
        {

            var parsed = EVMetrologicalCBOR.ParseMetrologicalMeasurement("(68.420 ±0.310) kWh, k=2");

            Assert.Multiple(() => {
                Assert.That(parsed?.EnergyJoules?.ToString(),                             Is.EqualTo("246312000"));
                Assert.That(parsed?.MetrologicalValue.Uncertainty?.Value,                 Is.EqualTo(0.310m));
                Assert.That(parsed?.MetrologicalValue.Uncertainty?.Value.Scale,           Is.EqualTo(3));
                Assert.That(parsed?.MetrologicalValue.Uncertainty?.CoverageFactor,        Is.EqualTo(2m));
            });

        }

        #endregion

        #region RoundTripsCTREVObjectsLosslessly()

        /// <summary>
        /// CTR-EV objects round-trip losslessly between Metrological Text JSON
        /// and CBOR Tag 44252, and re-encode byte for byte.
        /// </summary>
        [Test]
        public void RoundTripsCTREVObjectsLosslessly()
        {

            var sample = ParseJSON("""
                         {
                             "timestamp":              "2026-12-01T21:44:58.420Z",
                             "offset":                 "(120 ±25) ms",
                             "phase":                  "sessionStart",
                             "trigger":                "B",
                             "paginationId":           "CLK-SC-1",
                             "evSystemUptime":         "187872.340 s",
                             "peerSystemUptime":       "1488991.540 s",
                             "roundTripDelay":         "50 ms",
                             "measurementUncertainty": "25 ms",
                             "withinTolerance":        true
                         }
                         """);

            var mcborBytes = EVMetrologicalCBOR.EncodeEVObjectToMcbor(sample);
            var decoded    = EVMetrologicalCBOR.DecodeMcborToEVObject(mcborBytes);

            Assert.That(JToken.DeepEquals(decoded, sample),                                Is.True);
            Assert.That(EVMetrologicalCBOR.EncodeEVObjectToMcbor(decoded),                 Is.EqualTo(mcborBytes));

            // value and uptime become Tag 44252, signatures[].value stays a plain string
            var evReading = ParseJSON("""
                            {
                                "timestamp":    "2026-12-01T21:45:02.110Z",
                                "value":        "(48210.000 ±0.190) kWh, k=2",
                                "uptime":       "918204 s",
                                "statusMeter":  "OK",
                                "paginationId": "EV1",
                                "trigger":      "B",
                                "signatures": [
                                    {
                                        "keyId":     "urn:key:ev:1",
                                        "algorithm": "ECDSA-secp521r1-SHA512",
                                        "encodings": [ "Ecdsa-Sig-Value", "DER", "base64" ],
                                        "value":     "MIGIAkIB..."
                                    }
                                ]
                            }
                            """);

            var readingDecoded = EVMetrologicalCBOR.DecodeMcborToEVObject(EVMetrologicalCBOR.EncodeEVObjectToMcbor(evReading));

            Assert.Multiple(() => {
                Assert.That(JToken.DeepEquals(readingDecoded, evReading),                  Is.True);
                Assert.That(readingDecoded["value"]?.Value<String>(),                     Is.EqualTo("(48210.000 ±0.190) kWh, k=2"));
                Assert.That(readingDecoded["uptime"]?.Value<String>(),                    Is.EqualTo("918204 s"));
                Assert.That(readingDecoded["signatures"]?[0]?["value"]?.Value<String>(),  Is.EqualTo("MIGIAkIB..."));
            });

        }

        #endregion

        #region SignsCountersignsAndRejectsTampering()

        /// <summary>
        /// An EV confirmation is signed as mCBOR + COSE_Sign1 (P-521, ES512),
        /// countersigned according to RFC 9338 (P-256, ES256), and a single
        /// flipped byte breaks the verification without throwing.
        /// </summary>
        [Test]
        public void SignsCountersignsAndRejectsTampering()
        {

            var evKey        = NewKey(COSEAlgorithm.ES512);
            var stationKey   = NewKey(COSEAlgorithm.ES256);

            var confirmation = ParseJSON("""
                               {
                                   "@id":               "urn:ev-confirm:cose:1",
                                   "sequenceNumber":    1,
                                   "timestamp":         "2026-12-01T22:00:00.380Z",
                                   "electricVehicleId": "urn:ev:pseudonym:7f9c2a1e",
                                   "protocol":          "ISO15118-20",
                                   "decision":          "rejected",
                                   "errorCode":         "METERING_DEVIATION_EXCEEDED",
                                   "description": {
                                       "en": "Station meter reading exceeds vehicle measurement by 3.85 kWh.",
                                       "de": "Stationszähler überschreitet Fahrzeugmessung um 3,85 kWh."
                                   },
                                   "stationReadingRef": {
                                       "energyMeterId":  "urn:meter:240008S",
                                       "paginationId":   "T3",
                                       "timestamp":      "2026-12-01T22:00:00.005Z",
                                       "reading":        "(1307.620 ±0.350) kWh, k=2",
                                       "rawPayloadHash": "sha256:e5c1f4"
                                   },
                                   "evReadingRef": {
                                       "energyMeterId": "urn:ev-meter:7f9c2a1e:dc-inlet",
                                       "paginationId":  "EV3",
                                       "timestamp":     "2026-12-01T22:00:00.012Z",
                                       "reading":       "(48279.662 ±0.193) kWh, k=2"
                                   },
                                   "comparisonSummary": {
                                       "stationDelta": "38.700 kWh",
                                       "evDelta":      "34.850 kWh",
                                       "expectedLoss": "0.110 kWh",
                                       "residual":     "3.740 kWh"
                                   }
                               }
                               """);

            var evSignedBytes       = EVMetrologicalCBOR.SignEVObjectCOSE(confirmation, evKey);
            var countersignedBytes  = EVMetrologicalCBOR.CountersignEVObjectCOSE(evSignedBytes, stationKey);
            var verified            = EVMetrologicalCBOR.VerifyEVObjectCOSE(countersignedBytes, evKey.ToPublicCOSEKey(), stationKey.ToPublicCOSEKey());

            Assert.Multiple(() => {
                Assert.That(verified.Verified,                                               Is.True);
                Assert.That(verified.Algorithm,                                              Is.EqualTo("ES512"));
                Assert.That(verified.CountersignatureCount,                                  Is.EqualTo(1));
                Assert.That(verified.CountersignatureVerified,                               Is.True);
                Assert.That(JToken.DeepEquals(verified.Payload, confirmation),               Is.True);
                Assert.That(verified.Payload?["stationReadingRef"]?["reading"]?.Value<String>(), Is.EqualTo("(1307.620 ±0.350) kWh, k=2"));
            });

            var tampered = (Byte[]) countersignedBytes.Clone();
            tampered[^1] ^= 0x01;

            var failed = EVMetrologicalCBOR.VerifyEVObjectCOSE(tampered, evKey.ToPublicCOSEKey(), stationKey.ToPublicCOSEKey());

            Assert.Multiple(() => {
                Assert.That(failed.Verified,         Is.False);
                Assert.That(failed.PrimaryVerified,  Is.False);
            });

        }

        #endregion

        #region EncodesTag44252ExactlyAtSchemaPaths()

        /// <summary>
        /// Tag 44252 is used exactly at the schema paths, while free text, ids,
        /// keys, signatures and ISO 8601 uptimes stay plain text.
        /// </summary>
        [Test]
        public void EncodesTag44252ExactlyAtSchemaPaths()
        {

            var document = ParseJSON("""
                           {
                               "name": "50 ms",
                               "energyMeters": [
                                   { "@id": "urn:meter:ev:1", "measuringPoint": "inlet", "estimatedRelativeUncertainty": "0.4 %" }
                               ],
                               "sampleMerkleRoot": { "hashAlgorithm": "SHA-256", "leafCount": 16, "sampleInterval": "1000 ms", "root": "abcdef" },
                               "values": [
                                   {
                                       "timestamp": "2026-12-01T21:45:02.110Z",
                                       "value": "(48210.000 ±0.190) kWh, k=2",
                                       "uptime": "918204 s",
                                       "contextTelemetry": { "voltage": "400.2 V", "current": "125.0 A", "socPercent": "54.5 %", "batteryTemperature": "301.15 K" },
                                       "errors": [ { "code": "ERR", "value": "10 s", "description": "12.5 kWh" } ]
                                   }
                               ],
                               "clockSample": {
                                   "timestamp": "2026-12-01T21:45:02.110Z",
                                   "offset": "120 ms",
                                   "phase": "periodic",
                                   "evSystemUptime": "P2DT4H11M12.340S",
                                   "peerSystemUptime": "1488991.540 s"
                               },
                               "scheduledRequest": {
                                   "@id": "urn:req:1",
                                   "issuedAt": "2026-12-01T21:44:00Z",
                                   "issuerRole": "chargingStation",
                                   "targetRole": "electricVehicle",
                                   "reason": "TariffChange",
                                   "targetTimestamp": "2026-12-01T22:00:00Z",
                                   "clockReference": "utc",
                                   "maxTimeDeviation": "1000 ms",
                                   "recurrence": { "interval": "15 min", "alignToClockBoundary": true },
                                   "description": { "en": "10.5 kWh", "de": "50 ms" }
                               },
                               "comparisonSummary": { "customMetric": "0.250 kWh" },
                               "publicKeys": [ { "id": "urn:key:1", "value": "500 ms" } ]
                           }
                           """);

            var encoded = EVMetrologicalCBOR.EncodeEVObjectToMcbor(document);
            var ast     = CBORValue.Parse(encoded);

            Assert.Multiple(() => {

                Assert.That(IsMetrologicalTag(CBORAtPath(ast, "energyMeters", 0, "estimatedRelativeUncertainty")),  Is.True);
                Assert.That(IsMetrologicalTag(CBORAtPath(ast, "sampleMerkleRoot", "sampleInterval")),               Is.True);
                Assert.That(IsMetrologicalTag(CBORAtPath(ast, "values", 0, "value")),                               Is.True);
                Assert.That(IsMetrologicalTag(CBORAtPath(ast, "values", 0, "uptime")),                              Is.True);
                Assert.That(IsMetrologicalTag(CBORAtPath(ast, "values", 0, "contextTelemetry", "voltage")),         Is.True);
                Assert.That(IsMetrologicalTag(CBORAtPath(ast, "values", 0, "contextTelemetry", "socPercent")),      Is.True);
                Assert.That(IsMetrologicalTag(CBORAtPath(ast, "clockSample", "offset")),                            Is.True);
                Assert.That(IsMetrologicalTag(CBORAtPath(ast, "clockSample", "peerSystemUptime")),                  Is.True);
                Assert.That(IsMetrologicalTag(CBORAtPath(ast, "scheduledRequest", "maxTimeDeviation")),             Is.True);
                Assert.That(IsMetrologicalTag(CBORAtPath(ast, "scheduledRequest", "recurrence", "interval")),       Is.True);
                Assert.That(IsMetrologicalTag(CBORAtPath(ast, "comparisonSummary", "customMetric")),                Is.True);

                Assert.That(CBORAtPath(ast, "name").Kind,                                         Is.EqualTo(CBORValueKind.TextString));
                Assert.That(CBORAtPath(ast, "clockSample", "evSystemUptime").Kind,                Is.EqualTo(CBORValueKind.TextString));
                Assert.That(CBORAtPath(ast, "scheduledRequest", "description", "en").Kind,        Is.EqualTo(CBORValueKind.TextString));
                Assert.That(CBORAtPath(ast, "scheduledRequest", "description", "de").Kind,        Is.EqualTo(CBORValueKind.TextString));
                Assert.That(CBORAtPath(ast, "values", 0, "errors", 0, "value").Kind,              Is.EqualTo(CBORValueKind.TextString));
                Assert.That(CBORAtPath(ast, "publicKeys", 0, "value").Kind,                       Is.EqualTo(CBORValueKind.TextString));

                Assert.That(EVMetrologicalCBOR.IsCTREVMetrologicalPath([ "recurrence",        "interval"     ]),  Is.True);
                Assert.That(EVMetrologicalCBOR.IsCTREVMetrologicalPath([ "charge",            "interval"     ]),  Is.False);
                Assert.That(EVMetrologicalCBOR.IsCTREVMetrologicalPath([ "description",       "value"        ]),  Is.False);
                Assert.That(EVMetrologicalCBOR.IsCTREVMetrologicalPath([ "comparisonSummary", "stationDelta" ]),  Is.True);

                Assert.That(JToken.DeepEquals(EVMetrologicalCBOR.DecodeMcborToEVObject(encoded), document),  Is.True);

            });

        }

        #endregion

        #region RejectsInvalidMetrologicalFieldsWithTheirJSONPointer()

        /// <summary>
        /// An invalid mandatory metrological field is rejected on encoding,
        /// naming its JSON Pointer.
        /// </summary>
        [Test]
        public void RejectsInvalidMetrologicalFieldsWithTheirJSONPointer()
        {

            var badReading = ParseJSON("""{ "values": [ { "timestamp": "2026-12-01T21:45:02.110Z", "value": "not-a-physical-quantity" } ] }""");

            var exception  = Assert.Throws<EVMcborValidationException>(() => EVMetrologicalCBOR.EncodeEVObjectToMcbor(badReading));
            Assert.That(exception!.Issues.Any(issue => issue.Path == "/values/0/value"),  Is.True);

            var numeric    = Assert.Throws<EVMcborValidationException>(() => EVMetrologicalCBOR.EncodeEVObjectToMcbor(ParseJSON("""{ "offset": 120 }""")));
            Assert.That(numeric!.Issues[0].Path,  Is.EqualTo("/offset"));

        }

        #endregion

        #region EnforcesTheJCSSignatureRoundTripContract()

        /// <summary>
        /// JCS-signed JSON whose metrological text mCBOR would normalize fails
        /// closed by default; stripping the signatures or explicitly allowing
        /// the rewrite are the two ways out.
        /// </summary>
        [Test]
        public void EnforcesTheJCSSignatureRoundTripContract()
        {

            var jcsSignedNonCanonical = ParseJSON("""
                                        {
                                            "timestamp": "2026-12-01T21:45:02.110Z",
                                            "value":     "0010.0  kWh",
                                            "signatures": [
                                                { "keyId": "urn:key:ev:1", "algorithm": "ECDSA-secp256r1-SHA256", "encodings": [ "Ecdsa-Sig-Value", "DER", "base64" ], "value": "MEUCIQ..." }
                                            ]
                                        }
                                        """);

            Assert.Throws<EVMcborValidationException>(() => EVMetrologicalCBOR.EncodeEVObjectToMcbor(jcsSignedNonCanonical));

            var strippedDecoded   = EVMetrologicalCBOR.DecodeMcborToEVObject(EVMetrologicalCBOR.EncodeEVObjectToMcbor(jcsSignedNonCanonical, EVMcborJCSSignaturePolicy.StripSignatures));
            var rewrittenDecoded  = EVMetrologicalCBOR.DecodeMcborToEVObject(EVMetrologicalCBOR.EncodeEVObjectToMcbor(jcsSignedNonCanonical, EVMcborJCSSignaturePolicy.AllowRewrite));

            Assert.Multiple(() => {
                Assert.That(strippedDecoded ["signatures"],               Is.Null);
                Assert.That(strippedDecoded ["value"]?.Value<String>(),   Is.EqualTo("10.0 kWh"));
                Assert.That(rewrittenDecoded["value"]?.Value<String>(),   Is.EqualTo("10.0 kWh"));
                Assert.That(rewrittenDecoded["signatures"],               Is.InstanceOf<JArray>());
            });

        }

        #endregion

        #region VerifiesIndependentLowLevelByteVectors()

        /// <summary>
        /// A payload built without the mCBOR encoder, signed with plain
        /// COSE_Sign1 and countersigned twice (one wrong key, one right key),
        /// verifies; the same payload with a plain text reading is rejected.
        /// </summary>
        [Test]
        public void VerifiesIndependentLowLevelByteVectors()
        {

            var mvNode = MetrologicalValue.Parse("12.345 kWh").ToCBOR();
            Assert.That(IsMetrologicalTag(CBORValue.Parse(mvNode.ToByteArray())),  Is.True);

            var rawValidPayload  = TextMap(("timestamp", CBORValue.FromText("2026-12-03T12:00:00Z")),
                                           ("value",     mvNode)).ToByteArray();

            var evKey            = PrivateScalarKey("0000000000000000000000000000000000000000000000000000000000000001", COSECurve.P256, COSEAlgorithm.ES256);
            var stationKey       = PrivateScalarKey("0000000000000000000000000000000000000000000000000000000000000002", COSECurve.P256, COSEAlgorithm.ES256);
            var wrongStationKey  = PrivateScalarKey("0000000000000000000000000000000000000000000000000000000000000003", COSECurve.P256, COSEAlgorithm.ES256);

            var independentCose  = COSESign1.Sign(rawValidPayload, evKey, CanonicalizePayload: false).
                                       AddCountersignature(wrongStationKey.ToPrivateKey(), COSEAlgorithm.ES256).
                                       AddCountersignature(stationKey.     ToPrivateKey(), COSEAlgorithm.ES256).
                                       ToByteArray();

            var verified         = EVMetrologicalCBOR.VerifyEVObjectCOSE(independentCose, evKey.ToPublicCOSEKey(), stationKey.ToPublicCOSEKey());

            Assert.Multiple(() => {
                Assert.That(verified.Verified,                      Is.True);
                Assert.That(verified.PrimaryVerified,               Is.True);
                Assert.That(JToken.DeepEquals(verified.Payload, ParseJSON("""{ "timestamp": "2026-12-03T12:00:00Z", "value": "12.345 kWh" }""")),  Is.True);
                Assert.That(verified.CountersignatureCount,         Is.EqualTo(2));
                Assert.That(verified.CountersignatureVerified,      Is.True);
                Assert.That(verified.Countersignatures,             Has.Count.EqualTo(2));
                Assert.That(verified.Countersignatures[0].Verified, Is.False);
                Assert.That(verified.Countersignatures[1].Verified, Is.True);
            });

            var plainTextPayload = TextMap(("timestamp", CBORValue.FromText("2026-12-03T12:00:00Z")),
                                           ("value",     CBORValue.FromText("12.345 kWh"))).ToByteArray();

            Assert.Throws<EVMcborValidationException>(() => EVMetrologicalCBOR.DecodeMcborToEVObject(plainTextPayload));

            var plainTextResult  = EVMetrologicalCBOR.VerifyEVObjectCOSE(COSESign1.Sign(plainTextPayload, evKey, CanonicalizePayload: false).ToByteArray(), evKey.ToPublicCOSEKey());

            Assert.Multiple(() => {
                Assert.That(plainTextResult.PrimaryVerified,   Is.True);
                Assert.That(plainTextResult.Verified,          Is.False);
                Assert.That(plainTextResult.FailureReason,     Does.Contain("\"/value\""));
                Assert.That(plainTextResult.FailureReason,     Does.Contain("44252"));
            });

        }

        #endregion

        #region SupportsDetachedPayloads()

        /// <summary>
        /// Detached COSE payloads go through the same mCBOR decoder and the
        /// same strict Tag 44252 validation.
        /// </summary>
        [Test]
        public void SupportsDetachedPayloads()
        {

            var evKey            = PrivateScalarKey("0000000000000000000000000000000000000000000000000000000000000011", COSECurve.P256, COSEAlgorithm.ES256);
            var stationKey       = PrivateScalarKey("0000000000000000000000000000000000000000000000000000000000000012", COSECurve.P256, COSEAlgorithm.ES256);

            var reading          = ParseJSON("""{ "timestamp": "2026-12-03T12:10:00Z", "value": "25.000 kWh", "uptime": "1200 s" }""");
            var detachedPayload  = EVMetrologicalCBOR.EncodeEVObjectToMcbor(reading);
            var detachedCose     = EVMetrologicalCBOR.SignEVObjectCOSE(reading, evKey, DetachPayload: true);
            var countersigned    = EVMetrologicalCBOR.CountersignEVObjectCOSE(detachedCose, stationKey, DetachedPayload: detachedPayload);

            var ok               = EVMetrologicalCBOR.VerifyEVObjectCOSE(countersigned, evKey.ToPublicCOSEKey(), stationKey.ToPublicCOSEKey(), DetachedPayload: detachedPayload);
            var missing          = EVMetrologicalCBOR.VerifyEVObjectCOSE(countersigned, evKey.ToPublicCOSEKey(), stationKey.ToPublicCOSEKey());

            var badDetached      = TextMap(("timestamp", CBORValue.FromText("2026-12-03T12:10:00Z")),
                                           ("value",     CBORValue.FromText("25.000 kWh"))).ToByteArray();
            var badDetachedCose  = COSESign1.Sign(badDetached, evKey, DetachPayload: true, CanonicalizePayload: false).ToByteArray();
            var badResult        = EVMetrologicalCBOR.VerifyEVObjectCOSE(badDetachedCose, evKey.ToPublicCOSEKey(), null, DetachedPayload: badDetached);

            Assert.Multiple(() => {
                Assert.That(ok.Verified,                          Is.True);
                Assert.That(ok.PrimaryVerified,                   Is.True);
                Assert.That(ok.CountersignatureVerified,          Is.True);
                Assert.That(JToken.DeepEquals(ok.Payload, reading),  Is.True);
                Assert.That(missing.Verified,                     Is.False);
                Assert.That(badResult.PrimaryVerified,            Is.True);
                Assert.That(badResult.Verified,                   Is.False);
                Assert.That(badResult.FailureReason,              Does.Contain("44252"));
            });

        }

        #endregion

        #region HandlesMalformedEnvelopesWithoutThrowing()

        /// <summary>
        /// Malformed COSE envelopes and a malformed countersignature header
        /// (label 11) are reported, not thrown.
        /// </summary>
        [Test]
        public void HandlesMalformedEnvelopesWithoutThrowing()
        {

            var evKey    = PrivateScalarKey("0000000000000000000000000000000000000000000000000000000000000021", COSECurve.P256, COSEAlgorithm.ES256);

            var garbage  = EVMetrologicalCBOR.VerifyEVObjectCOSE([ 0xff, 0x00, 0x01 ], evKey.ToPublicCOSEKey());

            Assert.Multiple(() => {
                Assert.That(garbage.Verified,         Is.False);
                Assert.That(garbage.PrimaryVerified,  Is.False);
                Assert.That(garbage.FailureReason,    Is.Not.Null);
            });

            var payload          = EVMetrologicalCBOR.EncodeEVObjectToMcbor(ParseJSON("""{ "timestamp": "2026-12-03T12:20:00Z", "value": "1.500 kWh" }"""));
            var signed           = COSESign1.Sign(payload, evKey, CanonicalizePayload: false);
            var malformedCsCose  = new COSESign1(
                                       signed.ProtectedHeaderBytes,
                                       new COSEHeaders((COSEHeaderLabel.CounterSignatureV2, CBORValue.FromInt64(42))),
                                       signed.Payload,
                                       signed.Signature,
                                       true
                                   ).ToByteArray();

            var result           = EVMetrologicalCBOR.VerifyEVObjectCOSE(malformedCsCose, evKey.ToPublicCOSEKey());

            Assert.Multiple(() => {
                Assert.That(result.Verified,         Is.False);
                Assert.That(result.PrimaryVerified,  Is.True);
                Assert.That(result.FailureReason,    Does.Contain("countersignature"));
            });

        }

        #endregion

    }

}
