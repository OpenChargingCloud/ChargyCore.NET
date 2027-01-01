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

using System.Globalization;
using System.Text;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using Org.BouncyCastle.Crypto;

using cloud.charging.open.chargy.Formats.OCMF;

#endregion

namespace cloud.charging.open.chargy.tests.Formats
{

    /// <summary>
    /// The port of "OCMFAndMeterKeyBranchCoverage.tests.ts" of ChargyCore.TS, and of
    /// tests only ChargyCore.RS had: what an authorized key, a container key and a
    /// signed payload have to look like, and what is answered when they do not.
    /// </summary>
    [TestFixture]
    public class OCMFKeyAndPayloadTests : AChargyTests
    {

        #region Data

        private static readonly AsymmetricCipherKeyPair  keyPair  = OCMFTestSigner.NewKeyPair("secp256r1");
        private static readonly String                   spki     = OCMFTestSigner.PublicKeyHEX(keyPair);
        private static readonly DateTimeOffset           at       = ChargyLib.ParseUTC("2026-06-02T00:00:00Z");
        private static readonly DateTimeOffset           start    = ChargyLib.ParseUTC("2026-06-01T10:00:00Z");
        private static readonly DateTimeOffset           end      = ChargyLib.ParseUTC("2026-06-01T10:30:00Z");

        private static MeterKeyBinding Binding(MeterKeyAssociation Association = MeterKeyAssociation.CurrentSnapshot, params DateTimeOffset[] Times)

            => new (EVSEId:             "DE*TEST*E1",
                    ChargingStationId:  "DE*TEST*S1",
                    MeterId:            "meter",
                    MeterSerialNumber:  "MS-100",
                    Key:                new AuthorizedMeterKey("key", "test", "key", spki, [ "SubjectPublicKeyInfo", "DER", "hex" ], "ECDSA-secp256r1"),
                    Evidence:           new MeterKeyBindingEvidence(at, at.AddHours(1), Association, "network", "operator", "commit", 1, "root", "statement",
                                                                    MeasurementTimes: Times.Length == 0 ? null : Times));

        #endregion

        #region (private) Payload / Document / Parse

        private static JObject Reading(String Time = "2026-06-01T10:00:00,000+0000 S", String? Transaction = "B", Decimal Value = 10.5M)

            => new (new JProperty("TM", Time), new JProperty("TX", Transaction), new JProperty("RV", Value), new JProperty("RI", "1-b:1.8.0"),
                    new JProperty("RU", "kWh"), new JProperty("RT", "AC"), new JProperty("EF", ""), new JProperty("ST", "G"));

        /// <summary>A complete session of one meter and one EVSE.</summary>
        /// <param name="Change">What is different from it. A value of null removes the field.</param>
        private static String Payload(Action<JObject>? Change = null)
        {

            var payload = new JObject(
                              new JProperty("FV", "1.4"),            new JProperty("GI", "TestGW"),     new JProperty("GS", "GW-001"),
                              new JProperty("GV", "1.0"),            new JProperty("PG", "T1"),         new JProperty("MV", "TestVendor"),
                              new JProperty("MM", "TestModel"),      new JProperty("MS", "MS-100"),     new JProperty("MF", "2.0"),
                              new JProperty("IS", true),             new JProperty("IL", "VERIFIED"),   new JProperty("IF", new JArray("RFID_PLAIN")),
                              new JProperty("IT", "ISO14443"),       new JProperty("ID", "DEADBEEF"),   new JProperty("CT", "EVSEID"),
                              new JProperty("CI", "DE*TEST*E1"),
                              new JProperty("RD", new JArray(Reading(), Reading("2026-06-01T10:30:00,000+0000 S", "E", 25.5M)))
                          );

            Change?.Invoke(payload);
            return payload.ToString(Formatting.None);

        }

