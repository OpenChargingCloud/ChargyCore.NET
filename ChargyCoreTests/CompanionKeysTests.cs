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
using System.Text.RegularExpressions;

using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.Crypto;
using cloud.charging.open.chargy.Formats.OCMF;
using cloud.charging.open.chargy.IO;
using cloud.charging.open.chargy.tests.Formats;

#endregion

namespace cloud.charging.open.chargy.tests
{

    /// <summary>
    /// Public key files that come with a document: each one is tried, and the
    /// signature decides (tests/CompanionKeys.tests.ts as of ChargyCore.TS df4a8aa).
    /// </summary>
    [TestFixture]
    public class CompanionKeysTests : AChargyTests
    {

        #region Data

        private const String Mismatch        = "Verification_SignatureMismatch";
        private const String DecodingFailed  = "Verification_PublicKeyDecodingFailed";
        private const String NoKeyFits       = "Verification_NoSuppliedKeyFits";

        /// <summary>A meter with its own key. Its key files are written as SPKI.</summary>
        private sealed class Meter(String Serial, String Algorithm = "ECDSA-secp256r1-SHA256")
        {

            private readonly (Byte[] Key, Func<String, Byte[]> Sign) signer = OCMFAlgorithmTests.Signer(Algorithm);

            public String KeyHEX
                => Convert.ToHexStringLower(signer.Key);

            public String Document(Int32 Stop = 2, Int32? SignedStop = null)
            {

                String Payload(Int32 value) => new JObject(
                    new JProperty("FV", "1.0"),  new JProperty("GI", "GW"),    new JProperty("GS", "GW-1"),  new JProperty("GV", "1.0"),
                    new JProperty("PG", "T1"),   new JProperty("MV", "Test"),  new JProperty("MM", "Meter"), new JProperty("MS", Serial),
                    new JProperty("MF", "1.0"),  new JProperty("IS", true),    new JProperty("IT", "NONE"),  new JProperty("ID", ""),
                    new JProperty("RD", new JArray(
                        new JObject(new JProperty("TM", "2026-01-01T10:00:00,000+0100 S"), new JProperty("TX", "B"), new JProperty("RV", 1),
                                    new JProperty("RI", "01-00:01.08.00*FF"), new JProperty("RU", "kWh"), new JProperty("ST", "G")),
                        new JObject(new JProperty("TM", "2026-01-01T10:30:00,000+0100 S"), new JProperty("TX", "E"), new JProperty("RV", value),
                                    new JProperty("RI", "01-00:01.08.00*FF"), new JProperty("RU", "kWh"), new JProperty("ST", "G"))
                    ))
                ).ToString(Newtonsoft.Json.Formatting.None);

                return $"OCMF|{Payload(Stop)}|{{\"SA\":\"{Algorithm}\",\"SD\":\"{Convert.ToHexStringLower(signer.Sign(Payload(SignedStop ?? Stop)))}\"}}";

            }

            public FileInfo File(String Name, Int32 Stop = 2, Int32? SignedStop = null)  => Text(Name, Document(Stop, SignedStop));
            public FileInfo Key (String Name)                                            => Text(Name, KeyHEX);

        }

        private static FileInfo Text(String Name, String Content)
            => new (Name, Encoding.UTF8.GetBytes(Content));

        private static readonly Meter a = new ("A"), b = new ("B", "ECDSA-secp384r1-SHA384"), c = new ("C", "EdDSA-Ed25519"), d = new ("D");

        #endregion

        #region Helpers

        private static async Task<IReadOnlyList<ChargingSession>> Sessions(params FileInfo[] Files)
        {
            var result = await Verify(Files);
            Assert.That(result, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(result));
            return ((ChargeTransparencyRecord) result).ChargingSessions;
        }

        private static async Task<String> Signatures(params FileInfo[] Files)
            => String.Join(" ", (await Sessions(Files)).Select(session => session.Dimensions?.Signature));

        private static (VerificationResult?, String) ReadingOf(ChargingSession Session)
        {
            var result = Session.Measurements[0].Values[0].Result;
            return (result?.Status, String.Join(",", result?.Errors.Select(error => error.Code) ?? []));
        }

        private static async Task<(VerificationResult?, String)> Reading(params FileInfo[] Files)
            => ReadingOf((await Sessions(Files))[0]);

