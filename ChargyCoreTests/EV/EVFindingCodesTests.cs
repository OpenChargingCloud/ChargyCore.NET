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

using NUnit.Framework;

using cloud.charging.open.chargy.Crypto;
using cloud.charging.open.chargy.EV;

using static cloud.charging.open.chargy.tests.EV.EVTestHelpers;

#endregion

namespace cloud.charging.open.chargy.tests.EV
{

    /// <summary>
    /// What is said about a signature, a hash chain or a clock that is wrong. Every
    /// test starts with evidence that is accepted, and changes one thing.
    /// </summary>
    [TestFixture]
    public class EVFindingCodesTests
    {

        #region (private) Keys, document and session

        private static readonly SignatureKeyPair vehicle = SignatureSuites.Get("ECDSA-P256").GenerateKeyPair();
        private static readonly SignatureKeyPair station = SignatureSuites.Get("ECDSA-P256").GenerateKeyPair();

        private static readonly DocumentPublicKey[] pins = [
            Pin("ev-key", "ev", "ECDSA-secp256r1", vehicle.PublicKey, "oem-measurement", [ "signEVMeasurements", "signEVConfirmations", "signClockComparisons", "signCPEvents", "scheduleReadings" ]),
            Pin("st-key", "st", "ECDSA-secp256r1", station.PublicKey, "station",         [ "countersignEV" ])
        ];

        private static JObject Document()
            => new () {
                   ["electricVehicles"]  = new JArray(new JObject { ["@id"] = "ev" }),
                   ["chargingStations"]  = new JArray(new JObject { ["@id"] = "st" })
               };

        private static JObject Session()
            => new () { ["@id"] = "session", ["electricVehicleId"] = "ev", ["chargingStationId"] = "st" };

        private static void Sign(JObject Receipt)
        {
            Receipt.Remove("signatures");
            Receipt.Remove("stationCountersignatures");
            Receipt["signatures"] = new JArray(SignObjectJCS(Receipt, "ev-key", "ECDSA-secp256r1-SHA256", vehicle.PrivateKey, [ "signatures", "stationCountersignatures" ], "electricVehicle"));
        }

        private static void Countersign(JObject Receipt)
            => Receipt["stationCountersignatures"] = new JArray(SignObjectJCS(Receipt, "st-key", "ECDSA-secp256r1-SHA256", station.PrivateKey, [ "stationCountersignatures" ], "chargingStation"));

        private static void Damage(JToken Signature)
        {
            // Still a well-formed signature, but of something else.
            var other = new JObject { ["something"] = "else" };
            Signature["value"] = SignObjectJCS(other, "ev-key", "ECDSA-secp256r1-SHA256", vehicle.PrivateKey, [], "electricVehicle")["value"]!.DeepClone();
        }

        private static String[] Codes(IEnumerable<EVFinding> Findings)
            => [.. Findings.Select(finding => finding.Code).Distinct().Order(StringComparer.Ordinal)];

        #endregion


        #region Confirmations

        private static JObject[] Confirmations(Action<JObject, JObject>? BeforeSigning = null, Action<JObject, JObject>? AfterSigning = null)
        {

            var context = EVSignaturePolicy.CreateEVSignatureContext(EVReceipt.Confirmation, Session());

            JObject Confirmation(Int32 Number) => new () {
                ["@id"]                       = $"c{Number}",
                ["sequenceNumber"]            = Number,
                ["previousConfirmationHash"]  = JValue.CreateNull(),
                ["timestamp"]                 = $"2026-12-01T22:0{Number}:00.000Z",
                ["electricVehicleId"]         = "ev",
                ["decision"]                  = "accepted",
                ["signatureContext"]          = context.DeepClone(),
                ["stationReadingRef"]         = new JObject { ["energyMeterId"] = "m", ["timestamp"] = $"2026-12-01T22:0{Number}:00.000Z", ["reading"] = "1 kWh", ["rawPayloadHash"] = "sha256:00" }
            };

            var first  = Confirmation(1);
            var second = Confirmation(2);

            // The second one refers to the first one as it is signed, so its hash comes last.
            second["previousConfirmationHash"] = "";
            BeforeSigning?.Invoke(first, second);
            Sign(first);
            Countersign(first);
            if ((String?) second["previousConfirmationHash"] == "")
                second["previousConfirmationHash"] = DocumentSignatures.ComputeCanonicalObjectHash(first, [ "stationCountersignatures", "verificationResult", "result", "errors", "warnings" ]);
            Sign(second);
            Countersign(second);
            AfterSigning?.Invoke(first, second);

            return [ first, second ];

        }

