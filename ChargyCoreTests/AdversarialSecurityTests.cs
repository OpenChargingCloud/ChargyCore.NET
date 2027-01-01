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

using System.Buffers.Binary;
using System.Text;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.Crypto;
using cloud.charging.open.chargy.Formats.OCMF;
using cloud.charging.open.chargy.IO;

using FileInfo = cloud.charging.open.chargy.FileInfo;

#endregion

namespace cloud.charging.open.chargy.tests
{

    /// <summary>
    /// Hostile input of ChargyCore.TS 0.19.2 (AdversarialSecurity.tests.ts as of
    /// 0946b61): decompression bombs, archives whose headers lie, JSON that two
    /// parsers would read differently, and seeded mutations of genuine records.
    ///
    /// The prototype pollution test has no counterpart: JSON.NET builds no
    /// objects from member names. The seeded ASN.1 fuzzing lives with the other
    /// ASN.1 tests in <see cref="ASN1DERTests"/>.
    /// </summary>
    [TestFixture]
    public class AdversarialSecurityTests : AChargyTests
    {

        #region Data

        /// <summary>
        /// A valid 357-byte bzip2 stream that decompresses to 51 MiB of NUL bytes.
        /// </summary>
        private const String BZip2Bomb51MiBBase64   = "QlpoMTFBWSZTWX6yQ8QADQTAAMAAAAggACCkCDSoKjEqCo5igrJMprL9ZIeIABoJgAGAAAAQQABBSBBpUFRiVBUcxQVkmU1l+skPEAA0EwADAAAAIIAAgpAg0qCoxKgqOYoKyTKay/WSHiAAaCYABgAAAEEAAQUgQaVBUYlQVHMUFZJlNZfrJDxAANBMAAwAAACCAAIKQINKgqMSoKjmKCskymsv1kh4gAGgmAAYAAABBAAEFIEGlQVGJUFRzFBWSZTWX6yQ8QADQTAAMAAAAggACCkCDSoKjEqCo5igrJMprL9ZIeIABoJgAGAAAAQQABBSBBpUFRiVBUcxQVkmU1l+skPEAA0EwADAAAAIIAAgpAg0qCoxKgqOYoKyTKay/WSHiAAaCYABgAAAEEAAQUgQaVBUYlQVHMUFZJlNZYYYPJAATCNAAwAAAAIAIIAAwzAUppoQUbCIKPF3JFOFCQRK+TDw";

        /// <summary>
        /// A valid 54-byte bzip2 stream that decompresses to "hello-bzip2-test".
        /// </summary>
        private const String BZip2SmallValidBase64  = "QlpoMTFBWSZTWWM8iigAAAMZgAACEAASZMwQIAAiAAyEDQNDH2LCHQgeyfF3JFOFCQYzyKKA";

        private static readonly I18NDictionary i18n = I18NDictionary.Default();

        #endregion


        #region (private, static) BuildMinimalZipWithHeader(EntryName, Compression, CompressedSize, UncompressedSize, Payload)

