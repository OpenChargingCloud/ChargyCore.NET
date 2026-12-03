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

using System.IO.Compression;
using System.Text;

using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.Crypto;
using cloud.charging.open.chargy.Formats.Alfen;
using cloud.charging.open.chargy.Formats.BSM;
using cloud.charging.open.chargy.Formats.EMH;
using cloud.charging.open.chargy.Formats.GDF;
using cloud.charging.open.chargy.Formats.Mennekes;
using cloud.charging.open.chargy.Formats.OCMF;
using cloud.charging.open.chargy.IO;
using cloud.charging.open.chargy.tests.Formats;

using FileInfo = cloud.charging.open.chargy.FileInfo;

#endregion

namespace cloud.charging.open.chargy.tests
{

    /// <summary>
    /// The security hardening of ChargyCore.TS 0.19.0 (SecurityHardening.tests.ts
    /// as of 0946b61), as far as it maps to this port.
    ///
    /// Left out are the tests of the DOM-free detail models, which have no
    /// counterpart here: this port never produced HTML, and the verification
    /// trace is tested on its own.
    /// </summary>
    [TestFixture]
    public class SecurityHardeningTests : AChargyTests
    {

        #region Data

        private static readonly I18NDictionary i18n = I18NDictionary.Default();

        #endregion


        #region (private) Verifiers whose readings always verify

        // Stubbed so that the second measurement of a session verifies cleanly:
        // what is tested is how the session status is folded, not the signatures.
        private sealed class AlwaysValidAlfen   () : AlfenCrypt01   (i18n) { public override CryptoResult VerifyMeasurement(MeasurementValue Value) => Value.Result = new CryptoResult(VerificationResult.ValidSignature); }
        private sealed class AlwaysValidBSM     () : BSMCrypt01     (i18n) { public override CryptoResult VerifyMeasurement(MeasurementValue Value) => Value.Result = new CryptoResult(VerificationResult.ValidSignature); }
        private sealed class AlwaysValidEMH     () : EMHCrypt01     (i18n) { public override CryptoResult VerifyMeasurement(MeasurementValue Value) => Value.Result = new CryptoResult(VerificationResult.ValidSignature); }
        private sealed class AlwaysValidGDF     () : GDFCrypt01     (i18n) { public override CryptoResult VerifyMeasurement(MeasurementValue Value) => Value.Result = new CryptoResult(VerificationResult.ValidSignature); }
        private sealed class AlwaysValidMennekes() : MennekesCrypt01(i18n) { public override CryptoResult VerifyMeasurement(MeasurementValue Value) => Value.Result = new CryptoResult(VerificationResult.ValidSignature); }

        #endregion

        #region (private, static) Readings(...) / P256SPKI(...)

        private static Measurement EnergyMeasurement(params (String Timestamp, Decimal Value, VerificationResult? Status)[] Readings)

            => new (
                   "M1",
                   "ENERGY_TOTAL",
                   "1-0:1.8.0",
                   0,
                   Readings.Select(reading => new MeasurementValue(reading.Timestamp, reading.Value) {
                                                  Result = reading.Status is VerificationResult status
                                                               ? new CryptoResult(status)
                                                               : null
                                              }),
                   Unit: "kWh"
               );

        /// <summary>
        /// A SubjectPublicKeyInfo of the given uncompressed point, naming the given
        /// curve object identifier — so that a key can be made to claim a curve
        /// its point does not belong to.
        /// </summary>
        private static String P256SPKI(Byte[] UncompressedPoint, Byte[] CurveOID)
        {

            Byte[] ecPublicKeyOID = [ 0x06, 0x07, 0x2a, 0x86, 0x48, 0xce, 0x3d, 0x02, 0x01 ];
            Byte[] algorithm      = [ 0x30, (Byte) (ecPublicKeyOID.Length + CurveOID.Length), .. ecPublicKeyOID, .. CurveOID ];
            Byte[] bitString      = [ 0x03, (Byte) (UncompressedPoint.Length + 1), 0x00, .. UncompressedPoint ];

            return Convert.ToHexStringLower([ 0x30, (Byte) (algorithm.Length + bitString.Length), .. algorithm, .. bitString ]);

        }

        #endregion


        #region OCMF_does_not_let_a_later_valid_measurement_hide_an_earlier_invalid_one()