        private static String Document(Action<JObject>? Change = null, String? Signature = null)
        {
            var payload = Payload(Change);
            return $"OCMF|{payload}|" + (Signature ?? $"{{\"SA\":\"ECDSA-secp256r1-SHA256\",\"SD\":\"{OCMFTestSigner.Sign(keyPair, payload)}\"}}");
        }

        private static Object Parse(String Document, String? Key = null, String? Encoding = "hex", ContainerInfos? Infos = null)
            => new OCMFFormat(I18NDictionary.Default()).TryParse([ Document ], Key ?? spki, Encoding, Infos);

        private static ChargingSession Session(Action<JObject>? Change = null)
            => ((ChargeTransparencyRecord) Parse(Document(Change))).ChargingSessions.Single();

        private static VerificationResult? Status(Object Result)
            => ((ChargeTransparencyRecord) Result).ChargingSessions.Single().Measurements[0].Values[0].Result?.Status;

        private static OCMFDocument[] DocumentsOf(ChargingSession Session)
            => [ .. Session.Measurements.SelectMany(measurement => measurement.Values).OfType<OCMFMeasurementValue>().Select(value => value.Document).Distinct() ];

        private static MeterKeyVerificationStatus Check(ChargingSession Session, MeterKeyBinding? Binding = null)
            => MeterKeyVerification.VerifyOCMFSessionWithMeterKey(Session, Binding ?? OCMFKeyAndPayloadTests.Binding(), () => at).Status;

        #endregion


        #region What is needed to check a session with an authorized key

        [Test]
        public void TheOriginalDocumentsOfOneMeterAreRequired()
        {

            Assert.That(MeterKeyVerification.ReadOCMFSessionMaterial(Session()).MeterSerialNumber, Is.EqualTo("MS-100"));

            Assert.That(() => MeterKeyVerification.ReadOCMFSessionMaterial(new ChargingSession("empty")),
                        Throws.ArgumentException.With.Message.Contains("Exactly one meter"));

            var withoutRaw = Session();
            DocumentsOf(withoutRaw)[0].Raw = "";
            Assert.That(() => MeterKeyVerification.ReadOCMFSessionMaterial(withoutRaw),
                        Throws.ArgumentException.With.Message.Contains("Original OCMF documents are required"));

            var encoding = Session();
            DocumentsOf(encoding)[0].PublicKeyEncoding = "pem";
            Assert.That(() => MeterKeyVerification.ReadOCMFSessionMaterial(encoding),
                        Throws.ArgumentException.With.Message.Contains("hex/base64 SPKI"));

            var meters = new ChargingSession("two", EVSEId: "DE*TEST*E1", Measurements: [ .. Session().Measurements, .. Session(payload => payload["MS"] = "MS-200").Measurements ]);
            Assert.That(() => MeterKeyVerification.ReadOCMFSessionMaterial(meters),
                        Throws.ArgumentException.With.Message.Contains("Exactly one meter"));

        }

        [Test]
        public void TheSignedMeterAndEVSEHaveToBeTheAuthorizedOnes()
        {
            Assert.Multiple(() => {
                Assert.That(Check(Session()),                                                     Is.EqualTo(MeterKeyVerificationStatus.Verified));
                Assert.That(Check(Session(), Binding() with { MeterSerialNumber = "OTHER" }),     Is.EqualTo(MeterKeyVerificationStatus.IdentityConflict));
                Assert.That(Check(Session(), Binding() with { MeterSerialNumber = "" }),          Is.EqualTo(MeterKeyVerificationStatus.IdentityConflict));
                // The identification of a connector, even with the characters of the EVSE, names no EVSE.
                Assert.That(Check(new ChargingSession("s", EVSEId: "DE*TEST*E1", Measurements: Session(payload => payload["CT"] = "CBIDC").Measurements)),
                                                                                                  Is.EqualTo(MeterKeyVerificationStatus.IdentityConflict));
                Assert.That(Check(new ChargingSession("s", EVSEId: "DE*TEST*E1", Measurements: Session(payload => payload["CI"] = "DE*TEST*E2").Measurements)),
                                                                                                  Is.EqualTo(MeterKeyVerificationStatus.IdentityConflict));
            });
        }