        private static IReadOnlyList<EVConfirmationVerificationResult> Verify(JObject[] Confirmations, JObject? Document = null)
            => EVConfirmationVerification.VerifyEVConfirmations(new JArray(Confirmations), Session(), Document ?? EVFindingCodesTests.Document(), pins);

        [Test]
        public void TwoProperConfirmationsAreAccepted()
        {

            var results = Verify(Confirmations());

            foreach (var result in results)
                Assert.Multiple(() => {
                    Assert.That(result.ChainValid,                                                     Is.True);
                    Assert.That(result.SignatureVerification.Status,                                   Is.EqualTo(DocumentSignaturesStatus.AllValid));
                    Assert.That(result.SignatureVerification.Assessments.Single().Authorization,       Is.EqualTo(EVSignatureAuthorization.Authorized));
                    Assert.That(result.CountersignatureVerification?.Status,                           Is.EqualTo(DocumentSignaturesStatus.AllValid));
                    Assert.That(result.CountersignatureVerification?.Assessments.Single().Authorization, Is.EqualTo(EVSignatureAuthorization.Authorized));

                    // The session has no readings, which is all there is to say about them.
                    Assert.That(Codes(result.Findings),                                                Is.EqualTo(new[] { "EV_CONFIRMATION_STATION_READING_NOT_FOUND" }).
                                                                                                       Or.EqualTo(new[] { "EV_CONFIRMATION_ORIGINAL_UNAVAILABLE" }));
                });

        }

        [TestCase("gap",               "EV_CONFIRMATION_SEQUENCE_GAP")]
        [TestCase("repeated",          "EV_CONFIRMATION_SEQUENCE_GAP")]
        [TestCase("hash",              "EV_CONFIRMATION_CHAIN_BROKEN")]
        [TestCase("no predecessor",    "EV_CONFIRMATION_CHAIN_BROKEN")]
        [TestCase("first resigned",    "EV_CONFIRMATION_CHAIN_BROKEN")]
        [TestCase("signature",         "EV_CONFIRMATION_SIGNATURE_INVALID")]
        [TestCase("field",             "EV_CONFIRMATION_SIGNATURE_INVALID")]
        [TestCase("countersignature",  "EV_CONFIRMATION_COUNTERSIGNATURE_INVALID")]
        [TestCase("other vehicle",     "EV_SIGNATURE_REFERENCE_CONFLICT")]
        public void AWrongConfirmationIsInvalid(String Change, String Code)
        {

            var confirmations = Confirmations(
                                    (first, second) => {
                                        if (Change == "gap")             second["sequenceNumber"]            = 3;
                                        if (Change == "repeated")        second["sequenceNumber"]            = 1;
                                        if (Change == "hash")            second["previousConfirmationHash"]  = "sha256:" + new String('0', 64);
                                        if (Change == "no predecessor")  second["previousConfirmationHash"]  = JValue.CreateNull();
                                        if (Change == "other vehicle")   second["electricVehicleId"]         = "another";
                                    },
                                    (first, second) => {
                                        if (Change == "first resigned")  { first["decision"] = "acknowledged"; Sign(first); Countersign(first); }
                                        if (Change == "signature")       Damage(second["signatures"]![0]!);
                                        if (Change == "field")           second["decision"] = "acknowledged";
                                        if (Change == "countersignature") Damage(second["stationCountersignatures"]![0]!);
                                    }
                                );

            var results = Verify(confirmations);

            Assert.That(results[1].Status,           Is.EqualTo(EVVerificationStatus.Invalid));
            Assert.That(Codes(results[1].Findings),  Does.Contain(Code));
            Assert.That(Codes(results[0].Findings),  Does.Not.Contain(Code));

        }

        [Test]
        public void AMissingBeginOfTheChainIsSaid()
        {

            var results = Verify(Confirmations((first, _) => first["previousConfirmationHash"] = "sha256:" + new String('1', 64)));

            Assert.That(results[0].ChainValid,       Is.False);
            Assert.That(Codes(results[0].Findings),  Does.Contain("EV_CONFIRMATION_CHAIN_TRUNCATED_HEAD"));
            Assert.That(results[1].ChainValid,       Is.True);

        }

