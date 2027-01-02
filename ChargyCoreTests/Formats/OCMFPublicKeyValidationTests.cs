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

using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.Crypto;
using cloud.charging.open.chargy.Formats.OCMF;
using cloud.charging.open.chargy.IO;

#endregion

namespace cloud.charging.open.chargy.tests.Formats
{

    /// <summary>
    /// What an OCMF signature algorithm demands of the public key it is checked
    /// with (the SPKI and SA branches of OCMFAndMeterKeyBranchCoverage.tests.ts
    /// as of ChargyCore.TS 0946b61).
    /// </summary>
    [TestFixture]
    public class OCMFPublicKeyValidationTests
    {

        #region Data

        private const String Payload = "{\"FV\":\"1.0\",\"GI\":\"TestVendor\",\"GS\":\"GS-SPKI-1\",\"GV\":\"1.0\",\"PG\":\"T1\",\"MS\":\"METER-SPKI-1\",\"IS\":true," +
                                       "\"IL\":\"TRUSTED\",\"IT\":\"ISO14443\",\"ID\":\"ABCD1234\"," +
                                       "\"RD\":[{\"TM\":\"2026-01-01T10:00:00,000+0100 S\",\"TX\":\"B\",\"RV\":1,\"RI\":\"1-b:1.8.0\",\"RU\":\"kWh\",\"ST\":\"G\"}," +
                                              "{\"TM\":\"2026-01-01T10:30:00,000+0100 S\",\"TX\":\"E\",\"RV\":2,\"RI\":\"1-b:1.8.0\",\"RU\":\"kWh\",\"ST\":\"G\"}]}";

        private static readonly I18NDictionary i18n = I18NDictionary.Default();

        #endregion

        #region (private, static) FirstResult(SignatureBlock, PublicKey)

        private static VerificationResult? FirstResult(String SignatureBlock, String PublicKey)
        {

            var result = new OCMFFormat(i18n).TryParse([ $"OCMF|{Payload}|{SignatureBlock}" ], PublicKey, "hex", null);

            Assert.That(result, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(result));

            return ((ChargeTransparencyRecord) result).ChargingSessions[0].Measurements[0].Values[0].Result?.Status;

        }

        #endregion


        #region Keys_that_do_not_fit_the_algorithm_are_invalid_public_keys()

        [Test]
        public void Keys_that_do_not_fit_the_algorithm_are_invalid_public_keys()
        {

            var p256          = OCMFTestSigner.NewKeyPair("secp256r1");
            var p256SPKI      = OCMFTestSigner.PublicKeyHEX(p256);
            var signature     = $"{{\"SA\":\"ECDSA-secp256r1-SHA256\",\"SD\":\"{OCMFTestSigner.Sign(p256, Payload)}\"}}";
            var rawPoint      = ASN1DER.DecodeSubjectPublicKeyInfo(Convert.FromHexString(p256SPKI)).PublicKey;
            var x             = Convert.ToHexStringLower(rawPoint[1..33]);
            var y             = Convert.ToHexStringLower(rawPoint[33..65]);

            var ed25519SPKI   = Convert.ToHexStringLower(
                                    Org.BouncyCastle.X509.SubjectPublicKeyInfoFactory.CreateSubjectPublicKeyInfo(
                                        new Org.BouncyCastle.Crypto.Parameters.Ed25519PublicKeyParameters(
                                            SignatureSuites.Get("Ed25519").GenerateKeyPair().PublicKey
                                        )
                                    ).GetDerEncoded()
                                );

            var p384SPKI      = OCMFTestSigner.PublicKeyHEX(OCMFTestSigner.NewKeyPair("secp384r1"));
            var compressed    = "3039301306072a8648ce3d020106082a8648ce3d03010703220002" + x;
            var shortPoint    = "3057301306072a8648ce3d020106082a8648ce3d03010703400004" + x + y[..60];

            Assert.Multiple(() => {

                Assert.That(FirstResult(signature, p256SPKI),     Is.EqualTo(VerificationResult.ValidSignature));

                Assert.That(FirstResult(signature, ed25519SPKI),  Is.EqualTo(VerificationResult.InvalidPublicKey), "Ed25519 SubjectPublicKeyInfo");
                Assert.That(FirstResult(signature, p384SPKI),     Is.EqualTo(VerificationResult.InvalidPublicKey), "P-384 SubjectPublicKeyInfo");
                Assert.That(FirstResult(signature, compressed),   Is.EqualTo(VerificationResult.InvalidPublicKey), "compressed point");
                Assert.That(FirstResult(signature, shortPoint),   Is.EqualTo(VerificationResult.InvalidPublicKey), "62 byte point");

            });

        }