        [Test]
        public void AKeyThatCannotBeReadIsUnsupported()
        {

            var compressed = "3039301306072a8648ce3d020106082a8648ce3d030107032200" +
                             (Convert.ToInt32(spki[^2..], 16) % 2 == 0 ? "02" : "03") + spki[54..118];

            Assert.Multiple(() => {

                foreach (var value in new[] { "not-valid-hex-ZZZ", "", compressed, spki[..^2] })
                    Assert.That(Check(Session(), Binding() with { Key = Binding().Key with { Value = value } }),
                                Is.EqualTo(MeterKeyVerificationStatus.Unsupported), $"authorized '{value}'");

                foreach (var value in new[] { "not-valid-hex-ZZZ", compressed })
                {
                    var session = Session();
                    DocumentsOf(session)[0].PublicKey = value;
                    Assert.That(Check(session), Is.EqualTo(MeterKeyVerificationStatus.Unsupported), $"container '{value}'");
                }

                var broken = Session();
                DocumentsOf(broken)[0].Raw = "OCMF|{broken-json}|{}";
                Assert.That(Check(broken), Is.EqualTo(MeterKeyVerificationStatus.Unsupported), "original document");

            });

        }

        [Test]
        public void TheSignatureHasToUseTheAlgorithmOfTheAuthorizedKey()
        {

            var pair     = OCMFTestSigner.NewKeyPair("secp384r1");
            var payload  = Payload();
            var session  = ((ChargeTransparencyRecord) Parse($"OCMF|{payload}|{{\"SA\":\"ECDSA-secp384r1-SHA384\",\"SD\":\"{OCMFTestSigner.Sign(pair, payload, "SHA384")}\"}}",
                                                             OCMFTestSigner.PublicKeyHEX(pair))).ChargingSessions.Single();

            // Without a container key the algorithm is all that tells them apart.
            foreach (var document in DocumentsOf(session))
                document.PublicKey = null;

            var result = MeterKeyVerification.VerifyOCMFSessionWithMeterKey(session, Binding(), () => at);
            Assert.That(result.Status,  Is.EqualTo(MeterKeyVerificationStatus.Unsupported));
            Assert.That(result.Detail,  Does.Contain("signature algorithm"));

        }

        [Test]
        public void AHistoricalBindingHasToCoverEachReading()
        {
            Assert.Multiple(() => {
                Assert.That(Check(Session(), Binding(MeterKeyAssociation.HistoricalAttestation, start, end)),  Is.EqualTo(MeterKeyVerificationStatus.Verified));
                Assert.That(Check(Session(), Binding(MeterKeyAssociation.HistoricalAttestation, start)),       Is.EqualTo(MeterKeyVerificationStatus.IdentityConflict));
                Assert.That(Check(Session(), Binding(MeterKeyAssociation.HistoricalAttestation)),              Is.EqualTo(MeterKeyVerificationStatus.IdentityConflict));
            });
        }

        /// <summary>The clock is read again when the check is done.</summary>
        [Test]
        public void EvidenceMayExpireDuringTheCheck()
        {

            var calls   = 0;
            var result  = MeterKeyVerification.VerifyOCMFSessionWithMeterKey(Session(), Binding(), () => calls++ == 0 ? at : at.AddHours(2));

            Assert.That(calls,                   Is.EqualTo(2));
            Assert.That(result.Status,           Is.EqualTo(MeterKeyVerificationStatus.EvidenceExpired));
            Assert.That(result.SignaturesValid,  Is.False);

        }

