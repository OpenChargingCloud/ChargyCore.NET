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

using System.Text;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.Formats.ChargePoint;

#endregion

namespace cloud.charging.open.chargy.tests.Formats
{

    /// <summary>
    /// Tests for the ChargePoint format, against the golden reports shared with
    /// ChargyCore.TS.
    /// </summary>
    [TestFixture]
    public class ChargePointTests : AChargyTests
    {

        #region Data

        private const String Payload = "ChargePoint/Testdata-2020-02/0024b1000002e300_2_123017065_payload.tar.bz2";

        #endregion


        #region WithoutAPublicKeyNothingCanBeConcluded()

        /// <summary>
        /// The signed record on its own.
        ///
        /// ChargePoint signs the whole document rather than the individual
        /// readings, and without the operator's key there is nothing to check that
        /// signature against — so the readings are shown, and the session is
        /// honestly reported as having no key rather than as invalid.
        /// </summary>
        [Test]
        public Task WithoutAPublicKeyNothingCanBeConcluded()

            => ExpectReport(
                   Payload,
                   "ChargePoint/Testdata-2020-02/0024b1000002e300_2_123017065_payload.expected.txt"
               );

        #endregion

        #region WithAPublicKeyTheSessionVerifies(KeyFixture)

        /// <summary>
        /// The same record together with the operator's public key, which arrives
        /// in three shapes: a PEM file, a Chargy public key file, and a minimal one
        /// carrying nothing but the key and who it belongs to.
        ///
        /// All three have to reach the same report. How a key was filed is not
        /// evidence about anything.
        /// </summary>
        /// <param name="KeyFixture">A fixture path relative to "TestData".</param>
        [TestCase("ChargePoint/Testdata-2020-02/0024b1000002e300_2.pem")]
        [TestCase("ChargePoint/Testdata-2020-02/0024b1000002e300_2-publicKey.chargy")]
        [TestCase("ChargePoint/Testdata-2020-02/0024b1000002e300_2-publicKey_minimal.chargy")]
        public Task WithAPublicKeyTheSessionVerifies(String KeyFixture)

            => ExpectReport(
                   [ Payload, KeyFixture ],
                   "ChargePoint/Testdata-2020-02/0024b1000002e300_2_123017065_payload-withPublicKey.expected.txt"
               );

        #endregion

        #region RecordAndKeyShippedTogether(Fixture)

        /// <summary>
        /// The record and its key packed into one download, as a ".chargy" file and
        /// as a ZIP archive.
        /// </summary>
        /// <param name="Fixture">A fixture path relative to "TestData".</param>
        [TestCase("ChargePoint/Testdata-2020-02/0024b1000002e300_2.chargy")]
        [TestCase("ChargePoint/Testdata-2020-02/0024b1000002e300_2_123017065_withPublicKey.zip")]
        public Task RecordAndKeyShippedTogether(String Fixture)

            => ExpectReport(
                   Fixture,
                   "ChargePoint/Testdata-2020-02/0024b1000002e300_2_123017065_payload-withPublicKey.expected.txt"
               );

        #endregion


        #region TheInvoiceFormatVerifies(Curve, KeyFixture, Tariff)