        [Test]
        public void OCMF_does_not_let_a_later_valid_measurement_hide_an_earlier_invalid_one()
        {

            var session = new ChargingSession(
                              "S-1",
                              [ OCMFFormat.SessionContext ],
                              Measurements: [
                                  EnergyMeasurement(("2026-01-01T10:00:00Z", 1, VerificationResult.InvalidSignature),
                                                    ("2026-01-01T11:00:00Z", 2, VerificationResult.ValidSignature)),
                                  EnergyMeasurement(("2026-01-01T10:00:00Z", 1, VerificationResult.ValidSignature),
                                                    ("2026-01-01T11:00:00Z", 2, VerificationResult.ValidSignature))
                              ]
                          );

            Assert.That(new OCMFCrypt01(i18n).VerifyChargingSession(session).Status,
                        Is.EqualTo(SessionVerificationResult.InvalidSignature));

        }

        #endregion

        #region Every_verifier_keeps_a_failure_when_a_second_measurement_succeeds()

        [Test]
        public void Every_verifier_keeps_a_failure_when_a_second_measurement_succeeds()
        {

            ACrypt[] verifiers = [
                new AlwaysValidAlfen(),
                new AlwaysValidBSM(),
                new AlwaysValidEMH(),
                new AlwaysValidGDF(),
                new AlwaysValidMennekes()
            ];

            Assert.Multiple(() => {

                foreach (var verifier in verifiers)
                {

                    var session = new ChargingSession(
                                      "S-multi",
                                      [ "test" ],
                                      Measurements: [
                                          EnergyMeasurement(("2026-01-01T10:00:00Z", 1, null)),
                                          EnergyMeasurement(("2026-01-01T10:00:00Z", 1, null),
                                                            ("2026-01-01T11:00:00Z", 2, null))
                                      ]
                                  );

                    Assert.That(verifier.VerifyChargingSession(session).Status,
                                Is.EqualTo(SessionVerificationResult.AtLeastTwoMeasurementsRequired),
                                verifier.GetType().BaseType?.Name);

                }

            });

        }

        #endregion


        #region OCMF_braces_and_escaped_quotes_inside_JSON_strings_still_verify()

        /// <summary>
        /// A "{" or "}" inside a JSON string used to count for the brace depth, so
        /// the scanner ended the payload in the middle of the identification of
        /// the charging station, and a perfectly genuine document failed.
        /// </summary>
        [Test]
        public void OCMF_braces_and_escaped_quotes_inside_JSON_strings_still_verify()
        {

            const String payload = "{\"FV\":\"1.1\",\"GI\":\"Vendor {A} \\\"quoted\\\" } | B\",\"GS\":\"GS-1\",\"GV\":\"1.0\",\"PG\":\"T1\"," +
                                   "\"MS\":\"METER-BRACE-1\",\"IS\":true,\"IL\":\"TRUSTED\",\"IT\":\"ISO14443\",\"ID\":\"ABCD1234\",\"TT\":\"Tariff {special} } text\"," +
                                   "\"RD\":[{\"TM\":\"2026-01-01T10:00:00,000+0100 S\",\"TX\":\"B\",\"RV\":1,\"RI\":\"1-b:1.8.0\",\"RU\":\"kWh\",\"ST\":\"G\"}," +
                                          "{\"TM\":\"2026-01-01T10:30:00,000+0100 S\",\"TX\":\"E\",\"RV\":11.5,\"RI\":\"1-b:1.8.0\",\"RU\":\"kWh\",\"ST\":\"G\"}]}";

            var (publicKey, signature) = OCMFTestSigner.Sign("secp256r1", payload);

            var result = new OCMFFormat(i18n).TryParse(
                             [ $"OCMF|{payload}|{{\"SA\":\"ECDSA-secp256r1-SHA256\",\"SD\":\"{signature.ToUpperInvariant()}\"}}" ],
                             publicKey,
                             "hex",
                             null
                         );

            Assert.That(result, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(result));

            var values = ((ChargeTransparencyRecord) result).ChargingSessions[0].Measurements[0].Values;

            Assert.Multiple(() => {
                Assert.That(values,                                         Has.Count.EqualTo(2));
                Assert.That(values.Select(value => value.Result?.Status),  Is.All.EqualTo(VerificationResult.ValidSignature));
            });

        }

        #endregion

        #region OCMF_rejects_a_key_whose_SPKI_names_another_curve_than_the_algorithm()