        private static async Task<(SessionVerificationResult?, String)> Session(params FileInfo[] Files)
        {
            var result = (await Sessions(Files))[0].VerificationResult;
            return (result?.Status, String.Join(",", result?.Errors.Select(error => error.Code) ?? []));
        }

        #endregion


        #region OCMF and PCDF

        /// <summary>Whatever the files are called and in any order, every document finds its key.</summary>
        [Test]
        public async Task EveryOCMFDocumentFindsItsKeyByTheSignature()
        {

            FileInfo[] documents = [ a.File("one.ocmf"), b.File("two.ocmf"), c.File("three.ocmf") ];
            FileInfo[] keys      = [ c.Key("publicKey.txt"), a.Key("two_publicKey.txt"), b.Key("x-public-key.hex"), d.Key("one_publicKey.txt") ];

            foreach (var files in new FileInfo[][] { [ .. documents, .. keys ], [ .. keys, .. documents ], [ .. keys.Reverse(), .. documents ] })
                Assert.That(await Signatures(files), Is.EqualTo("valid valid valid"));

            // The shown key is the one that fits.
            var session = (await Sessions(a.File("a.ocmf"), b.Key("a_publicKey.txt"), a.Key("b_publicKey.txt")))[0];
            Assert.That(ReadingOf(session), Is.EqualTo((VerificationResult.ValidSignature, "")));
            Assert.That(session.ToJSON().ToString(), Does.Contain(a.KeyHEX).And.Not.Contains(b.KeyHEX));

        }

        [TestCase("publicKey.txt")]
        [TestCase("a_publicKey.txt")]
        [TestCase("meter_publicKey.txt")]
        public async Task OneKeyVerifiesAllDocumentsOfItsMeter(String Name)
        {
            Assert.That(await Signatures(a.File("a.ocmf"), a.Key(Name)),                       Is.EqualTo("valid"));
            Assert.That(await Signatures(a.File("a.ocmf"), a.File("b.ocmf", 3), a.Key(Name)),  Is.EqualTo("valid valid"));
        }

        [Test]
        public async Task AChangedDocumentStaysInvalidBesideItsKeyAndSaysSoWhenSeveralKeysWereTried()
        {
            foreach (var keys in new FileInfo[][] {
                                     [ a.Key("a_publicKey.txt") ],
                                     [ a.Key("publicKey.txt") ],
                                     [ d.Key("d_publicKey.txt"), a.Key("a_publicKey.txt") ],
                                     [ d.Key("d_publicKey.txt") ]
                                 })
            {
                Assert.That(await Signatures([ a.File("a.ocmf", 9, 2), .. keys ]), Is.EqualTo("invalid"));
                Assert.That(await Reading   ([ a.File("a.ocmf", 9, 2), .. keys ]), Is.EqualTo((VerificationResult.InvalidSignature, keys.Length > 1 ? $"{Mismatch},{NoKeyFits}" : Mismatch)));
            }
        }

        /// <summary>A key for another algorithm does not hide that a fitting one was refused, and all that is said is about one key.</summary>
        [Test]
        public async Task TheResultIsThatOfTheKeyThatCouldBeUsed()
        {

            foreach (var (first, second) in new[] { ("1_publicKey.txt", "2_publicKey.txt"), ("2_publicKey.txt", "1_publicKey.txt"), ("a_publicKey.txt", "1_publicKey.txt") })
                foreach (var (keyA, keyB) in new[] { (first, second), (second, first) })
                {
                    var session = (await Sessions(a.File("a.ocmf", 9, 2), a.Key(keyA), b.Key(keyB)))[0];
                    Assert.That(ReadingOf(session), Is.EqualTo((VerificationResult.InvalidSignature, $"{Mismatch},{NoKeyFits}")), $"{keyA} {keyB}");
                    Assert.That(session.ToJSON().ToString(), Does.Contain(a.KeyHEX).And.Not.Contains(b.KeyHEX));
                    Assert.That(session.Measurements[0].Values[0].Result!.Errors[1].Details, Is.EqualTo("2"));
                }

            Assert.That(await Reading(a.File("a.ocmf"), b.Key("b_publicKey.txt")),                           Is.EqualTo((VerificationResult.InvalidPublicKey, DecodingFailed)));
            Assert.That(await Reading(a.File("a.ocmf"), b.Key("b_publicKey.txt"), c.Key("c_publicKey.txt")),  Is.EqualTo((VerificationResult.InvalidPublicKey, $"{DecodingFailed},{NoKeyFits}")));

        }