        #endregion

        #region An_unusable_key_is_named_as_such_for_every_algorithm(...)

        private static readonly String[] Algorithms = [
            "ECDSA-secp256r1-SHA256", "ECDSA-secp384r1-SHA384", "EdDSA-Ed25519", "EdDSA-Ed448", "ML-DSA-44", "MLDSA44-Ed25519-SHA512", "MLDSA65-ECDSA-P384-SHA512"
        ];

        /// <summary>A document signed with a new key, and the key.</summary>
        private static (String Document, Byte[] Key) Signed(String Algorithm)
        {
            var (key, sign) = OCMFAlgorithmTests.Signer(Algorithm);
            return ($"OCMF|{Payload}|{{\"SA\":\"{Algorithm}\",\"SD\":\"{Convert.ToHexStringLower(sign(Payload))}\"}}", key);
        }

        private static (VerificationResult? Status, String Codes) Reading(Object Result)
        {
            Assert.That(Result, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(Result));
            var result = ((ChargeTransparencyRecord) Result).ChargingSessions[0].Measurements[0].Values[0].Result;
            return (result?.Status, String.Join(",", result?.Errors.Select(error => error.Code) ?? []));
        }

        private const String DecodingFailed = "Verification_PublicKeyDecodingFailed";

        /// <summary>The port of "An unusable OCMF key" of CompanionKeys.tests.ts, for more algorithms.</summary>
        [TestCase("aabb",   "hex",     VerificationResult.InvalidPublicKey,        DecodingFailed)]
        [TestCase("aabb",   null,      VerificationResult.InvalidPublicKey,        DecodingFailed)]
        [TestCase("qrs=",   "base64",  VerificationResult.InvalidPublicKey,        DecodingFailed)]
        [TestCase("?!",     "hex",     VerificationResult.UnknownPublicKeyFormat,  DecodingFailed)]
        [TestCase("?!",     "base64",  VerificationResult.UnknownPublicKeyFormat,  DecodingFailed)]
        [TestCase("?!",     null,      VerificationResult.UnknownPublicKeyFormat,  DecodingFailed)]
        [TestCase("a",      "hex",     VerificationResult.UnknownPublicKeyFormat,  DecodingFailed)]
        [TestCase("",       "hex",     VerificationResult.PublicKeyNotFound,       "")]
        [TestCase("",       null,      VerificationResult.PublicKeyNotFound,       "")]
        [TestCase("  ",     null,      VerificationResult.PublicKeyNotFound,       "")]
        [TestCase("\uFEFF", "hex",     VerificationResult.PublicKeyNotFound,       "")]
        [TestCase("\u0085", "hex",     VerificationResult.UnknownPublicKeyFormat,  DecodingFailed)]
        public void An_unusable_key_is_named_as_such_for_every_algorithm(String Key, String? Encoding, VerificationResult Status, String Codes)
        {
            Assert.Multiple(() => {
                foreach (var algorithm in Algorithms)
                {
                    var (document, _) = Signed(algorithm);
                    Assert.That(Reading(new OCMFFormat(i18n).TryParse([ document ], Key, Encoding, null)), Is.EqualTo(((VerificationResult?) Status, Codes)), algorithm);
                }
            });
        }

        #endregion

        #region The_stated_encoding_decides(...)

        /// <summary>
        /// A key that is not in the encoding that is stated was accepted when it
        /// was readable in another one. ChargyCore.TS guesses only for an ECDSA key
        /// without a known encoding.
        /// </summary>
        [TestCase("ECDSA-secp256r1-SHA256",  "base32",  VerificationResult.UnknownPublicKeyFormat)]
        [TestCase("ECDSA-secp256r1-SHA256",  "rot13",   VerificationResult.ValidSignature)]
        [TestCase("EdDSA-Ed25519",           "base32",  VerificationResult.UnknownPublicKeyFormat)]
        [TestCase("EdDSA-Ed25519",           "rot13",   VerificationResult.UnknownPublicKeyFormat)]
        public void The_stated_encoding_decides(String Algorithm, String Encoding, VerificationResult Status)
        {
            var (document, key) = Signed(Algorithm);
            Assert.That(Reading(new OCMFFormat(i18n).TryParse([ document ], Convert.ToHexStringLower(key), Encoding, null)).Status, Is.EqualTo(Status));
        }