        /// <summary>
        /// A ZIP archive of one entry whose headers say whatever the test wants
        /// them to say, true or not.
        /// </summary>
        private static Byte[] BuildMinimalZipWithHeader(String  EntryName,
                                                        UInt16  Compression,
                                                        UInt32  CompressedSize,
                                                        UInt32  UncompressedSize,
                                                        Byte[]  Payload)
        {

            var name      = Encoding.UTF8.GetBytes(EntryName);
            var localLen  = 30 + name.Length + Payload.Length;
            var cdLen     = 46 + name.Length;
            var zip       = new Byte[localLen + cdLen + 22];
            var span      = zip.AsSpan();

            // Local file header
            BinaryPrimitives.WriteUInt32LittleEndian(span[0..],   0x04034b50);
            BinaryPrimitives.WriteUInt16LittleEndian(span[4..],   20);
            BinaryPrimitives.WriteUInt16LittleEndian(span[8..],   Compression);
            BinaryPrimitives.WriteUInt32LittleEndian(span[18..],  CompressedSize);
            BinaryPrimitives.WriteUInt32LittleEndian(span[22..],  UncompressedSize);
            BinaryPrimitives.WriteUInt16LittleEndian(span[26..],  (UInt16) name.Length);
            name.   CopyTo(span[30..]);
            Payload.CopyTo(span[(30 + name.Length)..]);

            // Central directory header
            var cd = span[localLen..];
            BinaryPrimitives.WriteUInt32LittleEndian(cd[0..],   0x02014b50);
            BinaryPrimitives.WriteUInt16LittleEndian(cd[4..],   20);
            BinaryPrimitives.WriteUInt16LittleEndian(cd[6..],   20);
            BinaryPrimitives.WriteUInt16LittleEndian(cd[10..],  Compression);
            BinaryPrimitives.WriteUInt32LittleEndian(cd[20..],  CompressedSize);
            BinaryPrimitives.WriteUInt32LittleEndian(cd[24..],  UncompressedSize);
            BinaryPrimitives.WriteUInt16LittleEndian(cd[28..],  (UInt16) name.Length);
            name.CopyTo(cd[46..]);

            // End of central directory
            var eocd = span[(localLen + cdLen)..];
            BinaryPrimitives.WriteUInt32LittleEndian(eocd[0..],   0x06054b50);
            BinaryPrimitives.WriteUInt16LittleEndian(eocd[8..],   1);
            BinaryPrimitives.WriteUInt16LittleEndian(eocd[10..],  1);
            BinaryPrimitives.WriteUInt32LittleEndian(eocd[12..],  (UInt32) cdLen);
            BinaryPrimitives.WriteUInt32LittleEndian(eocd[16..],  (UInt32) localLen);

            return zip;

        }

        #endregion

        #region (private, static) AssertNothingVerifies(Result, Context)

        /// <summary>
        /// Whatever came out of the given hostile input, nothing in it may claim a
        /// valid signature.
        /// </summary>
        private static void AssertNothingVerifies(Object Result, String Context)
        {

            if (Result is not ChargeTransparencyRecord record)
                return;

            foreach (var session in record.ChargingSessions)
            {

                Assert.That(session.VerificationResult?.Status,
                            Is.Not.EqualTo(SessionVerificationResult.ValidSignature),
                            Context);

                foreach (var measurement in session.Measurements)
                    foreach (var value in measurement.Values)
                        Assert.That(value.Result?.Status,
                                    Is.Not.EqualTo(VerificationResult.ValidSignature),
                                    Context);

            }

        }

        #endregion


        #region Archive decompression limits

        [Test]
        public async Task A_51_MiB_bzip2_bomb_is_aborted_while_streaming()
        {

            var bomb = Convert.FromBase64String(BZip2Bomb51MiBBase64);

            Assert.That(bomb, Has.Length.LessThan(512));

            Assert.Multiple(async () => {

                Assert.That(() => ArchiveReader.DecompressWithinLimit(bomb, ContentTypes.BZip2),
                            Throws.InstanceOf<ArchiveLimitException>());

                Assert.That(await Verify([ new FileInfo("bomb.tar.bz2", bomb, ContentTypes.BZip2) ]),
                            Is.Not.InstanceOf<ChargeTransparencyRecord>());

            });

        }

        [Test]
        public async Task A_small_valid_bzip2_stream_decodes_and_fails_closed_on_its_content()
        {

            var small = Convert.FromBase64String(BZip2SmallValidBase64);

            Assert.Multiple(async () => {

                Assert.That(Encoding.UTF8.GetString(ArchiveReader.DecompressWithinLimit(small, ContentTypes.BZip2).Span),
                            Is.EqualTo("hello-bzip2-test"));

                Assert.That(await Verify([ new FileInfo("sample.txt.bz2", small, ContentTypes.BZip2) ]),
                            Is.Not.InstanceOf<ChargeTransparencyRecord>());

            });

        }