        /// <summary>
        /// The older ChargePoint shape, which is an invoice with the session record
        /// buried in its "additional_info".
        ///
        /// Neither implementation has a golden file for any of these, so nothing
        /// held that half of the format up until now — and it is the half that
        /// carries the tariffs, the parking periods and a charging session whose
        /// span has to be worked out from the line items rather than read off a
        /// field. Six tariff shapes, on both curves the format uses.
        /// </summary>
        /// <param name="Curve">The directory of the curve the records are signed on.</param>
        /// <param name="KeyFixture">The public key belonging to those records.</param>
        /// <param name="Tariff">The tariff variant of one record.</param>
        /// <param name="HasParking">
        /// Whether this variant records a parking period. The ones billed purely by
        /// time or by energy do not, which is why it is stated per case rather than
        /// assumed: a test that expected parking everywhere would have to be
        /// weakened to pass, and would then stop checking anything.
        /// </param>
        [TestCase("Testdata-secp224k1", "0024b10000027b29_1.pem",           "FLAT_SESSION",          true)]
        [TestCase("Testdata-secp224k1", "0024b10000027b29_1.pem",           "Per_Min",               false)]
        [TestCase("Testdata-secp224k1", "0024b10000027b29_1.pem",           "_Per_KWh",              false)]
        [TestCase("Testdata-secp224k1", "0024b10000027b29_1.pem",           "Min_Variation_",        true)]
        [TestCase("Testdata-secp224k1", "0024b10000027b29_1.pem",           "_TOU_",                 false)]
        [TestCase("Testdata-secp224k1", "0024b10000027b29_1.pem",           "Parking_Tap_ToCharge",  true)]
        [TestCase("Testdata-secp256r1", "0024b10000027b29_1-publicKey.pem", "FLAT_SESSION",          true)]
        [TestCase("Testdata-secp256r1", "0024b10000027b29_1-publicKey.pem", "Per_Min",               false)]
        [TestCase("Testdata-secp256r1", "0024b10000027b29_1-publicKey.pem", "_Per_KWh",              false)]
        [TestCase("Testdata-secp256r1", "0024b10000027b29_1-publicKey.pem", "Min_Variation_",        true)]
        [TestCase("Testdata-secp256r1", "0024b10000027b29_1-publicKey.pem", "_TOU_",                 false)]
        [TestCase("Testdata-secp256r1", "0024b10000027b29_1-publicKey.pem", "Parking_Tap_ToCharge",  true)]
        public async Task TheInvoiceFormatVerifies(String   Curve,
                                                   String   KeyFixture,
                                                   String   Tariff,
                                                   Boolean  HasParking)
        {

            var directory  = $"ChargePoint/{Curve}/1/compressed";

            var result     = await VerifyFixtures([
                                       $"{directory}/{TariffFixtures[Tariff]}",
                                       $"{directory}/{KeyFixture}"
                                   ]);

            Assert.That(result, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(result));

            var record           = (ChargeTransparencyRecord) result;
            var chargingSession  = record.ChargingSessions[0];

            Assert.Multiple(() => {

                Assert.That(chargingSession.VerificationResult?.Status,
                            Is.EqualTo(SessionVerificationResult.ValidSignature),
                            VerificationReport.Format(result));

                // The readings are not signed individually, and are labelled by
                // where they sit in the session rather than by their authenticity.
                Assert.That(chargingSession.Measurements[0].Values.Select(value => value.Result?.Status),
                            Is.EqualTo(new[] {
                                VerificationResult.StartValue,
                                VerificationResult.StopValue
                            }));

                // The invoice-only parts have to have been read too, otherwise this
                // would only be testing the signature path a second time.
                Assert.That(chargingSession.Parking.Count > 0,                              Is.EqualTo(HasParking));
                Assert.That(record.ChargingStationOperators[0].ChargingTariffs,             Is.Not.Empty);
                Assert.That(record.ChargingStationOperators[0].ChargingTariffs[0].Currency, Is.Not.Null);

                // The session's span is worked out from the line items, not read
                // off a field of its own.
                Assert.That(chargingSession.Begin,                                          Is.Not.Null.And.Not.Empty);
                Assert.That(chargingSession.End,                                            Is.Not.Null.And.Not.Empty);

            });

        }

