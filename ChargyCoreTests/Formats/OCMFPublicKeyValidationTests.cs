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

using cloud.charging.open.chargy.Crypto;
using cloud.charging.open.chargy.Formats.OCMF;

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

        #region Legacy_and_brainpool_curves_are_checked_rather_than_refused(SignatureAlgorithm)

        /// <summary>
        /// ChargyCore.TS answers UnknownSignatureFormat for these, because it cannot
        /// verify them. This port can (a documented deviation, PORTING_PLAN.md §8),
        /// so it looks at the key — and a P-256 key is not one of theirs.
        /// </summary>
        [TestCase("ECDSA-secp192k1-SHA256")]
        [TestCase("ECDSA-secp192r1-SHA256")]
        [TestCase("ECDSA-brainpool256r1-SHA256")]
        [TestCase("ECDSA-brainpool384r1-SHA256")]
        [TestCase("ECDSA-brainpool384r1-SHA384")]
        public void Legacy_and_brainpool_curves_are_checked_rather_than_refused(String SignatureAlgorithm)

            => Assert.That(FirstResult($"{{\"SA\":\"{SignatureAlgorithm}\",\"SD\":\"3006020101020101\"}}",
                                       OCMFTestSigner.PublicKeyHEX(OCMFTestSigner.NewKeyPair("secp256r1"))),
                           Is.EqualTo(VerificationResult.InvalidPublicKey));

        #endregion

    }

}