        [Test]
        public async Task A_STORED_ZIP_entry_that_lies_about_its_size_is_refused()
        {

            var liedZip = BuildMinimalZipWithHeader(
                              "../../evil.xml",
                              0,
                              (UInt32) ArchiveReader.MaxDecompressedBytes + 1024,
                              0,
                              new Byte[16]
                          );

            Assert.That(await Verify([ new FileInfo("lied.zip", liedZip, ContentTypes.Zip) ]),
                        Is.Not.InstanceOf<ChargeTransparencyRecord>());

        }

        #endregion

        #region Duplicate JSON keys

        [Test]
        public void ParseJSONWithoutDuplicateKeys_accepts_equal_names_on_different_levels()
        {

            var json = ChargyLib.ParseJSONWithoutDuplicateKeys("{\"a\":1,\"b\":{\"a\":2},\"c\":[\"x\",\"x\"],\"d\":\"k#\":,{}v\"}".Replace('#', (Char) 0x5C));

            Assert.Multiple(() => {
                Assert.That(json["a"]?.Value<Int32>(),       Is.EqualTo(1));
                Assert.That(json["b"]?["a"]?.Value<Int32>(), Is.EqualTo(2));
                Assert.That(json["c"]?.Values<String>(),     Is.EqualTo(new[] { "x", "x" }));
                Assert.That(json["d"]?.Value<String>(),      Is.EqualTo("k\":,{}v"));
            });

        }

        // The escaped "R" is assembled from a backslash, so that no tool on the
        // way decodes it before the parser sees it.
        [TestCase("{\"RV\":1,\"RV\":999}",                    "RV")]
        [TestCase("{\"RD\":[{\"RV\":1,\"RV\":999}]}",         "RV")]
        [TestCase("{\"RV\":1,\"#u0052V\":999}",               "RV")]
        [TestCase("{\"__proto__\":1,\"__proto__\":2}",        "__proto__")]
        public void ParseJSONWithoutDuplicateKeys_rejects_duplicates(String JSON, String Name)
        {

            Assert.That(() => ChargyLib.ParseJSONWithoutDuplicateKeys(JSON.Replace('#', (Char) 0x5C)),
                        Throws.InstanceOf<JsonReaderException>().With.Message.Contains($"Duplicate JSON property key: {Name}"));

        }

        [Test]
        public void Signed_OCMF_with_duplicate_keys_is_no_charge_transparency_record()
        {

            var suite      = SignatureSuites.Get("Ed25519");
            var keyPair    = suite.GenerateKeyPair();
            var publicKey  = Convert.ToHexStringLower(keyPair.PublicKey);

            const String head  = "{\"FV\":\"1.0\",\"GI\":\"TEST\",\"GS\":\"M1\",\"GV\":\"1.0\",\"PG\":\"T1\",\"MV\":\"ACME\",\"MM\":\"M\",\"MS\":\"123\",\"MF\":\"1.0\"," +
                                 "\"IS\":true,\"IT\":\"NONE\",\"ID\":\"\",\"RD\":[{\"TM\":\"2026-01-01T10:00:00,000+0000 S\",\"TX\":\"B\",\"RV\":1.0,";
            const String tail  = "\"RI\":\"1-b:1.8.0\",\"RU\":\"kWh\",\"ST\":\"G\"}]}";

            String SignatureOf(String Payload)
                => Convert.ToHexStringLower(suite.Sign(Encoding.UTF8.GetBytes(Payload), keyPair.PrivateKey));

            Object Parse(String Document)
                => new OCMFFormat(i18n).TryParse([ Document ], publicKey, "hex", null);

            var duplicatePayloads = new[] {
                                        head + "\"RV\":999.0," + tail,
                                        head + "\"" + (Char) 0x5C + "u0052V\":999.0," + tail
                                    };

            var cleanPayload      = head + tail;
            var cleanSignature    = SignatureOf(cleanPayload);

            // The same document without the duplicate verifies, so it is the
            // duplicate alone that turns the others down.
            var clean = Parse($"OCMF|{cleanPayload}|{{\"SA\":\"EdDSA-Ed25519\",\"SD\":\"{cleanSignature}\"}}");

            Assert.That(clean, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(clean));
            Assert.That(((ChargeTransparencyRecord) clean).ChargingSessions[0].Measurements[0].Values[0].Result?.Status,
                        Is.EqualTo(VerificationResult.ValidSignature));

            Assert.Multiple(() => {

                foreach (var payload in duplicatePayloads)
                    Assert.That(Parse($"OCMF|{payload}|{{\"SA\":\"EdDSA-Ed25519\",\"SD\":\"{SignatureOf(payload)}\"}}"),
                                Is.Not.InstanceOf<ChargeTransparencyRecord>(),
                                payload);

                // ...and a duplicate in the signature block.
                Assert.That(Parse($"OCMF|{cleanPayload}|{{\"SA\":\"EdDSA-Ed25519\",\"SD\":\"00\",\"SD\":\"{cleanSignature}\"}}"),
                            Is.Not.InstanceOf<ChargeTransparencyRecord>());

            });

        }

