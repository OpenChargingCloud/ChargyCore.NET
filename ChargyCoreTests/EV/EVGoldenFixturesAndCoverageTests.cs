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

using System.Security.Cryptography;

using Newtonsoft.Json.Linq;

using org.GraphDefined.Vanaheimr.Illias;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;
using org.GraphDefined.Vanaheimr.COSE;

using cloud.charging.open.chargy.Crypto;
using cloud.charging.open.chargy.EV;

using static cloud.charging.open.chargy.tests.EV.EVTestHelpers;

#endregion

namespace cloud.charging.open.chargy.tests.EV
{

    /// <summary>
    /// The frozen CTR-EV golden fixtures and the targeted branch coverage
    /// around them, ported from upstream's EVGoldenFixturesAndCoverage.tests.ts.
    /// The fixtures are shared with ChargyCore.TS byte for byte.
    /// </summary>
    [TestFixture]
    public class EVGoldenFixturesAndCoverageTests : AChargyTests
    {

        #region (private) LoadRecord(FixtureName)

        private static async Task<ChargeTransparencyRecord> LoadRecord(String FixtureName)
        {

            var result = await VerifyFixtures([ "CTR-EV/" + FixtureName ]);

            Assert.That(result, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(result));

            return (ChargeTransparencyRecord) result;

        }

        private static EVSessionVerificationResult? VerifyWithPinnedKeys(ChargeTransparencyRecord Record, ChargingSession Session)

            => EVMeasurementVerification.VerifySessionEVData(
                   EVSessionView.FromChargingSession(Session),
                   Record.SourceJSON!,
                   DocumentSignatures.CollectDocumentPublicKeys(Record.SourceJSON!)
               );

        private static JObject LoadJSONFixture(String FixtureName)

            => ParseJSON(ReadTextFixture("CTR-EV/" + FixtureName));

        #endregion


        #region VerifiesTheFullSessionGoldenFixtureEndToEnd()

        /// <summary>
        /// The frozen full-session-ctr-ev.json golden fixture verifies end to
        /// end: without pinned keys the authorization stays unproven, with them
        /// every signed CTR-EV component is valid and the balance holds.
        /// </summary>
        [Test]
        public async Task VerifiesTheFullSessionGoldenFixtureEndToEnd()
        {

            var record   = await LoadRecord("full-session-ctr-ev.json");
            var session  = record.ChargingSessions[0];

            Assert.That(session.EVVerificationResult?.Status,  Is.EqualTo(EVVerificationStatus.Warning));
            Assert.That(session.ToJSON()["evVerificationResult"]?["status"]?.Value<String>(),  Is.EqualTo("warning"));

            var ev = VerifyWithPinnedKeys(record, session);

            Assert.That(ev, Is.Not.Null);

            Assert.Multiple(() => {
                // The reconciliation gives the signed difference but neither residual nor verdict:
                // the station uncertainty and the cable loss estimate are unsigned (-> "warning").
                Assert.That(ev!.Status,                                                 Is.EqualTo(EVVerificationStatus.Warning));
                Assert.That(ev.VehicleResolved,                                         Is.True);
                Assert.That(ev.ClockComparisonResults,                                  Has.Count.EqualTo(1));
                Assert.That(ev.ClockComparisonResults[0].Status,                        Is.EqualTo(EVVerificationStatus.Valid));
                Assert.That(ev.EVMeasurementResults,                                    Has.Count.EqualTo(1));
                Assert.That(ev.EVMeasurementResults[0].Status,                          Is.EqualTo(EVVerificationStatus.Valid));
                Assert.That(ev.EVMeasurementResults[0].Delta,                           Is.EqualTo("24.9 kWh"));
                Assert.That(ev.EVConfirmationResults,                                   Has.Count.EqualTo(1));
                Assert.That(ev.EVConfirmationResults![0].Status,                        Is.EqualTo(EVVerificationStatus.Valid));
                Assert.That(ev.EVConfirmationResults[0].StationReadingMatched,          Is.True);
                Assert.That(ev.EVConfirmationResults[0].EVReadingMatched,               Is.True);
                Assert.That(ev.ScheduledReadingResults,                                 Has.Count.EqualTo(1));
                Assert.That(ev.ScheduledReadingResults![0].Status,                      Is.EqualTo(EVVerificationStatus.Valid));
                Assert.That(ev.ScheduledReadingResults[0].StationFulfilled,             Is.True);
                Assert.That(ev.ScheduledReadingResults[0].EVFulfilled,                  Is.True);
                Assert.That(ev.ReconciliationResult?.Status,                            Is.EqualTo(EVVerificationStatus.Warning));
                Assert.That(ev.ReconciliationResult?.Charge?.Verdict,                   Is.EqualTo("unknown"));
                Assert.That(ev.ReconciliationResult?.Charge?.Difference,                Is.EqualTo("0.1 kWh"));
                Assert.That(ev.ReconciliationResult?.Charge?.Residual,                  Is.Null);
                Assert.That(ev.ReconciliationResult?.Charge?.Findings.Select(finding => finding.Code),
                            Is.SupersetOf(new[] { "RECONCILIATION_STATION_UNCERTAINTY_UNSIGNED", "RECONCILIATION_UNRESOLVED" }));
            });

        }