        [Test]
        public void TheReadingPhaseFollowsFromTheSignedTransactionFields()
        {

            static BoundOCMFResult Of(params JObject[] readings)
                => MeterKeyVerification.VerifyOCMFSessionWithMeterKey(Session(payload => payload["RD"] = new JArray(readings)), Binding(), () => at);

            var startOnly  = Of(Reading());
            var partial    = Of(Reading(Transaction: "C"));

            Assert.Multiple(() => {
                Assert.That(startOnly.Status,        Is.EqualTo(MeterKeyVerificationStatus.Verified));
                Assert.That(startOnly.ReadingPhase,  Is.EqualTo(OCMFReadingPhase.StartOnly));
                Assert.That(partial.  Status,        Is.EqualTo(MeterKeyVerificationStatus.Verified));
                Assert.That(partial.  ReadingPhase,  Is.EqualTo(OCMFReadingPhase.Partial));
            });

        }

        [Test]
        public void OneDocumentCannotSwitchItsKeyBetweenTwoReadings()
        {

            var first   = Binding(MeterKeyAssociation.HistoricalAttestation, start);
            var second  = Binding(MeterKeyAssociation.HistoricalAttestation, end);

            Assert.That(MeterKeyVerification.VerifyHistoricalOCMFSession(Session(), [ first, second ], () => at).Checks.Single().Status,
                        Is.EqualTo(MeterKeyVerificationStatus.Verified));

            Assert.That(() => MeterKeyVerification.VerifyHistoricalOCMFSession(Session(),
                                                                               [ first, second with { Key = second.Key with { CanonicalId = "other", Value = OCMFTestSigner.PublicKeyHEX(OCMFTestSigner.NewKeyPair("secp256r1")) } } ],
                                                                               () => at),
                        Throws.ArgumentException.With.Message.Contains("cannot silently switch meter keys"));

            // No binding, or two, for one reading.
            Assert.That(() => MeterKeyVerification.VerifyHistoricalOCMFSession(Session(), [ first ],                 () => at), Throws.ArgumentException);
            Assert.That(() => MeterKeyVerification.VerifyHistoricalOCMFSession(Session(), [ first, first, second ],  () => at), Throws.ArgumentException);

        }

        #endregion

        #region How a public key may be written

        private static String Base32(Byte[] Bytes, Boolean Padding = true)
        {

            const String alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

            var bits  = String.Concat(Bytes.Select(item => Convert.ToString(item, 2).PadLeft(8, '0')));
            var text  = String.Concat(bits.Chunk(5).Select(chunk => alphabet[Convert.ToInt32(new String(chunk).PadRight(5, '0'), 2)]));

            return Padding
                       ? text.PadRight((text.Length + 7) / 8 * 8, '=')
                       : text;

        }

        [Test]
        public void AKeyIsReadInEveryEncodingOfMeters()
        {

            var document  = Document();
            var bytes     = Convert.FromHexString(spki);

            Assert.Multiple(() => {

                foreach (var (name, key, encoding) in new (String, String, String?)[] {
                             ("hex",                     spki,                           "hex"),
                             ("HEX",                     spki.ToUpperInvariant(),        "HEX"),
                             ("base32",                  Base32(bytes),                  "base32"),
                             ("base64",                  Convert.ToBase64String(bytes),  "base64"),
                             ("hex, guessed",            spki,                           null),
                             ("base32, guessed",         Base32(bytes),                  null),
                             ("base64, guessed",         Convert.ToBase64String(bytes),  null)
                         })
                    Assert.That(Status(Parse(document, key, encoding)), Is.EqualTo(VerificationResult.ValidSignature), name);

                Assert.That(Status(Parse(document, "!!!not-a-valid-encoding!!!", null)), Is.EqualTo(VerificationResult.UnknownPublicKeyFormat));

            });

        }