        #endregion

        #region Hostile containers

        [Test]
        public async Task Truncated_and_corrupted_containers_fail_closed()
        {

            // A TAR header with a huge octal size and a path traversal.
            var badTar = new Byte[1024];
            Encoding.ASCII.GetBytes("../../etc/passwd").    CopyTo(badTar,   0);
            Encoding.ASCII.GetBytes("77777777777\0").       CopyTo(badTar, 124);
            badTar[156] = (Byte) '0';

            FileInfo[] hostileFiles = [
                new ("trunc.zip",      new Byte[] { 0x50, 0x4b, 0x03, 0x04, 0x14, 0x00 },                                      ContentTypes.Zip),
                new ("traversal.zip",  BuildMinimalZipWithHeader("../../evil.txt", 0, 4, 4, Encoding.ASCII.GetBytes("nope")), ContentTypes.Zip),
                new ("corrupt.tar",    badTar,                                                                          ContentTypes.Tar),
                new ("trunc.pdf",      Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj\n<<"),                                ContentTypes.PDF),
                new ("corrupt.png",    new Byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, 0x00 },                    "image/png"),
                new ("corrupt.svg",    Encoding.ASCII.GetBytes("<svg><unclosed"),                                       "image/svg+xml"),
                new ("deep.xml",       Encoding.ASCII.GetBytes("<values>" + String.Concat(Enumerable.Repeat("<a/>", 200)) + "\0</values>"), ContentTypes.XML),
                new ("nul.json",       new Byte[] { 0x7b, 0x00, 0x7d },                                                        ContentTypes.JSON)
            ];

            foreach (var file in hostileFiles)
                AssertNothingVerifies(await Verify([ file ]), file.Name);

        }

        /// <summary>
        /// Neither deep nesting nor an entity of itself keeps the import busy or ends the
        /// process, and a valid document beside it is still verified (xml.rs of ChargyCore.RS).
        /// </summary>
        [TestCase("nested")]
        [TestCase("nested values")]
        [TestCase("entities")]
        [TestCase("external entity")]
        [CancelAfter(60_000)]
        public async Task A_hostile_XML_document_is_no_record(String Kind)
        {

            const String safe = "http://www.safe-ev.de/spec/safe-transparencysoftware";

            var text = Kind switch {
                           "nested"         => String.Concat(Enumerable.Repeat("<a>", 20_000)) + String.Concat(Enumerable.Repeat("</a>", 20_000)),
                           "nested values"  => $"<values xmlns=\"{safe}\"><value>" + String.Concat(Enumerable.Repeat("<a>", 20_000)) + String.Concat(Enumerable.Repeat("</a>", 20_000)) + "</value></values>",
                           "entities"       => "<!DOCTYPE values [<!ENTITY a \"" + new String('x', 1000) + "\">" +
                                               String.Concat(Enumerable.Range(1, 8).Select(i => $"<!ENTITY {(Char) ('a' + i)} \"{String.Concat(Enumerable.Repeat($"&{(Char) ('a' + i - 1)};", 20))}\">")) +
                                               $"]><values xmlns=\"{safe}\"><value>&i;</value></values>",
                           _                => $"<!DOCTYPE values [<!ENTITY e SYSTEM \"{new Uri(Path.GetFullPath(Environment.ProcessPath!)).AbsoluteUri}\">]><values xmlns=\"{safe}\"><value>&e;</value></values>"
                       };

            var hostile = new FileInfo("hostile.xml", Encoding.UTF8.GetBytes(text), ContentTypes.XML);
            var valid   = new FileInfo("valid.pcdf", ReadBinaryFixture("PCDF/pcdf-valid-session-01.pcdf"));

            AssertNothingVerifies(await Verify([ hostile ]), Kind);

            var both = (ChargeTransparencyRecord) await Verify([ hostile, valid ]);
            Assert.That(both.ChargingSessions.Single().VerificationResult?.Status, Is.EqualTo(SessionVerificationResult.ValidSignature));

        }

