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
using System.Text;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using Org.BouncyCastle.Asn1.Pkcs;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Digests;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;
using Org.BouncyCastle.X509;

using cloud.charging.open.chargy.Audit;
using cloud.charging.open.chargy.Formats.OCMF;

#endregion

namespace cloud.charging.open.chargy.tests.Formats
{

    /// <summary>
    /// The port of "OCMFComposite.tests.ts" of ChargyCore.TS: every signature
    /// algorithm of OCMF, signed with the primitives of BouncyCastle and not with
    /// the code under test, and checked from the container to the report.
    /// </summary>
    [TestFixture]
    public class OCMFAlgorithmTests : AChargyTests
    {

        #region Data

        private const String Fixture = "POISession/completed-session-with-evse-proof.chargy";

        private static readonly JObject  sample  = ChargyLib.ParseJSON(ReadTextFixture(Fixture));
        private static readonly JObject  meta    = ChargyLib.ParseJSON(ReadTextFixture("POISession/provenance.json"));
        private static readonly String   begin   = sample["ocmfBegin"]!.Value<String>()!.Split('|')[1];
        private static readonly String   end     = sample["ocmfEnd"]!.  Value<String>()!.Split('|')[1];

        private static readonly String[] Composites = [
            "MLDSA44-Ed25519-SHA512", "MLDSA65-Ed25519-SHA512", "MLDSA87-Ed448-SHAKE256", "MLDSA65-ECDSA-P384-SHA512", "MLDSA87-ECDSA-P384-SHA512"
        ];

        private static readonly String[] Algorithms = [
            "ECDSA-secp192k1-SHA256", "ECDSA-secp192r1-SHA256", "ECDSA-secp256k1-SHA256", "ECDSA-secp256r1-SHA256",
            "ECDSA-secp384r1-SHA384", "ECDSA-secp521r1-SHA512", "EdDSA-Ed25519", "EdDSA-Ed448", "ML-DSA-44", "ML-DSA-65", "ML-DSA-87",
            .. Composites
        ];

        #endregion

        #region (private) Signer(Algorithm)

        /// <summary>
        /// A new key as meters state it — an SPKI, or the raw key of ML-DSA and of a
        /// composite — and the function that signs a payload with it.
        /// </summary>
        /// <param name="Algorithm">The name of an OCMF signature algorithm.</param>
        internal static (Byte[] Key, Func<String, Byte[]> Sign) Signer(String Algorithm)
        {

            static Byte[] With(ISigner signer, ICipherParameters key, Byte[] message)
            {
                signer.Init(true, key);
                signer.BlockUpdate(message, 0, message.Length);
                return signer.GenerateSignature();
            }

            (Byte[] Key, Func<Byte[], Byte[]?, Byte[]> Sign) PostQuantum()
            {
                var parameters  = Algorithm.Contains("87") ? MLDsaParameters.ml_dsa_87 : Algorithm.Contains("65") ? MLDsaParameters.ml_dsa_65 : MLDsaParameters.ml_dsa_44;
                var generator   = new MLDsaKeyPairGenerator();
                generator.Init(new MLDsaKeyGenerationParameters(new SecureRandom(), parameters));
                var pair        = generator.GenerateKeyPair();
                return (((MLDsaPublicKeyParameters) pair.Public).GetEncoded(),
                        (message, context) => With(new MLDsaSigner(parameters, deterministic: false),
                                                   context is null ? pair.Private : new ParametersWithContext(pair.Private, context),
                                                   message));
            }

            (Byte[] Key, Func<Byte[], Byte[]> Sign) Classical()
            {

                if (Algorithm.Contains("Ed448"))
                {
                    var key = new Ed448PrivateKeyParameters(new SecureRandom());
                    return (SubjectPublicKeyInfoFactory.CreateSubjectPublicKeyInfo(key.GeneratePublicKey()).GetDerEncoded(),
                            message => With(new Ed448Signer([]), key, message));
                }

                if (Algorithm.Contains("Ed25519"))
                {
                    var key = new Ed25519PrivateKeyParameters(new SecureRandom());
                    return (SubjectPublicKeyInfoFactory.CreateSubjectPublicKeyInfo(key.GeneratePublicKey()).GetDerEncoded(),
                            message => With(new Ed25519Signer(), key, message));
                }

                var curve  = Algorithm.Contains("P384") ? "secp384r1" : Algorithm.Split('-')[1];
                var hash   = curve switch { "secp384r1" => "SHA384", "secp521r1" => "SHA512", _ => "SHA256" };
                var pair   = OCMFTestSigner.NewKeyPair(curve);
                return (Convert.FromHexString(OCMFTestSigner.PublicKeyHEX(pair)),
                        message => With(SignerUtilities.GetSigner(hash + "withECDSA"), pair.Private, message));

            }

            if (Algorithm.StartsWith("ML-DSA-"))
            {
                var pure = PostQuantum();
                return (pure.Key, text => pure.Sign(Encoding.UTF8.GetBytes(text), null));
            }

            var classical = Classical();

            if (!Algorithm.StartsWith("MLDSA"))
                return (classical.Key, text => classical.Sign(Encoding.UTF8.GetBytes(text)));

            var pq     = PostQuantum();
            var label  = Encoding.ASCII.GetBytes("COMPSIG-" + Algorithm);
            var size   = Algorithm.Contains("P384") ? 97 : Algorithm.Contains("Ed448") ? 57 : 32;

            return ([ .. pq.Key, .. classical.Key[^size..] ],
                    text => {
                        Byte[] message = Encoding.UTF8.GetBytes(text);
                        var    digest  = new Byte[64];
                        if (Algorithm.EndsWith("SHAKE256"))
                        {
                            var shake = new ShakeDigest(256);
                            shake.BlockUpdate(message, 0, message.Length);
                            shake.OutputFinal(digest, 0, digest.Length);
                        }
                        else
                            digest = SHA512.HashData(message);
                        Byte[] representative = [ .. "CompositeAlgorithmSignatures2025"u8, .. label, 0, .. digest ];
                        return [ .. pq.Sign(representative, label), .. classical.Sign(representative) ];
                    });

        }