        /// <summary>
        /// The archive each tariff variant was filed under.
        /// </summary>
        private static readonly Dictionary<String, String> TariffFixtures = new () {
            [ "FLAT_SESSION"          ] = "0024b10000027b29_1_121708795_payload.FLAT_SESSION.tar.bz2",
            [ "Per_Min"               ] = "0024b10000027b29_1_121708845_payload.Per_Min.tar.bz2",
            [ "_Per_KWh"              ] = "0024b10000027b29_1_121709375_payload._Per_KWh.tar.bz2",
            [ "Min_Variation_"        ] = "0024b10000027b29_1_121709405_payload_Min_Variation_.tar.bz2",
            [ "_TOU_"                 ] = "0024b10000027b29_1_121709415_payload._TOU_.tar.bz2",
            [ "Parking_Tap_ToCharge"  ] = "0024b10000027b29_1_121709465_payload_Parking_Tap_ToCharge.tar.bz2"
        };

        #endregion


        #region Different keys for the same EVSE

        private const String KeyFile    = "ChargePoint/Testdata-2020-02/0024b1000002e300_2.pem";
        private const String KeyRecord  = "ChargePoint/Testdata-2020-02/0024b1000002e300_2-publicKey_minimal.chargy";

        /// <summary>The name the test files of this session give its EVSE.</summary>
        private const String EVSEName   = "0024b1000002e300_2";

        private static FileInfo File(String Name, String Fixture)
            => new (Name, ReadBinaryFixture(Fixture), MIMETypeOf(Name));

        private static FileInfo File(String Name, JObject JSON)
            => new (Name, Encoding.UTF8.GetBytes(JSON.ToString(Formatting.None)), MIMETypeOf(Name));

        /// <summary>A public key file, changed by the caller, of the right key or of another one on the same curve.</summary>
        private static FileInfo Key(String Name, Action<JObject>? Change = null, Boolean Foreign = false)
        {

            var key = ChargyLib.ParseJSON(ReadTextFixture(KeyRecord));

            if (Foreign)
                key["value"] = foreignKey;

            Change?.Invoke(key);

            return File(Name, key);

        }

        private static readonly String foreignKey = OCMFTestSigner.PublicKeyHEX(OCMFTestSigner.NewKeyPair("secp224k1"))[^114..];

        private static async Task<ChargingSession> Session(params FileInfo[] Files)
            => ((ChargeTransparencyRecord) await Verify(Files)).ChargingSessions.Single();

        /// <summary>
        /// Of two key files for one EVSE the fitting one is taken. They are only tried,
        /// so they do not contradict each other (src/chargePoint.ts).
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public async Task OfTwoKeyFilesForOneEVSETheFittingOneIsTaken(Boolean ForeignFirst)
        {

            var right     = File(EVSEName + ".pem", KeyFile);
            var foreign   = Key ("other.chargy", Foreign: true);
            var session   = await Session(ForeignFirst
                                              ? [ File("payload.tar.bz2", Payload), foreign, right ]
                                              : [ File("payload.tar.bz2", Payload), right, foreign ]);

            Assert.Multiple(() => {
                Assert.That(session.VerificationResult?.Status,   Is.EqualTo(SessionVerificationResult.ValidSignature));
                Assert.That(session.VerificationResult?.Errors,   Is.Empty);
                Assert.That(session.PublicKey?.Value,             Is.Not.Null.And.Not.EqualTo(foreignKey));
            });

        }

        /// <summary>A subject that names an EVSE decides, otherwise the "@id" of the key does.</summary>
        [Test]
        public async Task KeysNamedByTheirIdContradictEachOtherAsWell()
        {

            static void OnlyTheId(JObject key)
            {
                key.Remove("subject");
                key["@id"] = EVSEName;
            }

            var single    = await Session(File("payload.tar.bz2", Payload), Key("a.chargy", OnlyTheId));
            var record    = ((ChargeTransparencyRecord) await Verify([ File("payload.tar.bz2", Payload), Key("a.chargy", OnlyTheId) ])).ToJSON();

            ((JArray) record["publicKeys"]!).Add(ChargyLib.ParseJSON(Key("b.chargy", OnlyTheId, Foreign: true).AsText()));

            var conflict  = await Session(File("ctr.json", record));

            Assert.That(single.  VerificationResult?.Status,  Is.EqualTo(SessionVerificationResult.ValidSignature));
            Assert.That(conflict.VerificationResult?.Status,  Is.EqualTo(SessionVerificationResult.InvalidPublicKey));

        }