        /// <summary>A station cannot repair the signature of a vehicle with its own one.</summary>
        [Test]
        public void ACountersignatureDoesNotReplaceTheSignature()
        {

            var invalid = Verify(Confirmations(null, (_, second) => { Damage(second["signatures"]![0]!); Countersign(second); }))[1].CountersignatureVerification!;
            Assert.That(invalid.Status,                                Is.EqualTo(DocumentSignaturesStatus.AllValid));
            Assert.That(invalid.Assessments.Single().Authorization,    Is.Not.EqualTo(EVSignatureAuthorization.Authorized));
            Assert.That(Codes(invalid.Assessments.Single().Findings),  Does.Contain("EV_COUNTERSIGNATURE_PRIMARY_INVALID"));

            // The signature is right, but nobody vouches for the key of the vehicle.
            var document = Document();
            document["electricVehicles"]![0]!["publicKeys"] = new JArray(BuildKeyEntry("ev-key", "ev", "ECDSA-secp256r1", vehicle.PublicKey, "oem-measurement", [ "signEVConfirmations" ]));
            document["chargingStations"]![0]!["publicKeys"] = new JArray(BuildKeyEntry("st-key", "st", "ECDSA-secp256r1", station.PublicKey, "station",         [ "countersignEV" ]));
            var unproven = EVConfirmationVerification.VerifyEVConfirmations(new JArray(Confirmations()), Session(), document)[1].CountersignatureVerification!;
            Assert.That(unproven.Status,                                Is.EqualTo(DocumentSignaturesStatus.AllValid));
            Assert.That(unproven.Assessments.Single().Authorization,    Is.EqualTo(EVSignatureAuthorization.Unproven));
            Assert.That(Codes(unproven.Assessments.Single().Findings),  Does.Contain("EV_COUNTERSIGNATURE_PRIMARY_UNAUTHORIZED"));

        }

        [Test]
        public void TwoVehiclesOfTheSameNameAreNoIssuer()
        {

            var document = Document();
            ((JArray) document["electricVehicles"]!).Add(new JObject { ["@id"] = "ev" });

            var assessment = Verify(Confirmations(), document)[0].SignatureVerification.Assessments.Single();

            Assert.That(assessment.Authorization,    Is.EqualTo(EVSignatureAuthorization.Rejected));
            Assert.That(Codes(assessment.Findings),  Does.Contain("EV_SIGNATURE_AMBIGUOUS_ISSUER"));

        }

        #endregion

        #region Clocks

        private static ClockComparisonSeriesVerificationResult VerifyClocks(Action<JObject, JObject>? BeforeSigning = null, Action<JObject, JObject>? AfterSigning = null)
        {

            var series = new JObject {
                             ["@id"]          = "clocks",
                             ["name"]         = "CLOCK_OFFSET_STATION_CONTROLLER",
                             ["method"]       = "iso15118-header-rtt",
                             ["tolerance"]    = "2000 ms",
                             ["verifyChain"]  = true,
                             ["evClock"]      = new JObject { ["clockId"] = "ev-clock" },
                             ["peerRole"]     = "stationController",
                             ["peerClockId"]  = "st-clock"
                         };

            var context = EVSignaturePolicy.CreateEVSignatureContext(EVReceipt.ClockComparison, Session(), series);

            JObject Sample(Int32 Minute, String Phase) => new () {
                ["timestamp"]               = $"2026-12-01T22:0{Minute}:00.000Z",
                ["offset"]                  = "(100 ±20) ms",
                ["measurementUncertainty"]  = "20 ms",
                ["phase"]                   = Phase,
                ["evSystemUptime"]          = $"{1000 + 60 * Minute} s",
                ["peerSystemUptime"]        = $"{5000 + 60 * Minute} s",
                ["withinTolerance"]         = true,
                ["previousValueHash"]       = JValue.CreateNull(),
                ["signatureContext"]        = context.DeepClone()
            };

            var first  = Sample(1, "sessionStart");
            var second = Sample(5, "sessionEnd");
            second["previousValueHash"] = "";

            BeforeSigning?.Invoke(first, second);
            Sign(first);
            Countersign(first);
            if ((String?) second["previousValueHash"] == "")
                second["previousValueHash"] = DocumentSignatures.ComputeCanonicalObjectHash(first);
            Sign(second);
            Countersign(second);
            AfterSigning?.Invoke(first, second);

            series["values"] = new JArray(first, second);

            return EVClockAlignment.VerifyClockComparisonSeries(series, Document(), Session(), pins);

        }