        [Test]
        public void OneOfSeveralKeysIsEnough()
        {

            var format    = new OCMFFormat(I18NDictionary.Default());
            var foreign   = OCMFTestSigner.PublicKeyHEX(OCMFTestSigner.NewKeyPair("secp256r1"));
            var longer    = OCMFTestSigner.PublicKeyHEX(OCMFTestSigner.NewKeyPair("secp384r1"));

            Assert.That(Status(format.TryParse([ Document() ], [ longer, foreign, spki ], "hex", null)),  Is.EqualTo(VerificationResult.ValidSignature));
            Assert.That(Status(format.TryParse([ Document() ], [ longer, foreign ],       "hex", null)),  Is.Not.EqualTo(VerificationResult.ValidSignature));

        }

        /// <summary>An SPKI says itself what it is, and has to be what the signature algorithm needs.</summary>
        [Test]
        public void AKeyOfAnotherKindIsAnInvalidPublicKey()
        {

            var point = spki[^128..];

            Assert.Multiple(() => {

                foreach (var (name, key) in new[] {
                             ("Ed25519",            Convert.ToHexString(OCMFAlgorithmTests.Signer("EdDSA-Ed25519").Key)),
                             ("P-384",              OCMFTestSigner.PublicKeyHEX(OCMFTestSigner.NewKeyPair("secp384r1"))),
                             ("compressed",         "3039301306072a8648ce3d020106082a8648ce3d03010703220002" + point[..64]),
                             ("short coordinates",  "3057301306072a8648ce3d020106082a8648ce3d03010703400004" + point[..124])
                         })
                    Assert.That(Status(Parse(Document(), key)), Is.EqualTo(VerificationResult.InvalidPublicKey), name);

            });

        }

        [TestCase("{\"SA\":\"ECDSA-secp256r1-SHA256\",\"SE\":\"rot13\",\"SD\":\"3006020101020101\"}")]
        [TestCase("{\"SA\":\"ECDSA-brainpool384r1-SHA384\",\"SD\":\"3006020101020101\"}")]
        [TestCase("{\"SA\":\"RSA-PSS-2048\",\"SD\":\"3006020101020101\"}")]
        [TestCase("{\"SA\":1,\"SD\":\"3006020101020101\"}")]
        [TestCase("{\"SA\":\"ecdsa-secp256r1-sha256\",\"SD\":\"3006020101020101\"}")]
        public void AnUnknownSignatureFormatIsNamed(String Signature)
        {
            Assert.That(Status(Parse(Document(Signature: Signature))), Is.EqualTo(VerificationResult.UnknownSignatureFormat));
        }

        #endregion

        #region What a payload has to look like

        private static readonly Object[] InvalidPayloads = [

            new TestCaseData((Action<JObject>) (payload => payload["FV"] = "9.9")).                                             SetName("{m}(format version)"),
            new TestCaseData((Action<JObject>) (payload => payload["PG"] = "X1")).                                              SetName("{m}(pagination prefix)"),
            new TestCaseData((Action<JObject>) (payload => payload["PG"] = "Tabc")).                                            SetName("{m}(pagination counter)"),
            new TestCaseData((Action<JObject>) (payload => payload["PG"] = 1)).                                                 SetName("{m}(pagination as a number)"),
            new TestCaseData((Action<JObject>) (payload => payload["RD"] = new JArray())).                                      SetName("{m}(no readings)"),
            new TestCaseData((Action<JObject>) (payload => payload["RD"]![0]!["TM"] = "2026-06-01T10:00:00,000+0000")).         SetName("{m}(no synchronisation flag)"),
            new TestCaseData((Action<JObject>) (payload => payload["RD"]![0]!["TM"] = "bad-timestamp S")).                      SetName("{m}(timestamp)"),
            new TestCaseData((Action<JObject>) (payload => payload["RD"]![0]!["TM"] = "2026-06-01T10:00:00,000+0000 Z")).       SetName("{m}(synchronisation flag)"),
            new TestCaseData((Action<JObject>) (payload => payload["RD"]![0]!["TX"] = "Z")).                                    SetName("{m}(transaction)"),
            new TestCaseData((Action<JObject>) (payload => payload["RD"]![0]!["RU"] = "MW")).                                   SetName("{m}(unit)"),
            new TestCaseData((Action<JObject>) (payload => payload["RD"]![0]!["RT"] = "3P")).                                   SetName("{m}(current type)"),
            new TestCaseData((Action<JObject>) (payload => payload["RD"]![0]!["RV"] = "ten")).                                  SetName("{m}(value)"),
            new TestCaseData((Action<JObject>) (payload => ((JObject) payload["RD"]![0]!).Remove("RV"))).                       SetName("{m}(no value)"),
            new TestCaseData((Action<JObject>) (payload => ((JObject) payload["RD"]![0]!).Remove("ST"))).                       SetName("{m}(no status)")

        ];