        /// <summary>The same key twice, however its digits are written, contradicts nothing. Neither does the key of another EVSE.</summary>
        [Test]
        public async Task TheSameKeyTwiceAndTheKeyOfAnotherEVSEAreNoConflict()
        {

            var right = File(EVSEName + ".pem", KeyFile);

            foreach (var other in new[] {
                                      Key("same.chargy"),
                                      Key("upper.chargy",   key => key["value"]   = key["value"]!.Value<String>()!.ToUpperInvariant()),
                                      Key("another.chargy", key => key["subject"] = new JObject(new JProperty("EVSEId", "other")), Foreign: true),
                                      // The subject decides, not the "@id" beside it.
                                      Key("another.chargy", key => { key["subject"] = new JObject(new JProperty("EVSEId", "other")); key["@id"] = EVSEName; }, Foreign: true)
                                  })
            {
                var session = await Session(File("payload.tar.bz2", Payload), right, other);
                Assert.That(session.VerificationResult?.Status,  Is.EqualTo(SessionVerificationResult.ValidSignature), other.AsText());
                Assert.That(session.VerificationResult?.Errors,  Is.Empty);
            }

        }

        /// <summary>A record written out and read again is refused as well when it lists two keys.</summary>
        [Test]
        public async Task TwoDifferentKeysWithinTheRecordAreRefused()
        {

            var record    = ((ChargeTransparencyRecord) await Verify([ File("payload.tar.bz2", Payload), File(EVSEName + ".pem", KeyFile) ])).ToJSON();
            var exported  = await Session(File("ctr.json", record));

            ((JArray) record["publicKeys"]!).Add(ChargyLib.ParseJSON(Key("other.chargy", Foreign: true).AsText()));

            var conflict  = await Session(File("ctr.json", record));
            var twice     = await Session(File("ctr.json", ((ChargeTransparencyRecord) await Verify([ File("ctr.json", record) ])).ToJSON()));

            Assert.That(exported.VerificationResult?.Status,  Is.EqualTo(SessionVerificationResult.ValidSignature));
            Assert.That(twice.   VerificationResult?.Status,  Is.EqualTo(SessionVerificationResult.InvalidPublicKey));

            Assert.Multiple(() => {
                Assert.That(conflict.VerificationResult?.Status,                                     Is.EqualTo(SessionVerificationResult.InvalidPublicKey));
                Assert.That(conflict.VerificationResult?.Errors.Select(error => error.Code),         Is.EqualTo(new[] { "AMBIGUOUS_EXTERNAL_KEY" }));
                Assert.That(conflict.VerificationResult?.Errors[0].Level,                            Is.EqualTo(SeverityLevel.High));
                Assert.That(conflict.VerificationResult?.Errors[0].Message.ToString(),               Does.Contain("Conflicting ChargePoint keys"));
                Assert.That(conflict.Dimensions?.Signature,                                          Is.EqualTo("not-evaluated"));
                Assert.That(conflict.Dimensions?.PublicKey,                                          Is.EqualTo("invalid"));
            });

        }

        #endregion

        #region Signed texts of other curves and encodings

        /// <summary>
        /// The session of the 2020-02 test files, signed again with a key of this test.
        /// </summary>
        private static async Task<JObject> Resigned(String Curve, String HashName, Func<String, String>? Change = null, Encoding? StoredAs = null)
        {

            var record   = ((ChargeTransparencyRecord) await Verify([ File("payload.tar.bz2", Payload), File(EVSEName + ".pem", KeyFile) ])).ToJSON();
            var session  = (JObject) record["chargingSessions"]![0]!;
            var text     = Encoding.UTF8.GetString(Convert.FromBase64String((String) session["original"]!));
            var changed  = Change?.Invoke(text) ?? text;
            var signed   = Encoding.UTF8.GetBytes(changed);

            using var key = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.CreateFromFriendlyName(Curve));
            var signature = key.SignData(signed, new System.Security.Cryptography.HashAlgorithmName(HashName));
            var point     = key.ExportParameters(false).Q;