        #endregion

        #region MergesTheDualCTRGoldenFixtures()

        /// <summary>
        /// The frozen dual-ctr-station.json and dual-ctr-vehicle.json merge,
        /// keeping the conflict and merging countersignatures and the vehicle
        /// evidence.
        /// </summary>
        [Test]
        public void MergesTheDualCTRGoldenFixtures()
        {

            var merged = EVDualCTRMerge.ReconcileDualCTRs(LoadJSONFixture("dual-ctr-station.json"),
                                                          LoadJSONFixture("dual-ctr-vehicle.json"));

            Assert.That(merged.Status, Is.EqualTo(EVVerificationStatus.Invalid));

            var comparison     = merged.SessionComparisons.FirstOrDefault(comparison => comparison.SessionId?.Value<String>() == "urn:session:fixture:1");
            var mergedSession  = (merged.MergedCTR["chargingSessions"] as JArray)?.OfType<JObject>().FirstOrDefault(session => session["@id"]?.Value<String>() == "urn:session:fixture:1");
            var sharedConfirm  = (mergedSession?["evConfirmations"] as JArray)?.OfType<JObject>().FirstOrDefault(confirmation => confirmation["@id"]?.Value<String>() == "urn:ev-confirm:fixture:1");

            Assert.Multiple(() => {

                Assert.That(comparison,                                                                     Is.Not.Null);
                Assert.That(comparison?.MatchedInBoth,                                                      Is.True);
                Assert.That(comparison?.ConfirmationConflicts,                                              Has.Count.EqualTo(1));
                Assert.That(comparison?.ConfirmationConflicts?[0].ConfirmationId?.Value<String>(),          Is.EqualTo("urn:ev-confirm:conflict:1"));
                Assert.That(comparison?.ConfirmationConflicts?[0].Station[0]["decision"]?.Value<String>(),  Is.EqualTo("accepted"));
                Assert.That(comparison?.ConfirmationConflicts?[0].Vehicle[0]["decision"]?.Value<String>(),  Is.EqualTo("rejected"));

                Assert.That((mergedSession?["clockComparisons"] as JArray)?.Count,                  Is.EqualTo(1));
                Assert.That((mergedSession?["scheduledReadingRequests"] as JArray)?.Count,          Is.EqualTo(1));
                Assert.That((mergedSession?["legallyRelevantLogMessages"] as JArray)?.Count,        Is.EqualTo(1));
                Assert.That(mergedSession?["evReconciliation"],                  Is.Not.Null);
                Assert.That((sharedConfirm?["stationCountersignatures"] as JArray)?.Count,  Is.EqualTo(1));

                Assert.That(merged.Findings.Any(finding => finding.Code == "DUAL_CTR_SESSION_MISSING_IN_VEHICLE_CTR"),  Is.True);

            });

        }