        /// <summary>A valid signature does not make a payload readable that the standard does not allow.</summary>
        [TestCaseSource(nameof(InvalidPayloads))]
        public void AnInvalidPayloadIsRefused(Action<JObject> Change)
        {
            Assert.That(Parse(Document()),        Is.InstanceOf<ChargeTransparencyRecord>());
            Assert.That(Parse(Document(Change)),  Is.InstanceOf<SessionCryptoResult>().With.Property("Status").EqualTo(SessionVerificationResult.InvalidSessionFormat));
        }

        [TestCase("")]
        [TestCase("NOT_OCMF")]
        public void ATextWithoutADocumentIsRefused(String Text)
        {
            Assert.That(Parse(Text), Is.InstanceOf<SessionCryptoResult>());
            Assert.That(new OCMFFormat(I18NDictionary.Default()).TryParse([], spki, "hex", null), Is.InstanceOf<SessionCryptoResult>());
        }

        /// <summary>Every synchronisation flag, a fiscal counter, a cable and what the container knew about the charging station.</summary>
        [Test]
        public void ARichDocumentAndItsContainerAreReadCompletely()
        {

            var document = Document(payload => {
                               payload["PG"] = "F42";
                               payload["TT"] = "Custom Plain Tariff";
                               payload["CF"] = "CTRL-3.1";
                               payload["LC"] = new JObject(new JProperty("LN", "CableComp"), new JProperty("LI", 7), new JProperty("LR", 12.5), new JProperty("LU", "mOhm"));
                               payload["CT"] = "CBIDC";
                               payload["CI"] = "STATION-1 CONN-1";
                               payload["RD"] = new JArray(
                                                   Reading("2026-06-01T10:00:00,000+0000 U", "B",  1),
                                                   Reading("2026-06-01T10:10:00,000+0000 I", "C",  2),
                                                   Reading("2026-06-01T10:20:00,000+0000 R", "C",  3),
                                                   Reading("2026-06-01T10:30:00,000+0000 S", "E",  4)
                                               );
                               payload["RD"]![0]!["CL"] = 0.25;
                               payload["RD"]![0]!["EI"] = 2;
                           });

            var infos    = new ContainerInfos().
                               AddChargingStation(new ChargingStation("STATION-1", EVSEs: [ new EVSE("DE*TEST*E1") ])).
                               AddChargingStation(new ChargingStation("STATION-2")).
                               AddWarning(new Warning(I18NDictionary.Default().GetMultilanguageText("Test container warning"), SeverityLevel.Low));

            var record   = (ChargeTransparencyRecord) Parse(document, Infos: infos);
            var session  = record.ChargingSessions.Single();
            var values   = session.Measurements.Single().Values.Cast<OCMFMeasurementValue>().ToArray();

            Assert.Multiple(() => {
                Assert.That(record.Status,                                       Is.EqualTo(SessionVerificationResult.ValidSignature));
                Assert.That(record.Warnings,                                     Has.Count.EqualTo(1));
                Assert.That(values.Select(value => value.TimeSync),              Is.EqualTo(new[] { "U", "I", "R", "S" }));
                Assert.That(values.Select(value => value.TransactionType),       Is.All.EqualTo(OCMFTransactionType.Fiscal));
                Assert.That(values[0].CumulatedLoss,                             Is.EqualTo(0.25M));
                Assert.That(values[0].ErrorIndex,                                Is.EqualTo(2));
                Assert.That(JToken.Parse(session.ToJSON().ToString()).ToString(), Does.Contain("12.5"), "the resistance of the cable");
            });

        }