        #endregion

        #region (private) Wire / Status

        private static String Wire(String Payload, String Algorithm, Byte[] Signature, String Encoding = "hex")
            => "OCMF|" + Payload + "|" + new JObject(
                   new JProperty("SA", Algorithm),
                   new JProperty("SE", Encoding),
                   new JProperty("SD", Encoding == "base64" ? Convert.ToBase64String(Signature) : Convert.ToHexStringLower(Signature))
               ).ToString(Formatting.None);

        private static VerificationResult? Status(String Text, Byte[] Key)
            => (new OCMFFormat(I18NDictionary.Default()).TryParse([ Text ], Convert.ToHexStringLower(Key), "hex", null) as ChargeTransparencyRecord)?.
                   ChargingSessions.Single().Measurements[0].Values[0].Result?.Status;

        #endregion


        #region A composite signature is valid only as a whole

        [TestCaseSource(nameof(Composites))]
        public void BothComponentsSignTheOriginalPayload(String Algorithm)
        {

            var (key, sign)  = Signer(Algorithm);
            var signature    = sign(begin);

            Assert.That(Status(Wire(begin, Algorithm, signature),                          key), Is.EqualTo(VerificationResult.ValidSignature));
            Assert.That(Status(Wire(begin, Algorithm, signature, "base64"),                key), Is.EqualTo(VerificationResult.ValidSignature));

            Assert.Multiple(() => {

                Assert.That(Status(Wire(begin, Algorithm, signature, "invalid"),               key), Is.Not.EqualTo(VerificationResult.ValidSignature), "encoding");
                Assert.That(Status(Wire(begin.Replace("1000", "1001"), Algorithm, signature),  key), Is.Not.EqualTo(VerificationResult.ValidSignature), "payload");
                Assert.That(Status(Wire(begin, Algorithm, signature[..^1]),                    key), Is.Not.EqualTo(VerificationResult.ValidSignature), "truncated");
                Assert.That(Status(Wire(begin, Algorithm, [ .. signature, 0 ]),                key), Is.Not.EqualTo(VerificationResult.ValidSignature), "extended");
                Assert.That(Status(Wire(begin, Algorithm, signature),                     key[1..]), Is.Not.EqualTo(VerificationResult.ValidSignature), "key");

                foreach (var position in new[] { 0, signature.Length - 1 })
                {
                    Byte[] changed = [ .. signature ];
                    changed[position] ^= 1;
                    Assert.That(Status(Wire(begin, Algorithm, changed), key), Is.Not.EqualTo(VerificationResult.ValidSignature), $"byte {position}");
                }

            });

        }

        /// <summary>
        /// A composite signature without its quantum safe half is no signature of the
        /// other algorithm: the classical half signs another message.
        /// </summary>
        [Test]
        public void TheClassicalHalfAloneIsNoEdDSASignature()
        {

            const String algorithm  = "MLDSA44-Ed25519-SHA512";
            var (key, sign)         = Signer(algorithm);
            var signature           = sign(begin);

            Assert.That(Status(Wire(begin, algorithm,       signature),          key),          Is.EqualTo(VerificationResult.ValidSignature));
            Assert.That(Status(Wire(begin, "EdDSA-Ed25519", signature[^64..]),   key[^32..]),   Is.EqualTo(VerificationResult.InvalidSignature));
            Assert.That(Status(Wire(begin, "ML-DSA-44",     signature[..^64]),   key[..^32]),   Is.EqualTo(VerificationResult.InvalidSignature));

        }

        #endregion

        #region From the container to the report