        [Test]
        public async Task ADocumentWithoutAnyKeyReportsTheMissingKey()
            => Assert.That(await Reading(a.File("a.ocmf"), b.File("b.ocmf")), Is.EqualTo((VerificationResult.PublicKeyNotFound, "")));

        /// <summary>A malformed signature and an unknown algorithm are no question of the key. A single stated key is not a supplied one.</summary>
        [Test]
        public async Task OnlyAKeyProblemNamesTheSuppliedKeys()
        {

            var malformed = Text("c.ocmf", Regex.Replace(c.Document(), "\"SD\":\"..", "\"SD\":\""));
            Assert.That(await Reading(malformed, c.Key("c_publicKey.txt")), Is.EqualTo((VerificationResult.InvalidSignature, "Verification_SignatureMalformed")));

            var format = new OCMFFormat(I18NDictionary.Default());
            var stated = (ChargeTransparencyRecord) format.TryParse([ a.Document(9, 2) ], a.KeyHEX,     "hex", null);
            var listed = (ChargeTransparencyRecord) format.TryParse([ a.Document(9, 2) ], [ a.KeyHEX ], "hex", null);
            Assert.That(ReadingOf(stated.ChargingSessions[0]), Is.EqualTo((VerificationResult.InvalidSignature, Mismatch)));
            Assert.That(ReadingOf(listed.ChargingSessions[0]), Is.EqualTo((VerificationResult.InvalidSignature, Mismatch)));

        }

        [Test]
        public async Task KeysAreOnlyTriedWithinTheirOwnArchive()
        {
            var first  = ImportIsolationTests.TarGz("first.tar.gz",  a.File("a.ocmf"), b.Key("b_publicKey.txt"));
            var second = ImportIsolationTests.TarGz("second.tar.gz", b.File("b.ocmf"), a.Key("a_publicKey.txt"));
            Assert.That(await Signatures(first, second), Does.Not.Match("(^| )valid"));
            Assert.That(await Signatures(ImportIsolationTests.TarGz("first.tar.gz",  a.File("a.ocmf"), a.Key("b_publicKey.txt")), second), Does.StartWith("valid "));
        }

        /// <summary>Above the limit the key has to have the name of the document.</summary>
        [Test]
        public async Task WithTooManyCombinationsOnlyTheKeyWithTheNameOfTheDocumentIsUsed()
        {

            FileInfo[] Files(Int32 documents) => [ a.File("a.ocmf"), Text("c.ocmf", String.Concat(Enumerable.Repeat("OCMF|", documents))), b.Key("x_publicKey.txt") ];

            // Two keys on one document and on those of the other file.
            var files = Files(ContentFormatDetector.MaxKeyAttempts / 2);
            Assert.That(await Reading([ .. files, a.Key("other_publicKey.txt") ]),                          Is.EqualTo((VerificationResult.PublicKeyNotFound, "")));
            Assert.That(await Reading([ .. files, a.Key("a_publicKey.txt") ]),                              Is.EqualTo((VerificationResult.ValidSignature,    "")));
            Assert.That(await Reading([ .. files, a.Key("a_publicKey.txt"), d.Key("a_publicKey.txt") ]),    Is.EqualTo((VerificationResult.PublicKeyNotFound, "")));

            files = Files(ContentFormatDetector.MaxKeyAttempts / 2 - 1);
            Assert.That(await Reading([ .. files, a.Key("other_publicKey.txt") ]),                          Is.EqualTo((VerificationResult.ValidSignature,    "")));

        }