            session["original"]                  = Convert.ToBase64String((StoredAs ?? Encoding.UTF8).GetBytes(changed));
            session["signature"]                 = new JObject(new JProperty("r", Convert.ToHexStringLower(signature[..(signature.Length / 2)])),
                                                               new JProperty("s", Convert.ToHexStringLower(signature[(signature.Length / 2)..])));
            record["publicKeys"]![0]!["algorithm"] = Curve.Replace("nistP", "secp") + "r1";
            record["publicKeys"]![0]!["value"]     = "04" + Convert.ToHexStringLower(point.X!) + Convert.ToHexStringLower(point.Y!);

            return record;

        }

        /// <summary>The larger curves are used with the digest of their size (tests/CoreBranchCoverage.tests.ts:485).</summary>
        [TestCase("nistP256",  "SHA256",  SessionVerificationResult.ValidSignature)]
        [TestCase("nistP384",  "SHA384",  SessionVerificationResult.ValidSignature)]
        [TestCase("nistP521",  "SHA512",  SessionVerificationResult.ValidSignature)]
        [TestCase("nistP384",  "SHA256",  SessionVerificationResult.InvalidSignature)]
        [TestCase("nistP521",  "SHA256",  SessionVerificationResult.InvalidSignature)]
        public async Task EveryCurveIsUsedWithItsOwnDigest(String Curve, String HashName, SessionVerificationResult Expected)
            => Assert.That((await Session(File("ctr.json", await Resigned(Curve, HashName)))).VerificationResult?.Status, Is.EqualTo(Expected));

        /// <summary>The signature covers UTF-8. ChargyCore.TS up to 0.27.0 stored the same text as Latin-1 (tests/ChargePoint.tests.ts).</summary>
        [TestCase("utf-8")]
        [TestCase("latin1")]
        public async Task ASignedTextWithUmlautsIsVerifiedInEitherStoredEncoding(String EncodingName)
        {
            var record = await Resigned("nistP256", "SHA256", text => "{ \"description\": \"Stadtwerke Köln\"," + text[(text.IndexOf('{') + 1)..], Encoding.GetEncoding(EncodingName));
            Assert.That((await Session(File("ctr.json", record))).VerificationResult?.Status, Is.EqualTo(SessionVerificationResult.ValidSignature));
        }

        /// <summary>Base64 may be wrapped and unpadded, but nothing else. The same rule as in ChargyCore.TS and ChargyCore.RS.</summary>
        [Test]
        public void TheSignedTextIsReadFromCorrectBase64Only()
        {
            foreach (var correct in new[] { "S8O2bG4=", "S8O2bG4", "S8O2\r\n bG4=" })
                Assert.That(ChargePointCrypt01.SignedText(correct), Is.EqualTo("Köln"), correct);
            Assert.That(ChargePointCrypt01.SignedText("S/Zsbg=="),  Is.EqualTo("Köln"), "Latin-1");
            Assert.That(ChargePointCrypt01.SignedText("77u/e30="),  Is.EqualTo("\uFEFF{}"));
            foreach (var damaged in new[] { "S8O2bG4==", "S8O2bG5=", "*S8O2bG4=", "S8O2bG4=S8O2", "S8O2b", "S_Zsbg==" })
                Assert.Throws<FormatException>(() => ChargePointCrypt01.SignedText(damaged), damaged);
        }