        /// <summary>A document without CT and CI says nothing about the station. What the container says is kept.</summary>
        [Test]
        public void TheStationOfTheContainerIsKeptWhenTheDocumentNamesNone()
        {

            var record = (ChargeTransparencyRecord) Parse(
                             Document(payload => { payload.Remove("CT"); payload.Remove("CI"); }),
                             Infos: new ContainerInfos().AddChargingStation(new ChargingStation("STATION-FALLBACK"))
                         );

            Assert.That(record.ChargingStations.Select(station => station.Id),           Is.EqualTo(new[] { "STATION-FALLBACK" }));
            Assert.That(record.ChargingSessions.Single().ChargingStationId,              Is.EqualTo("STATION-FALLBACK"));
            Assert.That(record.Status,                                                   Is.EqualTo(SessionVerificationResult.ValidSignature));

        }

        #endregion

        #region From the readings to the session

        [TestCase(VerificationResult.EnergyMeterNotFound,     SessionVerificationResult.EnergyMeterNotFound)]
        [TestCase(VerificationResult.UnknownSignatureFormat,  SessionVerificationResult.UnknownSignatureFormat)]
        [TestCase(VerificationResult.PublicKeyNotFound,       SessionVerificationResult.PublicKeyNotFound)]
        [TestCase(VerificationResult.UnknownPublicKeyFormat,  SessionVerificationResult.UnknownPublicKeyFormat)]
        [TestCase(VerificationResult.InvalidPublicKey,        SessionVerificationResult.InvalidPublicKey)]
        [TestCase(VerificationResult.InvalidSignature,        SessionVerificationResult.InvalidSignature)]
        [TestCase(VerificationResult.InvalidMeasurement,      SessionVerificationResult.InvalidMeasurement)]
        [TestCase(VerificationResult.ValidSignature,          SessionVerificationResult.ValidSignature)]
        [TestCase(VerificationResult.Unvalidated,             SessionVerificationResult.Unvalidated)]
        public void TheWorstReadingDecidesAboutTheSession(VerificationResult Reading, SessionVerificationResult Expected)
        {

            // The other reading is valid, and its place makes no difference.
            foreach (var index in new[] { 0, 1 })
            {

                var session  = Session();
                var values   = session.Measurements.Single().Values;
                Assert.That(values, Has.Count.EqualTo(2));

                values[index].Result = new CryptoResult(Reading);

                Assert.That(new OCMFCrypt01(I18NDictionary.Default()).VerifyChargingSession(session).Status, Is.EqualTo(Expected), $"reading {index}");

            }

        }

        [Test]
        public void ASessionNeedsTwoReadings()
        {

            var verifier = new OCMFCrypt01(I18NDictionary.Default());

            Assert.That(verifier.VerifyChargingSession(new ChargingSession("empty")).Status,
                        Is.EqualTo(SessionVerificationResult.Unvalidated));

            Assert.That(verifier.VerifyChargingSession(Session(payload => payload["RD"] = new JArray(Reading()))).Status,
                        Is.EqualTo(SessionVerificationResult.AtLeastTwoMeasurementsRequired));

        }

        /// <summary>The ZIP archive of a vendor with the document and its key, from the file to the verdict.</summary>
        [Test]
        public async Task ADocumentWithinAZIPArchiveIsVerified()
        {

            var record = (ChargeTransparencyRecord) await VerifyFixtures([ "OCMF/OCMF-Testdata-01.zip" ]);

            Assert.That(record.ChargingSessions.Single().Measurements.Single().Values.Select(value => value.Result?.Status),
                        Is.All.EqualTo(VerificationResult.ValidSignature));

        }

        #endregion

    }

}