        #endregion

        #region VerifiesTheCountersignedCOSEGoldenFixture()

        /// <summary>
        /// The frozen binary confirmation-countersigned.cose verifies, and its
        /// payload carries Tag 44252 on quantities and plain text on descriptions.
        /// </summary>
        [Test]
        public void VerifiesTheCountersignedCOSEGoldenFixture()
        {

            var coseBytes  = ReadBinaryFixture("CTR-EV/confirmation-countersigned.cose");
            var keys       = LoadJSONFixture("confirmation-countersigned.keys.json");

            Assert.That(Convert.ToHexStringLower(SHA256.HashData(coseBytes)),  Is.EqualTo(keys["expectedSha256"]?.Value<String>()));

            var evPublicKey       = COSEKey.Parse(Convert.FromHexString(keys["evPublicKeyCborHex"]!.     Value<String>()!));
            var stationPublicKey  = COSEKey.Parse(Convert.FromHexString(keys["stationPublicKeyCborHex"]!.Value<String>()!));

            var full    = EVMetrologicalCBOR.VerifyEVObjectCOSE(coseBytes, evPublicKey, stationPublicKey);
            var evOnly  = EVMetrologicalCBOR.VerifyEVObjectCOSE(coseBytes, evPublicKey);

            Assert.Multiple(() => {

                Assert.That(full.Verified,                                                           Is.True);
                Assert.That(full.PrimaryVerified,                                                    Is.True);
                Assert.That(full.Algorithm,                                                          Is.EqualTo("ES256"));
                Assert.That(full.CountersignatureCount,                                              Is.EqualTo(1));
                Assert.That(full.CountersignatureVerified,                                           Is.True);
                Assert.That(full.Countersignatures[0].Verified,                                      Is.True);
                Assert.That(full.Countersignatures[0].Algorithm,                                     Is.EqualTo("ES256"));
                Assert.That(full.Payload?["@id"]?.Value<String>(),                                   Is.EqualTo("urn:ev-confirm:cose:golden:1"));
                Assert.That(full.Payload?["stationReadingRef"]?["reading"]?.Value<String>(),         Is.EqualTo("(1025.000 ±0.250) kWh, k=2"));
                Assert.That(full.Payload?["evReadingRef"]?["reading"]?.Value<String>(),              Is.EqualTo("(48024.900 ±0.100) kWh, k=2"));
                Assert.That(full.Payload?["comparisonSummary"]?["residual"]?.Value<String>(),        Is.EqualTo("0.100 kWh"));

                Assert.That(evOnly.Verified,                                                         Is.True);
                Assert.That(evOnly.CountersignatureCount,                                            Is.EqualTo(1));
                Assert.That(evOnly.CountersignatureVerified,                                         Is.Null);
                Assert.That(evOnly.Countersignatures[0].Verified,                                    Is.False);
                Assert.That(evOnly.Countersignatures[0].Reason,                                      Is.EqualTo("No station public key provided"));

            });

            var payload = COSESign1.Parse(coseBytes).Payload;
            Assert.That(payload, Is.Not.Null);

            var ast = CBORValue.Parse(payload!);

            Assert.Multiple(() => {
                Assert.That(CBORAtPath(ast, "description", "en").Kind,                  Is.EqualTo(CBORValueKind.TextString));
                Assert.That(IsMetrologicalTag(CBORAtPath(ast, "comparisonSummary", "residual")),  Is.True);
            });

            // Re-encoding the decoded payload reproduces the signed bytes exactly
            Assert.That(EVMetrologicalCBOR.EncodeEVObjectToMcbor(full.Payload!),  Is.EqualTo(payload));

        }

        #endregion

        #region NoChangedByteOfACOSERecordSurvives()