        [Test]
        public void AProperClockComparisonHasNoFindings()
        {
            var result = VerifyClocks();
            Assert.That(result.ValueResults.SelectMany(value => value.Findings).Select(finding => finding.Code + " " + finding.Details), Is.Empty);
            Assert.That(result.Status,      Is.EqualTo(EVVerificationStatus.Valid));
            Assert.That(result.ChainValid,  Is.True);
        }

        [TestCase("genesis",           0, "CLOCK_CHAIN_INVALID_GENESIS",     false)]
        [TestCase("chain",             1, "CLOCK_CHAIN_BROKEN",              false)]
        [TestCase("tolerance",         1, "CLOCK_TOLERANCE_CLAIM_MISMATCH",  true)]
        [TestCase("exceeded",          1, "CLOCK_TOLERANCE_CLAIM_MISMATCH",  true)]
        [TestCase("signature",         1, "CLOCK_SIGNATURE_INVALID",         true)]
        [TestCase("field",             1, "CLOCK_SIGNATURE_INVALID",         true)]
        public void AWrongClockComparisonIsInvalid(String Change, Int32 Sample, String Code, Boolean ChainValid)
        {

            var result = VerifyClocks(
                             (first, second) => {
                                 if (Change == "genesis")    first ["previousValueHash"]  = "sha256:" + new String('1', 64);
                                 if (Change == "chain")      second["previousValueHash"]  = "sha256:" + new String('0', 64);
                                 if (Change == "tolerance")  second["withinTolerance"]    = false;
                                 if (Change == "exceeded")   second["offset"]             = "(3000 ±20) ms";
                             },
                             (first, second) => {
                                 if (Change == "signature")  Damage(second["signatures"]![0]!);
                                 if (Change == "field")      second["phase"] = "tariffBoundary";
                             }
                         );

            Assert.That(result.Status,                                    Is.EqualTo(EVVerificationStatus.Invalid));
            Assert.That(result.ChainValid,                                Is.EqualTo(ChainValid));
            Assert.That(Codes(result.ValueResults[Sample].    Findings),  Does.Contain(Code));
            Assert.That(Codes(result.ValueResults[1 - Sample].Findings),  Does.Not.Contain(Code));

        }

        [TestCase("countersignature",  "CLOCK_COUNTERSIGNATURE_INVALID")]
        [TestCase("step",              "CLOCK_STEP_DETECTED")]
        public void ADoubtfulClockComparisonIsNotValid(String Change, String Code)
        {

            var result = VerifyClocks(
                             (_, second) => { if (Change == "step")              second["peerSystemUptime"] = "5302 s"; },
                             (_, second) => { if (Change == "countersignature")  Damage(second["stationCountersignatures"]![0]!); }
                         );

            Assert.That(result.Status,                            Is.Not.EqualTo(EVVerificationStatus.Valid));
            Assert.That(Codes(result.ValueResults[1].Findings),   Does.Contain(Code));
            Assert.That(result.ClockStepsDetected.Count,          Is.EqualTo(Change == "step" ? 1 : 0));

        }

        #endregion

        #region Readings, requests and control pilot events

        [TestCase(false)]
        [TestCase(true)]
        public void TheFirstReadingOfAChainHasNoPredecessor(Boolean WithPredecessor)
        {

            var value = Sample("2026-12-01T22:00:00Z", "1 kWh");
            value["previousValueHash"] = WithPredecessor ? "sha256:" + new String('1', 64) : JValue.CreateNull();

            var session = Session();
            session["evMeasurements"] = new JArray(new JObject {
                ["energyMeterId"]  = "m", ["electricVehicleId"] = "ev", ["name"] = "EV_ENERGY_CHARGED", ["obis"] = "1-0:1.8.0*255",
                ["direction"]      = "charge", ["measuringPoint"] = "inlet", ["independentOfEVSE"] = true, ["verifyChain"] = true,
                ["values"]         = new JArray(value)
            });

            var series = EVMeasurementVerification.VerifySessionEVData(session, Document())!.EVMeasurementResults.Single();

            Assert.That(series.ChainValid,                             Is.EqualTo(!WithPredecessor));
            Assert.That(Codes(series.ValueResults.Single().Findings).Contains("EV_CHAIN_INVALID_GENESIS"), Is.EqualTo(WithPredecessor));

        }