        [Test]
        public async Task ForeignKeysDoNotDisturbAPCDFDocumentButItsOwnKeyIsStillCompared()
        {

            var document = new FileInfo("a.pcdf", ReadBinaryFixture("PCDF/pcdf-valid-session-01.pcdf"));
            var own      = Regex.Match(document.AsText(), "\\(PK:([0-9A-Fa-f]+)\\)").Groups[1].Value;
            FileInfo Own(String name) => Text(name, "3059301306072a8648ce3d020106082a8648ce3d030107034200" + own);

            Assert.That(await Signatures(document, d.Key("d_publicKey.txt")),                           Is.EqualTo("valid"));
            Assert.That(await Signatures(document, Own("a_publicKey.txt")),                             Is.EqualTo("valid"));
            Assert.That(await Signatures(document, Own("publicKey.txt")),                               Is.EqualTo("valid"));
            foreach (var other in new[] { d, b, c })
                Assert.That(await Signatures(document, other.Key("a_publicKey.txt"), Own("a_publicKey.txt")), Is.EqualTo("valid"));

            // A key without a name of its own belongs to the only document.
            foreach (var key in new[] { d.Key("a_publicKey.txt"), b.Key("a_publicKey.txt"), d.Key("publicKey.txt") })
                Assert.That((await Verify([ document, key ]) as ChargeTransparencyRecord)?.ChargingSessions.Count ?? 0, Is.Zero, key.Name);
            Assert.That(await Signatures(document, d.File("d.ocmf"), d.Key("publicKey.txt")),           Is.EqualTo("valid valid"));

        }

        #endregion

        #region ChargePoint

        private const String Directory = "ChargePoint/Testdata-secp256r1/1/compressed/";
        private const String EVSE      = "0024b10000027b29_1";

        private static readonly FileInfo payload = new ("payload.tar.bz2", ReadBinaryFixture(Directory + "0024b10000027b29_1_121708795_payload.FLAT_SESSION.tar.bz2"));

        private static FileInfo PEM(String Name)
            => new (Name, ReadBinaryFixture(Directory + "0024b10000027b29_1-publicKey.pem"));

        /// <summary>The key of the station as JSON, which can state an EVSE.</summary>
        private static FileInfo Stated(JToken? EVSEId, Action<JObject>? Change = null)
        {

            var der = Convert.FromBase64String(Regex.Replace(PEM("").AsText(), "-----[^-]+-----|\\s", ""));
            var key = new JObject(
                          new JProperty("@id",        "key"),
                          new JProperty("@context",   "https://open.charging.cloud/contexts/publicKey+json"),
                          new JProperty("algorithm",  "secp256r1"),
                          new JProperty("value",      Convert.ToHexStringLower(der[^65..]))
                      );

            if (EVSEId is not null)
                key["subject"] = new JObject(new JProperty("EVSEId", EVSEId));

            Change?.Invoke(key);
            return Text($"{Guid.NewGuid()}.chargy", key.ToString());

        }

        [Test]
        public async Task AChargePointSessionFindsItsKeyByTheSignature()
        {

            FileInfo[] others = [ d.Key("0024b10000027b29_1-publicKey.txt"), c.Key("c_publicKey.txt"), b.Key("b_publicKey.txt") ];

            foreach (var files in new FileInfo[][] { [ payload, PEM("key.pem") ], [ payload, .. others, PEM("key.pem") ], [ PEM("key.pem"), .. others, payload ] })
                Assert.That(await Session(files), Is.EqualTo((SessionVerificationResult.ValidSignature, "")));

        }

        /// <summary>A key that cannot be read, or whose coordinates are no point of the curve.</summary>
        [TestCase("aabb")]
        [TestCase("0400000000000000000000")]
        public async Task ABrokenKeyDoesNotPreventTheRightOneFromBeingUsed(String Start)
        {

            var broken = Stated(null, key => key["value"] = Start.Length < 20 ? Start : Start + ((String) key["value"]!)[Start.Length..]);

            Assert.That(await Session(payload, broken, PEM("key.pem")),  Is.EqualTo((SessionVerificationResult.ValidSignature,   "")));
            Assert.That(await Session(payload, broken),                  Is.EqualTo((SessionVerificationResult.InvalidSignature, "")));

        }

        [Test]
        public async Task AKeyThatDoesNotFitIsRefusedAndNamesBothReasons()
        {
            Assert.That(await Session(payload, d.Key("d_publicKey.txt")),                           Is.EqualTo((SessionVerificationResult.InvalidSignature, NoKeyFits)));
            var result = (await Sessions(payload, d.Key("d_publicKey.txt"), b.Key("b_publicKey.txt"), c.Key("c_publicKey.txt")))[0].VerificationResult;
            Assert.That(result?.Errors.Single().Details,                                            Is.EqualTo("2"));
        }