        /// <summary>
        /// A changed byte is noticed in the signature or in the countersignature, and
        /// a part of a message is no message.
        /// </summary>
        [Test]
        public void NoChangedByteOfACOSERecordSurvives()
        {

            var original          = ReadBinaryFixture("CTR-EV/confirmation-countersigned.cose");
            var keys              = LoadJSONFixture("confirmation-countersigned.keys.json");
            var evPublicKey       = COSEKey.Parse(Convert.FromHexString(keys["evPublicKeyCborHex"]!.     Value<String>()!));
            var stationPublicKey  = COSEKey.Parse(Convert.FromHexString(keys["stationPublicKeyCborHex"]!.Value<String>()!));

            Assert.That(EVMetrologicalCBOR.VerifyEVObjectCOSE(original, evPublicKey, stationPublicKey).CountersignatureVerified, Is.True);
            Assert.That(EVMetrologicalCBOR.VerifyEVObjectCOSE(original, stationPublicKey).Verified,                              Is.False);
            Assert.That(EVMetrologicalCBOR.VerifyEVObjectCOSE(original, evPublicKey, evPublicKey).CountersignatureVerified,      Is.Not.True);

            Assert.Multiple(() => {
                for (var index = 0; index < original.Length; index++)
                {

                    var changed = (Byte[]) original.Clone();
                    changed[index] ^= 1;

                    var result  = EVMetrologicalCBOR.VerifyEVObjectCOSE(changed, evPublicKey, stationPublicKey);
                    Assert.That(result.Verified && result.CountersignatureVerified == true, Is.False, $"byte {index}");
                    Assert.That(EVMetrologicalCBOR.VerifyEVObjectCOSE(original[..index], evPublicKey).Verified, Is.False, $"length {index}");

                }
            });

        }

        #endregion

        #region ABrokenStructureIsNoException(Path)

        /// <summary>
        /// Whatever stands in the place of a part of the evidence, the import says
        /// something about it and does not fail.
        /// </summary>
        [TestCase("evMeasurements")]
        [TestCase("evMeasurements[0].values")]
        [TestCase("evMeasurements[0].values[0].value")]
        [TestCase("evMeasurements[0].values[0].signatures[0]")]
        [TestCase("clockComparisons")]
        [TestCase("clockComparisons[0].evClock")]
        [TestCase("clockComparisons[0].values[0].offset")]
        [TestCase("evConfirmations[0].stationReadingRef")]
        [TestCase("evConfirmations[0].signatures[0]")]
        [TestCase("evReconciliation.directions")]
        [TestCase("scheduledReadingRequests[0]")]
        [TestCase("legallyRelevantLogMessages")]
        public async Task ABrokenStructureIsNoException(String Path)
        {

            foreach (var value in new[] { "null", "5", "\"x\"", "[]", "{}", "[[null]]", "\"1e999999999999 kWh\"" })
            {

                var record  = LoadJSONFixture("full-session-ctr-ev.json");
                record["chargingSessions"]![0]!["legallyRelevantLogMessages"] ??= new JArray();
                var place   = record["chargingSessions"]![0]!.SelectToken(Path);
                Assert.That(place, Is.Not.Null, Path);
                place!.Replace(JToken.Parse(value));

                var result  = await Verify([ new FileInfo("record.json", System.Text.Encoding.UTF8.GetBytes(record.ToString()), "application/json") ]);

                // A damaged part never improves the verdict on the whole.
                if (result is ChargeTransparencyRecord read)
                    Assert.That(read.ChargingSessions, Is.Not.Empty, $"{Path} = {value}");
                else
                    Assert.That((result as SessionCryptoResult)?.Exception, Is.Null.Or.Not.InstanceOf<NullReferenceException>().And.Not.InstanceOf<InvalidCastException>(), $"{Path} = {value}");

            }

        }

        #endregion

        #region CoversDurationEnergyFormattingAndMalformedHeaderBranches()