        private static async Task<Object> Imported(Byte[] Signed)
        {
            using var key = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
            var point     = key.ExportParameters(false).Q;
            return await Verify([
                       ImportIsolationTests.TarGz("payload.tar.gz",
                           new FileInfo("secrrct",      Signed),
                           new FileInfo("secrrct.sign", key.SignData(Signed, System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.DSASignatureFormat.Rfc3279DerSequence))),
                       Key("key.chargy", json => {
                           json["algorithm"] = "secp256r1";
                           json["value"]     = "04" + Convert.ToHexStringLower(point.X!) + Convert.ToHexStringLower(point.Y!);
                       })
                   ]);
        }

        private static async Task<String> StationText(String Name)
        {
            var session = (await Session(File("payload.tar.bz2", Payload))).Original!;
            return ChargePointCrypt01.SignedText(session).Replace("{ ", "{").Insert(1, $" \"company_name\": \"{Name}\",");
        }

        [TestCase("Stadtwerke Köln",  false)]
        [TestCase("Łódź €",           false)]
        [TestCase("\U0001f50c",       false)]
        [TestCase("with a BOM",       true)]
        public async Task TheFilesOfTheStationAreImportedAsTheyWereSigned(String Name, Boolean ByteOrderMark)
        {
            var signed  = Encoding.UTF8.GetBytes((ByteOrderMark ? "\uFEFF" : "") + await StationText(Name));
            var session = ((ChargeTransparencyRecord) await Imported(signed)).ChargingSessions.Single();
            Assert.That(session.VerificationResult?.Status,                  Is.EqualTo(SessionVerificationResult.ValidSignature));
            Assert.That(Convert.FromBase64String(session.Original!),         Is.EqualTo(signed));
        }

        [Test]
        public async Task FilesOfTheStationThatAreNotUTF8AreRefused()
        {
            var result = await Imported(Encoding.Latin1.GetBytes(await StationText("Stadtwerke Köln")));
            Assert.That((result as ChargeTransparencyRecord)?.ChargingSessions ?? [], Is.Empty);
        }

        [TestCase("damaged")]
        [TestCase("changed")]
        public async Task AnotherSignedTextIsNotValid(String Change)
        {
            var record    = await Resigned("nistP256", "SHA256");
            var session   = record["chargingSessions"]![0]!;
            var original  = (String) session["original"]!;
            var text      = Encoding.UTF8.GetString(Convert.FromBase64String(original));
            Assert.That(text, Does.Contain("86.6"));
            session["original"] = Change == "damaged" ? "*" + original : Convert.ToBase64String(Encoding.UTF8.GetBytes(text.Replace("86.6", "87.6")));
            Assert.That((await Session(File("ctr.json", record))).VerificationResult?.Status, Is.EqualTo(SessionVerificationResult.InvalidSignature));
        }

        /// <summary>An invoice may list parking and no energy at all. The period of the session is then the one of the parking.</summary>
        [Test]
        public async Task AnInvoiceOfParkingOnlyHasThePeriodOfTheParking()
        {
            var session = await Session(File("invoice.json", ChargyLib.ParseJSON("""
                          {
                              "company_name": "", "display_unit": 0, "minMaxAdj": [], "subtotal": 0, "totalAmount": 0,
                              "additional_info": { "station_mac": "00:11", "outlet": 2, "session_id": 3, "meter_startreading": 1.5 },
                              "parking": [ { "seq_num": 1, "start_time_utc": 10, "end_time_utc": 20, "overstay": 1 }, { "seq_num": "SUBTOTAL" } ]
                          }
                          """)));
            Assert.Multiple(() => {
                Assert.That(session.Id,                             Is.EqualTo("00:11-2-3"));
                Assert.That(session.Begin,                          Is.EqualTo("1970-01-01T00:00:10Z"));
                Assert.That(session.End,                            Is.EqualTo("1970-01-01T00:00:20Z"));
                Assert.That(session.Parking,                        Has.Count.EqualTo(1));
                Assert.That(session.VerificationResult?.Status,     Is.Not.EqualTo(SessionVerificationResult.ValidSignature));
            });
        }

        #endregion

    }

}