        [Test]
        public async Task AKeyThatStatesAnotherEVSEItselfIsNotTried()
        {
            Assert.That(await Session(payload, Stated(EVSE)),                                       Is.EqualTo((SessionVerificationResult.ValidSignature,    "")));
            Assert.That(await Session(payload, Stated("0024b10000027b29_2")),                       Is.EqualTo((SessionVerificationResult.PublicKeyNotFound, "")));
            Assert.That(await Session(payload, Stated(JValue.CreateNull())),                        Is.EqualTo((SessionVerificationResult.PublicKeyNotFound, "")));
        }

        [Test]
        public async Task KeysForOtherAlgorithmsOnlyMeanThatTheKeyIsMissing()
            => Assert.That(await Session(payload, c.Key("c_publicKey.txt")),                        Is.EqualTo((SessionVerificationResult.PublicKeyNotFound, "")));

        #endregion

        #region Signatures that cannot be checked

        private const String UnknownFormat  = "Verification_UnknownSignatureFormat";
        private const String Malformed      = "Verification_SignatureMalformed";

        /// <summary>A document with a signature that nobody made.</summary>
        private static FileInfo SignedBy(String SA, JToken SD, JToken? SE = null)
        {

            var signature = new JObject(new JProperty("SA", SA), new JProperty("SD", SD));

            if (SE is not null)
                signature.Add("SE", SE);

            return Text("a.ocmf", $"OCMF|{a.Document().Split('|')[1]}|{signature.ToString(Newtonsoft.Json.Formatting.None)}");

        }

        /// <summary>A refused key stays in the record, so that an exported record gives the same reason again.</summary>
        [TestCase("EdDSA-Ed25519",                "3006020101020101", VerificationResult.InvalidPublicKey,       DecodingFailed)]
        [TestCase("ML-DSA-44",                    "3006020101020101", VerificationResult.InvalidPublicKey,       DecodingFailed)]
        [TestCase("ECDSA-secp256r1-SHA256",       "3006020101020101", VerificationResult.InvalidPublicKey,       DecodingFailed)]
        [TestCase("ECDSA-brainpool256r1-SHA256",  "3006020101020101", VerificationResult.UnknownSignatureFormat, UnknownFormat)]
        [TestCase("RSA-PSS-2048",                 "3006020101020101", VerificationResult.UnknownSignatureFormat, UnknownFormat)]
        [TestCase("ECDSA-secp256r1-SHA256",       "aabb",             VerificationResult.InvalidSignature,       Malformed)]
        public async Task ARefusedKeyIsKept(String Algorithm, String Signature, VerificationResult Status, String Code)
        {

            FileInfo[] files = [ SignedBy(Algorithm, Signature), b.Key("publicKey.txt") ];

            Assert.That(await Reading(files), Is.EqualTo((Status, Code)));

            var record = ((ChargeTransparencyRecord) await Verify(files)).ToJSON().ToString();
            Assert.That(record,                                        Does.Contain(b.KeyHEX));
            Assert.That(await Reading(Text("record.chargy", record)),  Is.EqualTo((Status, Code)));

        }

        /// <summary>An unknown algorithm or encoding is named as such, whatever the signature looks like.</summary>
        [TestCase("aabb")]
        [TestCase("3006020101020101")]
        public async Task AnUnknownSignatureFormatStatesWhy(String Signature)
        {
            foreach (var document in new[] { SignedBy("RSA-PSS-2048", Signature), SignedBy("ECDSA-secp256r1-SHA256", Signature, "rot13"), SignedBy("EdDSA-Ed25519", Signature, "rot13") })
                foreach (var files in new FileInfo[][] { [ document ], [ document, a.Key("publicKey.txt") ] })
                    Assert.That(await Reading(files), Is.EqualTo((VerificationResult.UnknownSignatureFormat, UnknownFormat)));
        }

        [Test]
        public async Task AnUnreadableSignatureStatesWhy()
        {
            foreach (var document in new[] { SignedBy("ECDSA-secp256r1-SHA256", "aabb"), SignedBy("ECDSA-secp256r1-SHA256", 5), SignedBy("ECDSA-secp256r1-SHA256", "3006020101020101", 5),
                                             SignedBy("MLDSA44-Ed25519-SHA512", "aabb", "rot13") })
                foreach (var files in new FileInfo[][] { [ document ], [ document, a.Key("publicKey.txt") ] })
                    Assert.That(await Reading(files), Is.EqualTo((VerificationResult.InvalidSignature, Malformed)));
        }