        /// <summary>
        /// Duration, energy and formatting branches, the non-strict decoder and
        /// a malformed protected header.
        /// </summary>
        [Test]
        public void CoversDurationEnergyFormattingAndMalformedHeaderBranches()
        {

            Assert.Multiple(() => {

                Assert.That(EVMetrologicalCBOR.ParseMetrologicalDurationToMs("P2DT4H11M12.340S")?.ToString(),  Is.EqualTo("187872340"));
                Assert.That(EVMetrologicalCBOR.ParseMetrologicalDurationToMs("PT15M")?.ToString(),             Is.EqualTo("900000"));
                Assert.That(EVMetrologicalCBOR.ParseMetrologicalDurationToMs("P"),                             Is.Null);
                Assert.That(EVMetrologicalCBOR.ParseMetrologicalDurationToMs("PT"),                            Is.Null);
                Assert.That(EVMetrologicalCBOR.ParseMetrologicalDurationToMs(""),                              Is.Null);
                Assert.That(EVMetrologicalCBOR.ParseMetrologicalDurationToMs("500 µs")?.ToString(),            Is.EqualTo("0.5"));
                Assert.That(EVMetrologicalCBOR.ParseMetrologicalDurationToMs("2 min")?.ToString(),             Is.EqualTo("120000"));
                Assert.That(EVMetrologicalCBOR.ParseMetrologicalDurationToMs("1 h")?.ToString(),               Is.EqualTo("3600000"));
                Assert.That(EVMetrologicalCBOR.ParseMetrologicalDurationToMs("1 d")?.ToString(),               Is.EqualTo("86400000"));
                Assert.That(EVMetrologicalCBOR.ParseMetrologicalDurationToMs("10 kWh"),                        Is.Null);
                Assert.That(EVMetrologicalCBOR.ParseMetrologicalDurationToMs("not-a-duration"),                Is.Null);

                Assert.That(EVMetrologicalCBOR.ParseMetrologicalMeasurement("3600000 J")?.EnergyKWh?.ToString(),  Is.EqualTo("1"));
                Assert.That(EVMetrologicalCBOR.ParseMetrologicalMeasurement("3.6 MJ")?.EnergyKWh?.ToString(),     Is.EqualTo("1"));
                Assert.That(EVMetrologicalCBOR.ParseMetrologicalMeasurement("1000 mWh")?.EnergyJoules?.ToString(), Is.EqualTo("3600"));
                Assert.That(EVMetrologicalCBOR.ParseMetrologicalMeasurement("1 MWh")?.EnergyKWh?.ToString(),      Is.EqualTo("1000"));
                Assert.That(EVMetrologicalCBOR.ParseMetrologicalMeasurement("400 V"),                             Is.Not.Null);
                Assert.That(EVMetrologicalCBOR.ParseMetrologicalMeasurement("400 V")?.EnergyJoules,               Is.Null);
                Assert.That(EVMetrologicalCBOR.ParseMetrologicalMeasurement("400 V")?.EnergyKWh,                  Is.Null);
                Assert.That(EVMetrologicalCBOR.ParseMetrologicalMeasurement(""),                                  Is.Null);
                Assert.That(EVMetrologicalCBOR.ParseMetrologicalMeasurement("invalid-text"),                      Is.Null);

                Assert.That(EVMetrologicalCBOR.FormatMsAsMetrologicalText (ExactDecimal.Parse("120.5")),  Is.EqualTo("120.5 ms"));
                Assert.That(EVMetrologicalCBOR.FormatKWhAsMetrologicalText(ExactDecimal.Parse("68.42")),  Is.EqualTo("68.42 kWh"));

            });

            var numericCbor = TextMap(("timestamp", CBORValue.FromText("2026-12-03T12:00:00Z")),
                                      ("offset",    CBORValue.FromInt64(120))).ToByteArray();

            Assert.Throws<EVMcborValidationException>(() => EVMetrologicalCBOR.DecodeMcborToEVObject(numericCbor));
            Assert.That(JToken.DeepEquals(EVMetrologicalCBOR.DecodeMcborToEVObject(numericCbor, StrictMetrologicalTags: false),
                                          ParseJSON("""{ "timestamp": "2026-12-03T12:00:00Z", "offset": 120 }""")),  Is.True);

            // A protected header whose algorithm is a boolean, written byte by byte,
            // because no COSE library would build it.
            var evKey             = PrivateScalarKey("0000000000000000000000000000000000000000000000000000000000000031", COSECurve.P256, COSEAlgorithm.ES256);
            var badProtected      = CBORValue.FromMap([ new KeyValuePair<CBORValue, CBORValue>(COSEHeaderLabel.Algorithm, CBORValue.FromBoolean(true)) ]).ToByteArray();
            var malformedAlgCose  = CBORValue.Tagged(CBORTag.COSESign1, CBORValue.FromArray(
                                        CBORValue.FromBytes(badProtected),
                                        CBORValue.FromMap([]),
                                        CBORValue.FromBytes(EVMetrologicalCBOR.EncodeEVObjectToMcbor(ParseJSON("""{ "timestamp": "2026-12-03T12:00:00Z", "value": "1 kWh" }"""))),
                                        CBORValue.FromBytes(new Byte[64])
                                    )).ToByteArray();

            var algErrResult      = EVMetrologicalCBOR.VerifyEVObjectCOSE(malformedAlgCose, evKey.ToPublicCOSEKey());

            Assert.Multiple(() => {
                Assert.That(algErrResult.Verified,       Is.False);
                Assert.That(algErrResult.FailureReason,  Is.Not.Null);
            });

        }