        [Test]
        public void OCMF_rejects_a_key_whose_SPKI_names_another_curve_than_the_algorithm()
        {

            const String payload = "{\"FV\":\"1.0\",\"GI\":\"TestVendor\",\"GS\":\"GS-OID-1\",\"GV\":\"1.0\",\"PG\":\"T1\",\"MS\":\"METER-OID-1\",\"IS\":true," +
                                   "\"IL\":\"TRUSTED\",\"IT\":\"ISO14443\",\"ID\":\"ABCD1234\"," +
                                   "\"RD\":[{\"TM\":\"2026-01-01T10:00:00,000+0100 S\",\"TX\":\"B\",\"RV\":1,\"RI\":\"1-b:1.8.0\",\"RU\":\"kWh\",\"ST\":\"G\"}," +
                                          "{\"TM\":\"2026-01-01T10:30:00,000+0100 S\",\"TX\":\"E\",\"RV\":2,\"RI\":\"1-b:1.8.0\",\"RU\":\"kWh\",\"ST\":\"G\"}]}";

            var keyPair    = OCMFTestSigner.NewKeyPair("secp256r1");
            var signature  = OCMFTestSigner.Sign(keyPair, payload);
            var point      = ASN1DER.DecodeSubjectPublicKeyInfo(Convert.FromHexString(OCMFTestSigner.PublicKeyHEX(keyPair))).PublicKey;

            // The secp256k1 object identifier (1.3.132.0.10) on a secp256r1 point.
            var wrongSPKI  = P256SPKI(point, [ 0x06, 0x05, 0x2b, 0x81, 0x04, 0x00, 0x0a ]);
            var rightSPKI  = P256SPKI(point, [ 0x06, 0x08, 0x2a, 0x86, 0x48, 0xce, 0x3d, 0x03, 0x01, 0x07 ]);

            ChargeTransparencyRecord Parse(String PublicKey)

                => (ChargeTransparencyRecord) new OCMFFormat(i18n).TryParse(
                                                  [ $"OCMF|{payload}|{{\"SA\":\"ECDSA-secp256r1-SHA256\",\"SD\":\"{signature}\"}}" ],
                                                  PublicKey,
                                                  "hex",
                                                  null
                                              );

            var wrong = Parse(wrongSPKI).ChargingSessions[0].Measurements[0].Values[0].Result;
            var right = Parse(rightSPKI).ChargingSessions[0].Measurements[0].Values[0].Result;

            Assert.Multiple(() => {
                Assert.That(right?.Status,                                Is.EqualTo(VerificationResult.ValidSignature));
                Assert.That(wrong?.Status,                                Is.EqualTo(VerificationResult.InvalidPublicKey));
                Assert.That(wrong?.Errors.Select(error => error.Code),    Does.Contain("Verification_PublicKeyDecodingFailed"));
            });

        }

        #endregion

        #region OCMF_brainpool_signed_with_a_P256_key_is_an_invalid_public_key()

        /// <summary>
        /// The ChargyCore.TS test of this case expects UnknownSignatureFormat,
        /// because ChargyCore.TS cannot verify brainpool at all. This port can
        /// (a documented deviation), so the key is looked at — and turned down,
        /// because its SubjectPublicKeyInfo names P-256, not brainpoolP256r1.
        /// </summary>
        [Test]
        public void OCMF_brainpool_signed_with_a_P256_key_is_an_invalid_public_key()
        {

            const String payload = "{\"FV\":\"1.0\",\"GI\":\"TestVendor\",\"GS\":\"GS-BP-1\",\"GV\":\"1.0\",\"PG\":\"T1\",\"MS\":\"METER-BP-1\",\"IS\":true," +
                                   "\"IL\":\"TRUSTED\",\"IT\":\"ISO14443\",\"ID\":\"ABCD1234\"," +
                                   "\"RD\":[{\"TM\":\"2026-01-01T10:00:00,000+0100 S\",\"TX\":\"B\",\"RV\":1,\"RI\":\"1-b:1.8.0\",\"RU\":\"kWh\",\"ST\":\"G\"}," +
                                          "{\"TM\":\"2026-01-01T10:30:00,000+0100 S\",\"TX\":\"E\",\"RV\":2,\"RI\":\"1-b:1.8.0\",\"RU\":\"kWh\",\"ST\":\"G\"}]}";

            var (publicKey, signature) = OCMFTestSigner.Sign("secp256r1", payload);

            var result = (ChargeTransparencyRecord) new OCMFFormat(i18n).TryParse(
                                                        [ $"OCMF|{payload}|{{\"SA\":\"ECDSA-brainpool256r1-SHA256\",\"SD\":\"{signature}\"}}" ],
                                                        publicKey,
                                                        "hex",
                                                        null
                                                    );

            Assert.That(result.ChargingSessions[0].Measurements[0].Values[0].Result?.Status,
                        Is.EqualTo(VerificationResult.InvalidPublicKey));

        }

        #endregion


        #region Archives_nested_deeper_than_the_limit_are_kept_with_an_error()