        [Test]
        public void Base64_keys_are_read_as_leniently_as_by_Nodejs()
        {
            Assert.Multiple(() => {
                foreach (var algorithm in new[] { "ECDSA-secp256r1-SHA256", "EdDSA-Ed25519", "ML-DSA-44" })
                {
                    var (document, key) = Signed(algorithm);
                    var text = Convert.ToBase64String(key);
                    foreach (var variant in new[] { text, text.TrimEnd('='), text.Replace('+', '-').Replace('/', '_'), "!" + text, text[..8] + "\r\n " + text[8..] })
                        Assert.That(Reading(new OCMFFormat(i18n).TryParse([ document ], variant, "base64", null)).Status, Is.EqualTo(VerificationResult.ValidSignature), $"{algorithm} {variant[..12]}");
                }
            });
        }

        #endregion

        #region Only_a_point_of_the_curve_is_an_EdDSA_key(...)

        /// <summary>
        /// Points of a small order are points, so the signature is what does not
        /// verify. None of these is ever valid, not even with a signature that
        /// fits every message for a careless implementation.
        /// </summary>
        [TestCase("EdDSA-Ed25519", "00", "",   true)]
        [TestCase("EdDSA-Ed25519", "ff", "",   false)]
        [TestCase("EdDSA-Ed25519", "00", "01", true)]
        [TestCase("EdDSA-Ed25519", "00", "02", false)]
        [TestCase("EdDSA-Ed448",   "00", "",   true)]
        [TestCase("EdDSA-Ed448",   "ff", "",   false)]
        [TestCase("EdDSA-Ed448",   "00", "01", true)]
        [TestCase("EdDSA-Ed448",   "00", "02", false)]
        public void Only_a_point_of_the_curve_is_an_EdDSA_key(String Algorithm, String Fill, String Start, Boolean IsPoint)
        {
            var length          = Algorithm.EndsWith("448") ? 57 : 32;
            var key             = Start + String.Concat(Enumerable.Repeat(Fill, length - Start.Length / 2));
            var neutral         = "01" + new String('0', 4 * length - 2);
            var (document, _)   = Signed(Algorithm);

            Assert.Multiple(() => {
                foreach (var text in new[] { document, $"OCMF|{Payload}|{{\"SA\":\"{Algorithm}\",\"SD\":\"{neutral}\"}}" })
                    Assert.That(Reading(new OCMFFormat(i18n).TryParse([ text ], key, "hex", null)),
                                Is.EqualTo(IsPoint
                                               ? ((VerificationResult?) VerificationResult.InvalidSignature, "Verification_SignatureMismatch")
                                               : ((VerificationResult?) VerificationResult.InvalidPublicKey, DecodingFailed)));
            });
        }

        [Test]
        public void Every_generated_EdDSA_key_is_a_point()
        {
            foreach (var name in new[] { "Ed25519", "Ed448" })
                for (var i = 0; i < 50; i++)
                    Assert.That(((EdDSASignatureSuite) SignatureSuites.Get(name)).IsPoint(SignatureSuites.Get(name).GenerateKeyPair().PublicKey), Is.True, name);
        }

        #endregion

        #region A_raw_signature_of_another_length_is_malformed(...)

        [TestCase("EdDSA-Ed25519")]
        [TestCase("EdDSA-Ed448")]
        [TestCase("ML-DSA-44")]
        public void A_raw_signature_of_another_length_is_malformed(String Algorithm)
        {
            var (document, key) = Signed(Algorithm);
            Assert.Multiple(() => {
                Assert.That(Reading(new OCMFFormat(i18n).TryParse([ document[..^4] + "\"}" ], Convert.ToHexStringLower(key), "hex", null)),
                            Is.EqualTo(((VerificationResult?) VerificationResult.InvalidSignature, "Verification_SignatureMalformed")));
                // An unusable key is reported first.
                Assert.That(Reading(new OCMFFormat(i18n).TryParse([ document[..^4] + "\"}" ], "aabb", "hex", null)),
                            Is.EqualTo(((VerificationResult?) VerificationResult.InvalidPublicKey, DecodingFailed)));
            });
        }

        #endregion

        #region A_stored_key_is_checked_as_it_is_stated()