        #endregion

        #region CoversStationReadingContradictionAndEmptyCTRs()

        /// <summary>
        /// Two empty records merge with a warning; a vehicle confirmation that
        /// references a station reading the station record contradicts is an error.
        /// </summary>
        [Test]
        public void CoversStationReadingContradictionAndEmptyCTRs()
        {

            var emptyResult = EVDualCTRMerge.ReconcileDualCTRs(
                                  ParseJSON("""{ "@id": "urn:empty:s", "@context": "https://open.charging.cloud/contexts/CTR+json", "certainty": 1, "chargingSessions": [] }"""),
                                  ParseJSON("""{ "@id": "urn:empty:v", "@context": "https://open.charging.cloud/contexts/CTR+json", "certainty": 1, "chargingSessions": [] }""")
                              );

            Assert.That(emptyResult.Status, Is.EqualTo(EVVerificationStatus.Warning));

            var stationCTR = LoadJSONFixture("dual-ctr-station.json");
            var vehicleCTR = LoadJSONFixture("dual-ctr-vehicle.json");

            if (vehicleCTR["chargingSessions"]?[0]?["evConfirmations"]?[0]?["stationReadingRef"] is JObject stationReadingRef)
                stationReadingRef["reading"] = "9999.000 kWh";

            var conflict   = EVDualCTRMerge.ReconcileDualCTRs(stationCTR, vehicleCTR);
            var comparison = conflict.SessionComparisons.FirstOrDefault(comparison => comparison.SessionId?.Value<String>() == "urn:session:fixture:1");

            Assert.Multiple(() => {
                Assert.That(comparison?.ConflictingStationReadings.Select(id => id?.Value<String>()),  Does.Contain("urn:meter:station:fixture:1"));
                Assert.That(comparison?.Findings.Any(finding => finding.Code == "DUAL_CTR_STATION_READING_CONFLICT"),  Is.True);
            });

        }

        #endregion

        #region VerifiesTheSimulatedWinterSession()

