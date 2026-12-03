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
    /// Tests for the brainpool curves of OCMF.
    ///
    /// OCMF names three algorithms on the RFC 5639 curves —
    /// "ECDSA-brainpool256r1-SHA256", "ECDSA-brainpool384r1-SHA256" and
    /// "ECDSA-brainpool384r1-SHA384" — and ChargyCore.TS recognises all three
    /// without checking any of them: it reports UnknownSignatureFormat. This
    /// port answers the same, although BouncyCastle carries the curves, because
    /// Chargy Web, Desktop and Mobile run ChargyCore.TS and an EV driver must get
    /// the same answer from every Chargy.
    ///
    /// The curves themselves stay known to <see cref="ECCurveVerifier"/>: live
    /// link keys may be on them, and OCMF spells them without the "P" that
    /// RFC 5639 writes.
    /// </summary>
    [TestFixture]
    public class OCMFBrainpoolTests : AChargyTests
    {

        #region Data

        private const String payload = "{\"FV\":\"1.0\",\"GI\":\"CI-Tests\",\"RD\":[{\"TM\":\"2026-08-16T10:00:00,000+0000 U\",\"RV\":42.5,\"RI\":\"1-b:1.8.0\",\"RU\":\"kWh\"}]}";

        /// <summary>
        /// The OCMF algorithms ChargyCore.TS recognises but does not verify.
        /// </summary>
        private static readonly String[] notVerifiedByChargyCoreTS = [
            "ECDSA-secp192k1-SHA256",
            "ECDSA-secp192r1-SHA256",
            "ECDSA-brainpool256r1-SHA256",
            "ECDSA-brainpool384r1-SHA256",
            "ECDSA-brainpool384r1-SHA384"
        ];

        private readonly OCMFDocumentScanner     scanner   = new ();
        private          OCMFSignatureValidator  validator = null!;

        [SetUp]
        public void Setup()
        {
            validator = new OCMFSignatureValidator(I18NDictionary.Default());
        }

        #endregion


        #region EveryBrainpoolAlgorithm_IsRecognizedButNotVerified(SA, CurveName, HashName, KeyCurve)

        /// <summary>
        /// A genuine signature, a tampered payload and a key from the NIST curve
        /// of the same size all give the same answer: the signature format is
        /// unknown. None of them may ever come back as a valid signature.
        /// </summary>
        [TestCase("ECDSA-brainpool256r1-SHA256",  "brainpoolP256r1",  "SHA256",  "brainpoolP256r1", false)]
        [TestCase("ECDSA-brainpool384r1-SHA256",  "brainpoolP384r1",  "SHA256",  "brainpoolP384r1", false)]
        [TestCase("ECDSA-brainpool384r1-SHA384",  "brainpoolP384r1",  "SHA384",  "brainpoolP384r1", false)]
        [TestCase("ECDSA-brainpool256r1-SHA256",  "brainpoolP256r1",  "SHA256",  "brainpoolP256r1", true)]
        [TestCase("ECDSA-brainpool256r1-SHA256",  "brainpoolP256r1",  "SHA256",  "secp256r1",       false)]
        public void EveryBrainpoolAlgorithm_IsRecognizedButNotVerified(String   SA,
                                                                       String   CurveName,
                                                                       String   HashName,
                                                                       String   KeyCurve,
                                                                       Boolean  Tampered)
        {

            Assert.That(OCMFSignatureAlgorithm.TryGet(SA),             Is.Not.Null);
            Assert.That(OCMFSignatureAlgorithm.TryGet(SA)!.CurveName,  Is.Null);

            var (_,            signatureHEX) = OCMFTestSigner.Sign(CurveName, payload, HashName);
            var (publicKeyHEX, _)            = KeyCurve == CurveName
                                                   ? OCMFTestSigner.Sign(CurveName, payload, HashName)
                                                   : OCMFTestSigner.Sign(KeyCurve,  payload);

            var signed   = Tampered ? payload.Replace("42.5", "43.5") : payload;
            var document = scanner.Scan([ $"OCMF|{signed}|{{\"SD\":\"{signatureHEX}\",\"SA\":\"{SA}\"}}" ]).Documents[0];

            Assert.Multiple(() => {
                Assert.That(validator.Validate(document, publicKeyHEX, "hex"),  Is.EqualTo(VerificationResult.UnknownSignatureFormat));
                Assert.That(document.Errors.Select(error => error.Code),       Does.Contain("Verification_UnknownSignatureFormat"));
            });

        }

        #endregion

        #region OCMFSpellsTheCurvesWithoutTheirP(OCMFName, RFCName)

        /// <summary>
        /// Both spellings of a brainpool curve resolve to the same verifier.
        ///
        /// OCMF drops the "P" that RFC 5639, the object identifier registry and
        /// BouncyCastle all carry. Whichever of the two a file happens to use
        /// says nothing about the curve, so both have to arrive at it.
        /// </summary>
        /// <param name="OCMFName">The name as OCMF spells it.</param>
        /// <param name="RFCName">The name as RFC 5639 spells it.</param>
        [TestCase("brainpool256r1",  "brainpoolP256r1")]
        [TestCase("brainpool384r1",  "brainpoolP384r1")]
        public void OCMFSpellsTheCurvesWithoutTheirP(String  OCMFName,
                                                     String  RFCName)
        {

            var fromOCMF = ECCurveVerifier.TryGet(OCMFName);
            var fromRFC  = ECCurveVerifier.TryGet(RFCName);

            Assert.Multiple(() => {
                Assert.That(fromOCMF,             Is.Not.Null);
                Assert.That(fromOCMF,             Is.SameAs(fromRFC));
                Assert.That(fromOCMF?.CurveName,  Is.EqualTo(RFCName));
            });

        }

        #endregion

        #region EveryECDSAAlgorithm_IsVerifiedExactlyWhereChargyCoreTSVerifiesIt()

        /// <summary>
        /// Every OCMF algorithm that hashes before signing either names a curve a
        /// verifier answers to, or is one of the five ChargyCore.TS does not
        /// verify — and those five name none.
        ///
        /// Stated as a rule rather than curve by curve: the next algorithm added
        /// to the table gets a curve from whoever adds it, and a name no verifier
        /// resolves would quietly turn a checkable charging session into an
        /// unverifiable one, while a curve on one of the five would make this
        /// port answer differently from every other Chargy.
        /// </summary>
        [Test]
        public void EveryECDSAAlgorithm_IsVerifiedExactlyWhereChargyCoreTSVerifiesIt()
        {

            Assert.Multiple(() => {
                foreach (var algorithm in OCMFSignatureAlgorithm.All.Where(algorithm => !algorithm.SignsMessageDirectly))
                {

                    if (notVerifiedByChargyCoreTS.Contains(algorithm.Name))
                        Assert.That(algorithm.CurveName,                         Is.Null,
                                    $"ChargyCore.TS does not verify '{algorithm.Name}', so neither may this port.");

                    else
                        Assert.That(ECCurveVerifier.TryGet(algorithm.CurveName), Is.Not.Null,
                                    $"'{algorithm.Name}' names the curve '{algorithm.CurveName}', which no verifier answers to.");

                }
            });

        }

        #endregion

    }

}