        [TestCase(false)]
        [TestCase(true)]
        public void TheSignatureOfAReadingRequestIsChecked(Boolean Changed)
        {

            var request = new JObject {
                ["@id"]              = "r",
                ["issuedAt"]         = "2026-12-01T22:00:00.000Z",
                ["targetTimestamp"]  = "2026-12-01T22:05:00.000Z",
                ["reason"]           = "TariffChange",
                ["clockReference"]   = "ev",
                ["maxTimeDeviation"] = "100 ms",
                ["issuerRole"]       = "electricVehicle",
                ["targetRole"]       = "electricVehicle",
                ["signatureContext"] = EVSignaturePolicy.CreateEVSignatureContext(EVReceipt.ScheduledReading, Session())
            };
            request["signatures"] = new JArray(SignObjectJCS(request, "ev-key", "ECDSA-secp256r1-SHA256", vehicle.PrivateKey, [ "signatures" ], "electricVehicle"));

            if (Changed)
                request["targetTimestamp"] = "2026-12-01T22:05:00.001Z";

            var result = ScheduledReadingVerification.VerifyScheduledReadingRequests(new JArray(request), Session(), Document(), pins).Single();

            Assert.That(result.SignatureVerification.Status,                                   Is.EqualTo(Changed ? DocumentSignaturesStatus.NoneValid : DocumentSignaturesStatus.AllValid));
            Assert.That(Codes(result.Findings).Contains("SCHEDULED_READING_SIGNATURE_INVALID"), Is.EqualTo(Changed));
            if (Changed)
                Assert.That(result.Status, Is.EqualTo(EVVerificationStatus.Invalid));

        }

        [TestCase(false)]
        [TestCase(true)]
        public void TheSignatureOfAControlPilotEventIsChecked(Boolean Changed)
        {

            var message = new JObject {
                ["@id"]               = "e",
                ["timestamp"]         = "2026-12-01T22:00:00.000Z",
                ["code"]              = "CP_STATE_CHANGED",
                ["data"]              = new JObject { ["issuerRole"] = "electricVehicle", ["previousState"] = "A", ["currentState"] = "B", ["milestone"] = "plugIn" },
                ["signatureContext"]  = EVSignaturePolicy.CreateEVSignatureContext(EVReceipt.ControlPilot, Session())
            };
            message["signatures"] = new JArray(SignObjectJCS(message, "ev-key", "ECDSA-secp256r1-SHA256", vehicle.PrivateKey, [ "signatures" ], "electricVehicle"));

            if (Changed)
                message["data"]!["currentState"] = "C";

            var session = Session();
            session["legallyRelevantLogMessages"] = new JArray(message);

            var result = EVReconciliation.VerifyControlPilotEvents(session, Document(), pins)!;

            Assert.That(result.Events.Single().SignatureVerification.Status,           Is.EqualTo(Changed ? DocumentSignaturesStatus.NoneValid : DocumentSignaturesStatus.AllValid));
            Assert.That(Codes(result.Findings).Contains("CP_EVENT_SIGNATURE_INVALID"),  Is.EqualTo(Changed));
            Assert.That(result.Status == EVVerificationStatus.Invalid,                  Is.EqualTo(Changed));

        }

        #endregion

        #region Two records of one session

        private static JObject Record(String Id, params JObject[] Confirmations)
        {

            var session = Session();
            session["begin"] = "2026-12-01T21:45:00Z";

            if (Confirmations.Length > 0)
                session["evConfirmations"] = new JArray(Confirmations.Select(confirmation => confirmation.DeepClone()));

            var record = Document();
            record["@id"]               = Id;
            record["@context"]          = new JArray("https://open.charging.cloud/contexts/CTR+json", ChargeTransparencyRecord.CTREVExtensionContext);
            record["begin"]             = "2026-12-01T21:45:00Z";
            record["chargingSessions"]  = new JArray(session);

            return record;

        }