        /// <summary>A record states its key as a text, as an object with coordinates, or as several keys.</summary>
        [Test]
        public async Task A_stored_key_is_checked_as_it_is_stated()
        {

            var (document, key)  = Signed("ECDSA-secp256r1-SHA256");
            var hex              = Convert.ToHexStringLower(key);
            var x                = hex[^128..^64];
            var y                = hex[^64..];
            var record           = ((ChargeTransparencyRecord) new OCMFFormat(i18n).TryParse([ document ], hex, "hex", null)).ToJSON();
            var detector         = new ContentFormatDetector(i18n, ChargeTransparencyFormats.All(i18n));

            async Task<(VerificationResult?, String)> Read(JToken publicKey)
            {
                var copy = (JObject) record.DeepClone();
                foreach (var value in copy.SelectTokens("$.chargingSessions[*].measurements[*].values[*].ocmfDocument").ToArray())
                    value["publicKey"] = publicKey.DeepClone();
                return Reading(await detector.DetectAndConvertContentFormat([ new FileInfo("record.chargy", System.Text.Encoding.UTF8.GetBytes(copy.ToString())) ]));
            }

            JObject Object(String? value, String? x, String? y)
            {
                var json = new JObject { ["algorithm"] = "secp521r1", ["encoding"] = "hex", ["format"] = "XY" };
                if (value is not null) json["value"] = value;
                if (x     is not null) json["x"]     = x;
                if (y     is not null) json["y"]     = y;
                return json;
            }

            (VerificationResult?, String) valid    = (VerificationResult.ValidSignature,    "");
            (VerificationResult?, String) invalid  = (VerificationResult.InvalidPublicKey,  DecodingFailed);
            (VerificationResult?, String) missing  = (VerificationResult.PublicKeyNotFound, "");

            foreach (var (publicKey, expected) in new (JToken, (VerificationResult?, String))[] {
                         (hex,                              valid),
                         (Object(hex,    x,    y),          valid),
                         (Object(null,   x,    y),          valid),
                         // The signature says which curve it is, not the label beside the coordinates.
                         (Object("",     x,    y),          valid),
                         (new JArray("aabb", hex),          valid),
                         (Object(" ",    x,    y),          invalid),
                         (Object("",     y,    x),          invalid),
                         (Object("",     "zz", y),          invalid),
                         (Object(hex,    y,    x),          invalid),
                         (Object(hex,    null, null),       invalid),
                         (Object("aabb", null, null),       invalid),
                         (Object("",     null, null),       missing),
                         (new JObject { ["x"] = x, ["y"] = y }, valid),
                         (new JObject { ["x"] = x, ["y"] = y, ["certainty"] = "1" }, invalid),
                         (new JObject { ["x"] = x, ["y"] = y, ["encoding"]  = 5 },   invalid),
                         (new JObject(),                    invalid),
                         (5,                                invalid),
                         ("",                               missing)
                     })
                Assert.That(await Read(publicKey), Is.EqualTo(expected), publicKey.ToString());

        }

        #endregion

        #region Unsupported_signature_encodings_and_algorithms_are_unknown_formats()

        [Test]
        public void Unsupported_signature_encodings_and_algorithms_are_unknown_formats()
        {

            var p256      = OCMFTestSigner.NewKeyPair("secp256r1");
            var p256SPKI  = OCMFTestSigner.PublicKeyHEX(p256);

            Assert.Multiple(() => {

                Assert.That(FirstResult($"{{\"SA\":\"ECDSA-secp256r1-SHA256\",\"SE\":\"rot13\",\"SD\":\"{OCMFTestSigner.Sign(p256, Payload)}\"}}", p256SPKI),
                            Is.EqualTo(VerificationResult.UnknownSignatureFormat));

                Assert.That(FirstResult("{\"SA\":\"RSA-PSS-2048\",\"SD\":\"3006020101020101\"}", p256SPKI),
                            Is.EqualTo(VerificationResult.UnknownSignatureFormat));

            });

        }

        #endregion

        #region Curves_ChargyCoreTS_does_not_verify_are_unknown_formats(SignatureAlgorithm)

        /// <summary>
        /// ChargyCore.TS answers UnknownSignatureFormat for these, whatever the
        /// key, and so does this port (see OCMFSignatureAlgorithm).
        /// </summary>
        [TestCase("ECDSA-brainpool256r1-SHA256")]
        [TestCase("ECDSA-brainpool384r1-SHA256")]
        [TestCase("ECDSA-brainpool384r1-SHA384")]
        public void Curves_ChargyCoreTS_does_not_verify_are_unknown_formats(String SignatureAlgorithm)

            => Assert.That(FirstResult($"{{\"SA\":\"{SignatureAlgorithm}\",\"SD\":\"3006020101020101\"}}",
                                       OCMFTestSigner.PublicKeyHEX(OCMFTestSigner.NewKeyPair("secp256r1"))),
                           Is.EqualTo(VerificationResult.UnknownSignatureFormat));

        #endregion

    }

}