        /// <summary>The signature of a document with its key, written in different ways.</summary>
        private static async Task<(VerificationResult?, String)> Written(Meter Meter, JToken? SD, String? SE)
        {

            var parts      = Meter.Document().Split('|');
            var signature  = JObject.Parse(parts[2]);

            signature["SD"] = SD;

            if (SE is not null)
                signature["SE"] = SE;

            return await Reading(Text("a.ocmf", $"OCMF|{parts[1]}|{signature.ToString(Newtonsoft.Json.Formatting.None)}"), Meter.Key("publicKey.txt"));

        }

        private static (String Hex, String Base64) SignatureOf(Meter Meter)
        {
            var hex = (String) JObject.Parse(Meter.Document().Split('|')[2])["SD"]!;
            return (hex, Convert.ToBase64String(Convert.FromHexString(hex)));
        }

        /// <summary>Only what belongs to the encoding is read. Nothing is skipped or cut off.</summary>
        [Test]
        public async Task ASignatureInAnotherNotationIsUnreadable()
        {
            foreach (var meter in new[] { a, c })
            {

                var (hex, base64)  = SignatureOf(meter);
                var list           = new JArray(Convert.FromHexString(hex).Select(value => (Int32) value));

                foreach (var (sd, se) in new (JToken?, String?)[] {
                                             (hex + "ZZ", null), (hex + "a", null), (hex[..20] + " " + hex[20..], null), ("0x" + hex, "hex"), (base64, null),
                                             (base64[..20] + "!" + base64[20..], "base64"), (base64 + "!!", "base64"), (base64.TrimEnd('=') + (base64.EndsWith('=') ? "" : "A"), "base64"),
                                             (base64[..20] + "-" + base64[21..], "base64"), (hex + "\u00a0", null), (list, null), (list, "base64"), (5, null),
                                             (new JObject(new JProperty("value", hex)), null), (JValue.CreateNull(), null), ("", null), (" \n", "base64")
                                         })
                    Assert.That(await Written(meter, sd, se), Is.EqualTo((VerificationResult.InvalidSignature, Malformed)), $"{sd} {se}");

            }
        }

        [Test]
        public async Task WhiteSpaceAroundASignatureIsAllowed()
        {
            foreach (var meter in new[] { a, c })
            {

                var (hex, base64) = SignatureOf(meter);

                foreach (var (sd, se) in new (String, String?)[] {
                                             (hex, null), (hex.ToUpperInvariant(), "HEX"), (hex, ""), (" \t" + hex + "\r\n", null), (base64, "base64"),
                                             ("\n" + base64 + " ", "Base64"), (Regex.Replace(base64, ".{64}", "$&\r\n"), "base64")
                                         })
                    Assert.That(await Written(meter, sd, se), Is.EqualTo((VerificationResult.ValidSignature, "")), $"{sd} {se}");

            }
        }

        #endregion

        #region A live link and a stored record with several keys

        /// <summary>A record can state several keys for a document. They are supplied ones as well.</summary>
        [Test]
        public async Task SeveralStoredKeysAreTriedLikeKeyFiles()
        {

            async Task<(VerificationResult?, String)> Stored(String document, params Meter[] meters)
            {

                var record = ((ChargeTransparencyRecord) await Verify([ Text("a.ocmf", document), a.Key("a_publicKey.txt") ])).ToJSON();

                foreach (var reading in record.SelectTokens("chargingSessions[0].measurements[*].values[*].ocmfDocument").OfType<JObject>().ToArray())
                {
                    reading["publicKey"]         = new JArray(meters.Select(meter => meter.KeyHEX));
                    reading["publicKeyEncoding"] = "hex";
                }

                return await Reading(Text("record.chargy", record.ToString()));

            }

            Assert.That(await Stored(a.Document(),     b, a),  Is.EqualTo((VerificationResult.ValidSignature,    "")));
            Assert.That(await Stored(a.Document(9, 2), b, a),  Is.EqualTo((VerificationResult.InvalidSignature,  $"{Mismatch},{NoKeyFits}")));
            Assert.That(await Stored(a.Document(),     b),     Is.EqualTo((VerificationResult.InvalidPublicKey,  DecodingFailed)));

        }

        #endregion

    }

}