        /// <summary>
        /// A station that leaves out the rejection of a vehicle is contradicted when the
        /// vehicle's signature is trusted. Without that proof it is a warning.
        /// </summary>
        [TestCase("rejected", true,  "DUAL_CTR_OMITTED_REJECTION",           EVFindingSeverity.Error)]
        [TestCase("rejected", false, "DUAL_CTR_OMITTED_REJECTION_UNPROVEN",  EVFindingSeverity.Warning)]
        [TestCase("accepted", true,  "DUAL_CTR_OMITTED_CONFIRMATION",        EVFindingSeverity.Warning)]
        public void AnOmittedConfirmationIsSaid(String Decision, Boolean Trusted, String Code, EVFindingSeverity Severity)
        {

            var confirmation = Confirmations((first, _) => {
                                                 first["decision"] = Decision;
                                                 if (Decision == "rejected")
                                                     first["errorCode"] = "METERING_DEVIATION_EXCEEDED";
                                             })[0];

            var result    = EVDualCTRMerge.ReconcileDualCTRs(Record("station"), Record("vehicle", confirmation), Trusted ? pins : []);
            var findings  = result.SessionComparisons.Single().Findings.Where(finding => finding.Code.StartsWith("DUAL_CTR_OMITTED", StringComparison.Ordinal)).ToArray();

            Assert.That(findings.Select(finding => finding.Code),      Is.EqualTo(new[] { Code }));
            Assert.That(findings.Single().Severity,                    Is.EqualTo(Severity));
            Assert.That(result.SessionComparisons.Single().Status,     Is.Not.EqualTo(EVVerificationStatus.Valid));

            // Both records have it, so nothing was left out.
            var complete  = EVDualCTRMerge.ReconcileDualCTRs(Record("station", confirmation), Record("vehicle", confirmation), pins);
            Assert.That(Codes(complete.SessionComparisons.Single().Findings), Has.None.StartsWith("DUAL_CTR_OMITTED"));

        }

        /// <summary>tests/ImportIsolation.tests.ts:231 and :146: the keys of a receipt are named the way its own record says.</summary>
        [Test]
        public void AMergedRecordChecksEveryReceiptWithThePipelineOfItsOrigin()
        {

            static String KeyId(Byte[] PublicKey) => Convert.ToBase64String(SHA256.HashData(PublicKey));

            static JObject Key(Byte[] PublicKey)
                => new () { ["algorithm"] = "ECDSA-secp256r1", ["encodings"] = new JArray("raw", "hex"), ["value"] = Convert.ToHexString(PublicKey) };

            var value = Sample("2026-12-01T22:00:00Z", "1 kWh");
            value["signatures"]                = new JArray(SignObjectJCS(value, KeyId(vehicle.PublicKey), "ECDSA-secp256r1-SHA256", vehicle.PrivateKey, [ "signatures", "stationCountersignatures" ], "electricVehicle"));
            value["stationCountersignatures"]  = new JArray(SignObjectJCS(value, KeyId(station.PublicKey), "ECDSA-secp256r1-SHA256", station.PrivateKey, [ "stationCountersignatures" ], "chargingStation"));

            var vehicleRecord = Record("vehicle");
            vehicleRecord["keyIdGeneration"]                       = new JArray("raw", "SHA-256", "base64");
            vehicleRecord["electricVehicles"]![0]!["publicKeys"]   = new JArray(Key(vehicle.PublicKey));
            vehicleRecord["publicKeys"]                            = new JArray(Key(station.PublicKey));
            vehicleRecord["chargingSessions"]![0]!["evMeasurements"] = new JArray(new JObject {
                ["energyMeterId"]  = "m", ["electricVehicleId"] = "ev", ["name"] = "EV_ENERGY_CHARGED", ["obis"] = "1-0:1.8.0*255",
                ["direction"]      = "charge", ["measuringPoint"] = "inlet", ["independentOfEVSE"] = true,
                ["values"]         = new JArray(value)
            });

            var stationRecord = Record("station");
            stationRecord["keyIdGeneration"] = new JArray("raw", "SHA-256", "hex");

            var result  = EVDualCTRMerge.ReconcileDualCTRs(stationRecord, vehicleRecord);
            var reading = EVMeasurementVerification.VerifySessionEVData((JObject) result.MergedCTR["chargingSessions"]![0]!, result.MergedCTR)!.EVMeasurementResults.Single().ValueResults.Single();

            Assert.Multiple(() => {
                Assert.That(result.MergedCTR["keyIdGeneration"],            Is.Null, "no single way describes both");
                Assert.That(reading.SignatureVerification.Status,           Is.EqualTo(DocumentSignaturesStatus.AllValid));
                Assert.That(reading.CountersignatureVerification?.Status,   Is.EqualTo(DocumentSignaturesStatus.AllValid));
            });

            stationRecord["keyIdGeneration"] = vehicleRecord["keyIdGeneration"]!.DeepClone();
            Assert.That(JToken.DeepEquals(EVDualCTRMerge.ReconcileDualCTRs(stationRecord, vehicleRecord).MergedCTR["keyIdGeneration"], vehicleRecord["keyIdGeneration"]), Is.True);

        }

        #endregion


        #region (private) Sample(Timestamp, Value)

        private static JObject Sample(String Timestamp, String Value)
            => new () { ["timestamp"] = Timestamp, ["value"] = Value };

        #endregion

    }

}