        /// <summary>
        /// A simulated 40 minute DC winter session: 18 intermediate readings,
        /// tapering power, variable EV heating, a clock sync every 10 minutes
        /// and 20 signed confirmations.
        /// </summary>
        [Test]
        public async Task VerifiesTheSimulatedWinterSession()
        {

            var record    = await LoadRecord("dc-session-40min-winter-heating.json");
            var session   = record.ChargingSessions[0];
            var stValues  = session.Measurements[0].Values;

            Assert.Multiple(() => {
                Assert.That(stValues,                                                                    Has.Count.EqualTo(20));
                Assert.That(session.SourceJSON?["measurements"]?[0]?["values"]?.Count(value => value["trigger"]?.Value<String>() == "T"),  Is.EqualTo(18));
                Assert.That(stValues[2].Value - stValues[1].Value,                                       Is.GreaterThan(stValues[19].Value - stValues[18].Value));
            });

            var ev = VerifyWithPinnedKeys(record, session);

            Assert.That(ev, Is.Not.Null);

            var bmsResult = ev!.EVMeasurementResults.FirstOrDefault(result => result.MeasuringPoint?.Value<String>() == "bms");
            var auxResult = ev. EVMeasurementResults.FirstOrDefault(result => result.MeasuringPoint?.Value<String>() == "auxiliary");

            Assert.Multiple(() => {

                Assert.That(ev.ClockComparisonResults,                        Has.Count.EqualTo(1));
                Assert.That(ev.ClockComparisonResults[0].Status,              Is.EqualTo(EVVerificationStatus.Valid));
                Assert.That(ev.ClockComparisonResults[0].SampleCount,         Is.EqualTo(5));
                Assert.That(ev.ClockComparisonResults[0].ChainValid,          Is.True);
                Assert.That(ev.ClockComparisonResults[0].InitialOffset,       Is.EqualTo("18 ms"));
                Assert.That(ev.ClockComparisonResults[0].FinalOffset,         Is.EqualTo("34 ms"));

                Assert.That(ev.EVMeasurementResults,                          Has.Count.EqualTo(2));
                Assert.That(bmsResult?.Status,                                Is.EqualTo(EVVerificationStatus.Valid));
                Assert.That(bmsResult?.SampleCount,                           Is.EqualTo(20));
                Assert.That(bmsResult?.ChainValid,                            Is.True);
                Assert.That(bmsResult?.MonotonicValid,                        Is.True);
                Assert.That(auxResult?.Status,                                Is.EqualTo(EVVerificationStatus.Valid));
                Assert.That(auxResult?.SampleCount,                           Is.EqualTo(20));
                Assert.That(auxResult?.ChainValid,                            Is.True);
                Assert.That(auxResult?.MonotonicValid,                        Is.True);

                Assert.That(ev.EVConfirmationResults,                         Has.Count.EqualTo(20));

                foreach (var confirmation in ev.EVConfirmationResults ?? [])
                {
                    Assert.That(confirmation.Status,                          Is.EqualTo(EVVerificationStatus.Valid));
                    Assert.That(confirmation.Decision?.Value<String>(),       Is.EqualTo("accepted"));
                    Assert.That(confirmation.StationReadingMatched,           Is.True);
                    Assert.That(confirmation.EVReadingMatched,                Is.True);
                    Assert.That(confirmation.ChainValid,                      Is.True);
                }

                // Reconciliation reports the variable heating auxiliary energy. The cable and OBC
                // loss estimates are unsigned, so neither residual nor verdict exists.
                Assert.That(ev.ReconciliationResult?.Charge?.Verdict,         Is.EqualTo("unknown"));
                Assert.That(ev.ReconciliationResult?.Charge?.Difference,      Is.EqualTo("2.114 kWh"));
                Assert.That(ev.ReconciliationResult?.Charge?.Residual,        Is.Null);
                Assert.That(ev.ReconciliationResult?.Charge?.EVAuxiliaryEnergy, Is.Not.Null);

            });

        }

        #endregion

        #region VerifiesTheSimulatedStationDeviationSession()