        [TestCaseSource(nameof(Algorithms))]
        public async Task EveryAlgorithmIsCheckedFromTheContainerToTheReport(String Algorithm)
        {

            var (key, sign)  = Signer(Algorithm);
            var name         = Algorithm.StartsWith("ECDSA-secp") ? Algorithm[..Algorithm.LastIndexOf('-')] : Algorithm;
            var spki         = Convert.FromHexString(OCMFKeyProfiles.Resolve(name, Convert.ToHexString(key), [ "hex" ])!.Spki);
            var id           = Convert.ToHexStringLower(SHA256.HashData(spki));
            var at           = ChargyLib.ParseUTC(meta["generatedAt"]!.Value<String>()!);

            var container    = (JObject) sample.DeepClone();
            container["publicKey"]  = Convert.ToBase64String(spki);
            container["ocmfBegin"]  = Wire(begin, Algorithm, sign(begin));
            container["ocmfEnd"]    = Wire(end,   Algorithm, sign(end));

            var binding      = new MeterKeyBinding(
                                   EVSEId:             meta["evseId"]!.Value<String>()!,
                                   ChargingStationId:  "station",
                                   MeterId:            "meter",
                                   MeterSerialNumber:  meta["meterSerial"]!.Value<String>()!,
                                   Key:                new AuthorizedMeterKey(id, "sha256-spki", id, Convert.ToHexStringLower(spki), [ "SubjectPublicKeyInfo", "DER", "hex" ], name),
                                   Evidence:           new MeterKeyBindingEvidence(
                                                           at, at.AddMilliseconds(1), MeterKeyAssociation.HistoricalAttestation,
                                                           "test", "test", "test", 1, "test", "test",
                                                           MeasurementTimes: [ ChargyLib.ParseUTC(meta["begin"]!.Value<String>()!), ChargyLib.ParseUTC(meta["end"]!.Value<String>()!) ]
                                                       )
                               );

            async Task<JToken> Session(JObject Container)
                => (await Audit.VerificationReport.Create([ new FileInfo("test.chargy", Encoding.UTF8.GetBytes(Container.ToString(Formatting.None))) ],
                                                          ValidationRules.Default,
                                                          trust: new MeterTrustPolicy(MeterKeyAssociation.HistoricalAttestation, at, [ binding ]))).
                       ToJSON()["sessions"]!.Single();

            var session      = await Session(container);

            Assert.Multiple(() => {
                Assert.That((String?) session["dimensions"]!["signature"],                                                     Is.EqualTo("valid"));
                Assert.That((String?) session["dimensions"]!["keyTrust"],                                                      Is.EqualTo("verified"));
                Assert.That((String?) session["dimensions"]!["keyEvidence"]!["documents"]![0]!["sources"]![0]!["spkiSha256"],  Is.EqualTo(id));
                Assert.That((String?) session["measurements"]![0]!["readings"]![0]!["ocmf"]!["signatureAlgorithm"],            Is.EqualTo(Algorithm));
            });

            container["ocmfEnd"] = container["ocmfEnd"]!.Value<String>()!.Replace("1011", "1012");
            var changed      = await Session(container);
            Assert.That((String?) changed["dimensions"]!["signature"],  Is.Not.EqualTo("valid"));
            Assert.That((String?) changed["dimensions"]!["keyTrust"],   Is.EqualTo("invalid-signature"));

        }

        #endregion

        #region A changed reading, a changed key

        [TestCaseSource(nameof(Algorithms))]
        public void ADocumentIsValidOnlyWithItsOwnKeyAndPayload(String Algorithm)
        {

            var (key, sign)   = Signer(Algorithm);
            var (foreign, _)  = Signer(Algorithm);
            var signed        = Wire(begin, Algorithm, sign(begin));

            Assert.That(Status(signed,                            key),      Is.EqualTo(VerificationResult.ValidSignature));
            Assert.That(Status(signed.Replace("1000", "1001"),    key),      Is.EqualTo(VerificationResult.InvalidSignature));
            Assert.That(Status(signed,                            foreign),  Is.EqualTo(VerificationResult.InvalidSignature));

        }

        /// <summary>A key that is no key of its algorithm never leads to a valid signature, and never to an exception.</summary>
        [TestCase("EdDSA-Ed25519")]
        [TestCase("EdDSA-Ed448")]
        [TestCase("ML-DSA-44")]
        public void AMalformedRawKeyIsNoKey(String Algorithm)
        {

            var (key, sign)  = Signer(Algorithm);
            var signed       = Wire(begin, Algorithm, sign(begin));
            var hex          = Convert.ToHexStringLower(key);
            var format       = new OCMFFormat(I18NDictionary.Default());

            foreach (var (value, encoding) in new (String, String)[] {
                         ("abc",                                   "hex"),
                         ("01020304",                              "hex"),
                         ("",                                      "hex"),
                         (hex[2..],                                "hex"),
                         (hex + "00",                              "hex"),
                         (new String('0', hex.Length),             "hex"),
                         ("{\"x\":\"01\",\"y\":\"02\"}",           "json")
                     })
            {
                var record = (ChargeTransparencyRecord) format.TryParse([ signed ], value, encoding, null);
                Assert.That(record.ChargingSessions.Single().Measurements[0].Values[0].Result?.Status,
                            Is.Not.EqualTo(VerificationResult.ValidSignature).And.Not.Null, $"'{value}' as {encoding}");
            }

        }

        #endregion

    }

}