        [Test]
        public async Task Archives_nested_deeper_than_the_limit_are_kept_with_an_error()
        {

            var payload = Encoding.UTF8.GetBytes("OCMF|{}|{}");

            for (var depth = 0; depth < ArchiveReader.MaxArchiveNestingDepth + 2; depth++)
                payload = GZip(payload);

            var file      = new FileInfo("nested.gz.gz.gz.gz.gz.gz.gz", payload, "application/gzip");
            var detector  = new ContentFormatDetector(i18n, ChargeTransparencyFormats.All(i18n));
            var expanded  = detector.DecompressFiles([ file ]);
            var result    = await Verify([ file ]);

            Assert.Multiple(() => {
                Assert.That(expanded,           Has.Count.EqualTo(1));
                Assert.That(expanded[0].Error,  Is.EqualTo($"Archive nesting depth exceeded limit ({ArchiveReader.MaxArchiveNestingDepth})."));
                Assert.That(result,             Is.Not.InstanceOf<ChargeTransparencyRecord>());
            });

        }

        #endregion

        #region A_gzip_stream_beyond_the_byte_limit_is_aborted()

        [Test]
        public async Task A_gzip_stream_beyond_the_byte_limit_is_aborted()
        {

            var bomb     = GZip(new Byte[ArchiveReader.MaxDecompressedBytes + 1024 * 1024]);
            var file     = new FileInfo("bomb.gz", bomb, "application/gzip");

            var expanded = new ContentFormatDetector(i18n, ChargeTransparencyFormats.All(i18n)).DecompressFiles([ file ]);

            Assert.Multiple(async () => {
                Assert.That(() => ArchiveReader.DecompressWithinLimit(bomb, ContentTypes.GZip),  Throws.InstanceOf<ArchiveLimitException>());
                Assert.That(expanded,                                                             Has.Count.EqualTo(1));
                Assert.That(expanded[0].Error,                                                    Does.Contain("exceeded limit"));
                Assert.That(await Verify([ file ]),                                               Is.Not.InstanceOf<ChargeTransparencyRecord>());
            });

        }

        #endregion

        #region A_ZIP_declaring_more_entries_than_the_limit_is_refused()

        [Test]
        public async Task A_ZIP_declaring_more_entries_than_the_limit_is_refused()
        {

            using var buffer = new MemoryStream();

            using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
                for (var i = 0; i <= ArchiveReader.MaxArchiveEntries; i++)
                    zip.CreateEntry($"entry-{i}.txt");

            var data = buffer.ToArray();

            // Only the end of central directory of an empty ZIP, claiming 1001 entries.
            var eocdOnly = new Byte[22];
            BitConverter.GetBytes(0x06054b50u).CopyTo(eocdOnly, 0);
            BitConverter.GetBytes((UInt16) (ArchiveReader.MaxArchiveEntries + 1)).CopyTo(eocdOnly,  8);
            BitConverter.GetBytes((UInt16) (ArchiveReader.MaxArchiveEntries + 1)).CopyTo(eocdOnly, 10);

            Assert.Multiple(async () => {

                Assert.That(() => ArchiveReader.ExtractZip(data, ArchiveReader.MaxArchiveEntries, ArchiveReader.MaxDecompressedBytes),
                            Throws.InstanceOf<ArchiveLimitException>().With.Message.EqualTo($"ZIP archive entry count ({ArchiveReader.MaxArchiveEntries + 1}) exceeded limit ({ArchiveReader.MaxArchiveEntries})."));

                Assert.That(await Verify([ new FileInfo("many-entries.zip", data,     "application/zip") ]),  Is.Not.InstanceOf<ChargeTransparencyRecord>());
                Assert.That(await Verify([ new FileInfo("many-entries.zip", eocdOnly, "application/zip") ]),  Is.Not.InstanceOf<ChargeTransparencyRecord>());

            });

        }

        #endregion


        #region DocumentSignatures_report_the_effective_excludedProperties_without_changing_the_document()

        [Test]
        public void DocumentSignatures_report_the_effective_excludedProperties_without_changing_the_document()
        {

            var document        = ChargyLib.ParseJSON(ReadTextFixture("ChargeTransparencyLive/ChargeTransparencyLiveLink_1.json"));
            var firstSignature  = (JObject) document["signatures"]![0]!;
            var callerExcluded  = new JArray();

            ((JObject) firstSignature["signedData"]!)["excludedProperties"] = callerExcluded;
            document["signatures"] = new JArray(firstSignature);

            var result = DocumentSignatures.VerifyDocumentSignatures(document);

            Assert.Multiple(() => {
                Assert.That(callerExcluded,                             Is.Empty);
                Assert.That(result.Signatures[0].ExcludedProperties,    Is.EqualTo(new[] { "signatures" }));
                Assert.That(result.Signatures[0].Status,                Is.EqualTo(DocumentSignatureStatus.ValidSignature));
            });

        }

        #endregion


        #region (private, static) GZip(Data)

        private static Byte[] GZip(Byte[] Data)
        {

            using var output = new MemoryStream();

            using (var gzip = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true))
                gzip.Write(Data);

            return output.ToArray();

        }

        #endregion

    }

}