        #endregion

        #region Seeded mutations

        [Test]
        public async Task Seeded_mutations_of_genuine_records_never_verify()
        {

            var random     = ASN1DERTests.Mulberry32(0xc4a26102);

            var ocmfBase   = ReadTextFixture("OCMF/OCMF-Testdata-01.ocmf").Trim();
            var ocmfKey    = ReadTextFixture("OCMF/OCMF-Testdata-01_publicKey.txt").Trim();
            var alfenBase  = ReadTextFixture("ALFEN/signed-negative-scale.alfen").Trim();
            var pcdfBase   = ReadTextFixture("PCDF/pcdf-valid-session-01.pcdf").Trim();

            String MutateChar(String Input, Int32 MinIndex, Int32 MaxIndex)
            {
                var position = MinIndex + (Int32) Math.Floor(random() * Math.Max(1, MaxIndex - MinIndex));
                return Input[..position] + (Input[position] == '0' ? '1' : '0') + Input[(position + 1)..];
            }

            var ocmfPipe1  = ocmfBase.IndexOf('|') + 1;
            var ocmfPipe2  = ocmfBase.LastIndexOf('|');
            var pcdfSG     = pcdfBase.IndexOf("(SG:", StringComparison.Ordinal);

            // Without mutation, all three verify: otherwise this test proves nothing.
            var genuineOCMF = (ChargeTransparencyRecord) new OCMFFormat(i18n).TryParse([ ocmfBase ], ocmfKey, "hex", null);
            var genuinePCDF = (ChargeTransparencyRecord) await Verify([ new FileInfo("genuine.pcdf", Encoding.UTF8.GetBytes(pcdfBase), ContentTypes.Text) ]);

            Assert.That(genuineOCMF.ChargingSessions[0].Measurements[0].Values.Select(value => value.Result?.Status),
                        Is.All.EqualTo(VerificationResult.ValidSignature));
            Assert.That(genuinePCDF.ChargingSessions[0].VerificationResult?.Status,
                        Is.EqualTo(SessionVerificationResult.ValidSignature));
            Assert.That(((ChargeTransparencyRecord) await Verify([ new FileInfo("genuine.alfen", Encoding.UTF8.GetBytes(alfenBase), ContentTypes.Text) ])).ChargingSessions[0].VerificationResult?.Status,
                        Is.EqualTo(SessionVerificationResult.ValidSignature));

            for (var i = 0; i < 60; i++)
            {

                var badOCMF   = MutateChar(ocmfBase,  ocmfPipe1 + 2, ocmfPipe2 - 2);
                var badAlfen  = MutateChar(alfenBase, 10,            alfenBase.Length - 4);
                var badPCDF   = MutateChar(pcdfBase,  10,            pcdfSG - 2);

                AssertNothingVerifies(new OCMFFormat(i18n).TryParse([ badOCMF ], ocmfKey, "hex", null),                                         $"OCMF #{i}");
                AssertNothingVerifies(await Verify([ new FileInfo("mutated.alfen", Encoding.UTF8.GetBytes(badAlfen), ContentTypes.Text) ]),     $"Alfen #{i}");
                AssertNothingVerifies(await Verify([ new FileInfo("mutated.pcdf",  Encoding.UTF8.GetBytes(badPCDF),  ContentTypes.Text) ]),     $"PCDF #{i}");

            }

        }

        #endregion

    }

}
