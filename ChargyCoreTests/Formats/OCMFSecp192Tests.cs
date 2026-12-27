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

using cloud.charging.open.chargy.Formats.OCMF;

#endregion

namespace cloud.charging.open.chargy.tests.Formats
{

    /// <summary>
    /// Tests for the two secp192 curves of OCMF.
    ///
    /// They are outdated, but stations in the field sign with them. Both
    /// implementations verify them since ChargyCore.TS abfdc36; until then both
    /// answered UnknownSignatureFormat. The warning such a session gets is tested
    /// in OutdatedCryptographyTests.
    /// </summary>
    [TestFixture]
    public class OCMFSecp192Tests : AChargyTests
    {

        #region Data

        private const String payload = "{\"FV\":\"1.0\",\"GI\":\"CI-Tests\",\"RD\":[{\"TM\":\"2026-08-15T10:00:00,000+0000 U\",\"RV\":42.5,\"RI\":\"1-b:1.8.0\",\"RU\":\"kWh\"}]}";

        private readonly OCMFDocumentScanner     scanner   = new ();
        private          OCMFSignatureValidator  validator = null!;

        [SetUp]
        public void Setup()
        {
            validator = new OCMFSignatureValidator(I18NDictionary.Default());
        }

        #endregion


        #region BothSecp192Curves_AreVerified(CurveName, SA, Tampered)

        /// <summary>
        /// A genuine signature is valid, and one over a changed payload is not.
        /// </summary>
        [TestCase("secp192k1", "ECDSA-secp192k1-SHA256", false)]
        [TestCase("secp192r1", "ECDSA-secp192r1-SHA256", false)]
        [TestCase("secp192k1", "ECDSA-secp192k1-SHA256", true)]
        [TestCase("secp192r1", "ECDSA-secp192r1-SHA256", true)]
        public void BothSecp192Curves_AreVerified(String   CurveName,
                                                  String   SA,
                                                  Boolean  Tampered)
        {

            Assert.That(OCMFSignatureAlgorithm.TryGet(SA)?.CurveName,  Is.EqualTo(CurveName));

            var (publicKeyHEX, signatureHEX) = OCMFTestSigner.Sign(CurveName, payload);

            var signed   = Tampered ? payload.Replace("42.5", "43.5") : payload;
            var document = scanner.Scan([ $"OCMF|{signed}|{{\"SD\":\"{signatureHEX}\",\"SA\":\"{SA}\"}}" ]).Documents[0];

            Assert.Multiple(() => {
                Assert.That(validator.Validate(document, publicKeyHEX, "hex"),  Is.EqualTo(Tampered ? VerificationResult.InvalidSignature : VerificationResult.ValidSignature));
                Assert.That(document.Errors.Select(error => error.Code),       Is.EqualTo(Tampered ? [ "Verification_SignatureMismatch" ] : Array.Empty<String>()));
            });

        }

        #endregion

    }

}