        /// <summary>
        /// A simulated 40 minute DC session in which the station overbills: the
        /// EV rejects with signed confirmations and the balance deviates.
        /// </summary>
        [Test]
        public async Task VerifiesTheSimulatedStationDeviationSession()
        {

            var record         = await LoadRecord("dc-session-40min-station-deviation.json");
            var ev             = VerifyWithPinnedKeys(record, record.ChargingSessions[0]);

            Assert.That(ev, Is.Not.Null);

            var confirmations  = ev!.EVConfirmationResults ?? [];

            Assert.Multiple(() => {

                Assert.That(confirmations,                                                                   Has.Count.EqualTo(20));
                Assert.That(confirmations.Count(confirmation => confirmation.Decision?.Value<String>() == "accepted"),  Is.EqualTo(12));
                Assert.That(confirmations.Count(confirmation => confirmation.Decision?.Value<String>() == "rejected"),  Is.EqualTo(8));

                foreach (var confirmation in confirmations)
                {
                    Assert.That(confirmation.Status,                    Is.EqualTo(EVVerificationStatus.Valid));
                    Assert.That(confirmation.StationReadingMatched,     Is.True);
                    Assert.That(confirmation.ChainValid,                Is.True);
                }

                Assert.That(confirmations[12].ErrorCode?.Value<String>(),                 Is.EqualTo("METERING_DEVIATION_EXCEEDED"));

                // The signed difference contains the station overbilling. Without signed loss
                // estimates and station uncertainty, residual and verdict stay open.
                Assert.That(ev.ReconciliationResult?.Charge?.Verdict,                     Is.EqualTo("unknown"));
                Assert.That(ev.ReconciliationResult?.Charge?.Difference,                  Is.EqualTo("7.314 kWh"));
                Assert.That(ev.ReconciliationResult?.Charge?.Residual,                    Is.Null);

            });

            // Neither an inflated station uncertainty nor a declared loss that absorbs the
            // overbilling may turn it into "withinTolerance" (ChargyCore.TS af483c7, 8420106).
            var session = EVSessionView.FromChargingSession(record.ChargingSessions[0]);
            foreach (var measurement in EVJSON.Objects(session["measurements"]))
                foreach (var value in EVJSON.Objects(measurement["values"]))
                    value["measurementUncertainty"] = "10000 kWh";
            if (session["evReconciliation"]?["directions"]?["charge"] is JObject declared)
                declared["estimatedCableLoss"] = "(5.200 ±0.001) kWh, k=2";

            var inflated = EVMeasurementVerification.VerifySessionEVData(
                               session,
                               record.SourceJSON!,
                               DocumentSignatures.CollectDocumentPublicKeys(record.SourceJSON!)
                           )?.ReconciliationResult?.Charge;

            Assert.That(inflated, Is.Not.Null);

            Assert.Multiple(() => {
                Assert.That(inflated!.Verdict,           Is.EqualTo("unknown"));
                Assert.That(inflated.UncertaintyBound,   Is.Null);
                Assert.That(inflated.Difference,         Is.EqualTo("7.314 kWh"));
                Assert.That(inflated.Residual,           Is.Null);
                var budget = inflated.Metrology(new BalancePolicy("1 kWh", "2", "independent", AlignmentUncertainty: "1 Wh"))["budget"]!;
                Assert.That(budget["terms"]!.Count(),    Is.Zero);
                Assert.That((String?) budget["reason"],  Is.EqualTo("BALANCE_UNAVAILABLE"));
                Assert.That(inflated.Findings.Any(finding => finding.Code     == "RECONCILIATION_UNRESOLVED" &&
                                                             finding.Severity == EVFindingSeverity.Warning   &&
                                                             finding.Details  == "Unsigned interval estimate: estimatedCableLoss"),  Is.True);
                Assert.That(inflated.Findings.Any(finding => finding.Code     == "RECONCILIATION_STATION_UNCERTAINTY_UNSIGNED" &&
                                                             finding.Severity == EVFindingSeverity.Informational),                  Is.True);
            });

        }

        #endregion

    }

}
