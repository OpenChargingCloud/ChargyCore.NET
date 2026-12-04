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

using System.Text.RegularExpressions;

using cloud.charging.open.chargy.Crypto;

#endregion

namespace cloud.charging.open.chargy.tests
{

    /// <summary>
    /// Tests for the strict ASN.1 DER decoder, ported from ASN1.tests.ts and the
    /// DER part of CoreBranchCoverage.tests.ts of ChargyCore.TS 0946b61.
    ///
    /// The point of a strict decoder is the inputs it refuses. BouncyCastle reads
    /// BER and would accept most of them, each as a second spelling of a key or a
    /// signature; so every case below is one such spelling, and the expected
    /// message is the one ChargyCore.TS gives, so that a report from either
    /// implementation names the same reason.
    /// </summary>
    [TestFixture]
    public class ASN1DERTests
    {

        #region (private, static) Bytes(Hex) / ExpectFailure(...)

        private static Byte[] Bytes(String Hex)

            => Convert.FromHexString(Hex.Replace(" ", ""));

        private static void ExpectSPKIFailure(String Hex, String Pattern)
        {

            var exception = Assert.Throws<FormatException>(() => ASN1DER.DecodeSubjectPublicKeyInfo(Bytes(Hex)), Hex);

            Assert.That(Regex.IsMatch(exception!.Message, Pattern, RegexOptions.IgnoreCase),  Is.True,
                        $"'{Hex}' failed with '{exception.Message}', expected /{Pattern}/i");

        }

        private static void ExpectSignatureFailure(String Hex, String Pattern)
        {

            var exception = Assert.Throws<FormatException>(() => ASN1DER.DecodeECDSASignature(Bytes(Hex)), Hex);

            Assert.That(Regex.IsMatch(exception!.Message, Pattern, RegexOptions.IgnoreCase),  Is.True,
                        $"'{Hex}' failed with '{exception.Message}', expected /{Pattern}/i");

        }

        #endregion


        #region Decodes_a_standard_P256_SubjectPublicKeyInfo()

        [Test]
        public void Decodes_a_standard_P256_SubjectPublicKeyInfo()
        {

            var decoded = ASN1DER.DecodeSubjectPublicKeyInfo(Bytes(
                              "3059301306072a8648ce3d020106082a8648ce3d030107034200" +
                              "04" + String.Concat(Enumerable.Repeat("11", 32)) + String.Concat(Enumerable.Repeat("22", 32))
                          ));

            Assert.Multiple(() => {
                Assert.That(decoded.AlgorithmOID,      Is.EqualTo("1.2.840.10045.2.1"));
                Assert.That(decoded.ParameterOID,      Is.EqualTo("1.2.840.10045.3.1.7"));
                Assert.That(decoded.OIDs,              Is.EqualTo(new[] { "1.2.840.10045.2.1", "1.2.840.10045.3.1.7" }));
                Assert.That(decoded.UnusedBits,        Is.EqualTo(0));
                Assert.That(decoded.PublicKey.Length,  Is.EqualTo(65));
                Assert.That(decoded.PublicKey[0],      Is.EqualTo(0x04));
            });

        }

        #endregion

        #region Decodes_an_Ed25519_SubjectPublicKeyInfo_without_parameter_OID()

        [Test]
        public void Decodes_an_Ed25519_SubjectPublicKeyInfo_without_parameter_OID()
        {

            var decoded = ASN1DER.DecodeSubjectPublicKeyInfo(Bytes("302a300506032b6570032100" + String.Concat(Enumerable.Repeat("ab", 32))));

            Assert.Multiple(() => {
                Assert.That(decoded.AlgorithmOID,      Is.EqualTo("1.3.101.112"));
                Assert.That(decoded.ParameterOID,      Is.Null);
                Assert.That(decoded.OIDs,              Is.EqualTo(new[] { "1.3.101.112" }));
                Assert.That(decoded.PublicKey.Length,  Is.EqualTo(32));
            });

        }

        #endregion

        #region Rejects_SPKI_with_trailing_bytes_unused_bits_or_non_minimal_length()

        [Test]
        public void Rejects_SPKI_with_trailing_bytes_unused_bits_or_non_minimal_length()
        {

            var key = String.Concat(Enumerable.Repeat("ab", 32));

            ExpectSPKIFailure("302a300506032b6570032100"   + key + "00",  "trailing");
            ExpectSPKIFailure("302a300506032b6570032101"   + key,         "unused bits");
            ExpectSPKIFailure("30812a300506032b6570032100" + key,         "non-minimal");

        }

        #endregion

        #region Rejects_malformed_DER_lengths_and_truncated_elements()

        [TestCase("",                      "Truncated")]
        [TestCase("30",                    "Truncated")]
        [TestCase("30 80",                 "Unsupported")]
        [TestCase("30 85 01 02 03 04 05",  "Unsupported")]
        [TestCase("30 81",                 "Truncated")]
        [TestCase("30 81 00",              "Non-minimal")]
        [TestCase("30 82 01",              "Truncated")]
        [TestCase("30 81 7f",              "Non-minimal")]
        [TestCase("30 05 01 02",           "Truncated")]
        public void Rejects_malformed_DER_lengths_and_truncated_elements(String Hex, String Pattern)

            => ExpectSPKIFailure(Hex, Pattern);

        #endregion

        #region Rejects_malformed_SubjectPublicKeyInfo_structures_and_OIDs()

        [TestCase("02 01 01",                                           "SEQUENCE")]
        [TestCase("30 00 00",                                           "trailing data")]
        [TestCase("30 03 02 01 01",                                     "AlgorithmIdentifier")]
        [TestCase("30 05 30 03 02 01 01",                               "OBJECT IDENTIFIER")]
        [TestCase("30 04 30 02 06 00",                                  "Empty ASN.1 OBJECT IDENTIFIER")]
        [TestCase("30 06 30 04 06 02 80 01",                            "Non-minimal")]
        [TestCase("30 05 30 03 06 01 81",                               "Truncated")]
        [TestCase("30 0f 30 0d 06 0b 81 ff ff ff ff ff ff ff ff ff 01", "overflow")]
        [TestCase("30 0a 30 08 06 02 2a 01 05 00 05 00",                "trailing parameters")]
        [TestCase("30 09 30 07 06 02 2a 01 02 01 01",                   "Unsupported AlgorithmIdentifier parameter")]
        [TestCase("30 09 30 07 06 02 2a 01 05 01 00",                   "Unsupported AlgorithmIdentifier parameter")]
        [TestCase("30 09 30 04 06 02 2a 01 04 01 00",                   "BIT STRING")]
        [TestCase("30 0c 30 04 06 02 2a 01 03 02 00 aa 05 00",          "trailing fields")]
        [TestCase("30 08 30 04 06 02 2a 01 03 00",                      "BIT STRING is empty")]
        [TestCase("30 0a 30 04 06 02 2a 01 03 02 01 aa",                "unused bits")]
        [TestCase("30 09 30 04 06 02 2a 01 03 01 00",                   "no key material")]
        public void Rejects_malformed_SubjectPublicKeyInfo_structures_and_OIDs(String Hex, String Pattern)

            => ExpectSPKIFailure(Hex, Pattern);

        #endregion

        #region Decodes_long_form_lengths_and_the_first_OID_arcs()

        [Test]
        public void Decodes_long_form_lengths_and_the_first_OID_arcs()
        {

            // A BIT STRING of 131 bytes needs the long form, and so does the
            // SEQUENCE around it.
            var keyMaterial  = Enumerable.Repeat((Byte) 0xab, 130).ToArray();
            var algorithm    = Bytes("30 06 06 02 01 02 05 00");
            var bitString    = (Byte) (keyMaterial.Length + 1);
            var outerLength  = (Byte) (algorithm.Length + 3 + bitString);

            Byte[] spki      = [ 0x30, 0x81, outerLength, .. algorithm, 0x03, 0x81, bitString, 0x00, .. keyMaterial ];

            var arc0 = ASN1DER.DecodeSubjectPublicKeyInfo(spki);
            var arc2 = ASN1DER.DecodeSubjectPublicKeyInfo(Bytes("30 0a 30 04 06 02 58 03 03 02 00 ff"));

            Assert.Multiple(() => {
                Assert.That(arc0.AlgorithmOID,      Is.EqualTo("0.1.2"));
                Assert.That(arc0.ParameterOID,      Is.Null);
                Assert.That(arc0.PublicKey.Length,  Is.EqualTo(130));
                Assert.That(arc2.AlgorithmOID,      Is.EqualTo("2.8.3"));
            });

        }

        #endregion

        #region Explicit_curve_parameters_are_only_taken_when_asked_for()

        /// <summary>
        /// ChargyCore.TS refuses explicit domain parameters outright. This port
        /// accepts them for a public key file — as long as they turn out to be a
        /// curve it knows (see PublicKeyParser) — but never for an OCMF key, which
        /// has to name its curve.
        /// </summary>
        [Test]
        public void Explicit_curve_parameters_are_only_taken_when_asked_for()
        {

            var spki = Bytes("30 0c 30 06 06 02 2a 01 30 00 03 02 00 ff");

            Assert.Multiple(() => {

                Assert.That(() => ASN1DER.DecodeSubjectPublicKeyInfo(spki),
                            Throws.InstanceOf<FormatException>().With.Message.Contains("Unsupported AlgorithmIdentifier parameter"));

                var decoded = ASN1DER.DecodeSubjectPublicKeyInfo(spki, AllowExplicitParameters: true);

                Assert.That(decoded.ParameterOID,        Is.Null);
                Assert.That(decoded.ExplicitParameters,  Is.EqualTo(Bytes("30 00")));

            });

        }

        #endregion

        #region Decodes_a_valid_DER_ECDSA_signature()

        [Test]
        public void Decodes_a_valid_DER_ECDSA_signature()
        {

            var signature = ASN1DER.DecodeECDSASignature(Bytes("300702010102020080"));
            var minimal   = ASN1DER.DecodeECDSASignature(Bytes("30 08 02 02 00 81 02 02 00 ff"));

            Assert.Multiple(() => {
                Assert.That(signature.R.IntValue,  Is.EqualTo(1));
                Assert.That(signature.S.IntValue,  Is.EqualTo(0x80));
                Assert.That(signature.RHex,        Is.EqualTo("1"));
                Assert.That(signature.SHex,        Is.EqualTo("80"));
                Assert.That(minimal.R.IntValue,    Is.EqualTo(0x81));
                Assert.That(minimal.S.IntValue,    Is.EqualTo(0xff));
            });

        }

        #endregion

        #region Rejects_malformed_ECDSA_DER_signatures()

        [TestCase("3006020180020101",                  "negative")]
        [TestCase("3006020100020101",                  "positive")]
        [TestCase("300702020001020101",                "non-minimal")]
        [TestCase("3006020101020101ff",                "trailing")]
        [TestCase("02 01 01",                          "SEQUENCE")]
        [TestCase("30 06 02 01 01 02 01 02 00",        "trailing data")]
        [TestCase("30 06 04 01 01 02 01 02",           "INTEGER r")]
        [TestCase("30 06 02 01 01 04 01 02",           "INTEGER s")]
        [TestCase("30 09 02 01 01 02 01 02 02 01 03",  "trailing fields")]
        [TestCase("30 05 02 00 02 01 01",              "Empty ASN.1 DER INTEGER")]
        [TestCase("30 06 02 01 80 02 01 01",           "Negative ASN.1 DER INTEGER")]
        [TestCase("30 07 02 02 00 7f 02 01 01",        "Non-minimal ASN.1 DER INTEGER")]
        [TestCase("30 06 02 01 00 02 01 01",           "strictly positive")]
        public void Rejects_malformed_ECDSA_DER_signatures(String Hex, String Pattern)

            => ExpectSignatureFailure(Hex, Pattern);

        #endregion

        #region Seeded_random_and_mutated_DER_never_fails_with_anything_but_a_FormatException()

        /// <summary>
        /// 500 seeded inputs, half of them bit flips of a valid P-256 key, half
        /// random bytes, each paired with a mutated signature (the seeded fuzzing
        /// of AdversarialSecurity.tests.ts, with the same generator and seed).
        ///
        /// Whatever the input, the decoders either decode it or refuse it with a
        /// FormatException. An IndexOutOfRangeException or an OverflowException
        /// would be a bug in the decoder that a crafted record could reach.
        /// </summary>
        [Test]
        public void Seeded_random_and_mutated_DER_never_fails_with_anything_but_a_FormatException()
        {

            var random     = Mulberry32(0xc4a26101);
            var validSPKI  = Bytes("3059301306072a8648ce3d020106082a8648ce3d03010703420004" + String.Concat(Enumerable.Repeat("11", 64)));
            var validSig   = Bytes("3006020101020101");

            for (var i = 0; i < 500; i++)
            {

                var useMutation  = i % 2 == 0;
                var length       = useMutation ? validSPKI.Length : (Int32) Math.Floor(random() * 140);
                var bytes        = new Byte[length];

                if (useMutation)
                {

                    validSPKI.CopyTo(bytes, 0);

                    var flips = 1 + (Int32) Math.Floor(random() * 4);

                    for (var flip = 0; flip < flips; flip++)
                    {
                        var position = (Int32) Math.Floor(random() * bytes.Length);
                        bytes[position] ^= (Byte) (1 + (Int32) Math.Floor(random() * 255));
                    }

                }
                else
                    for (var b = 0; b < length; b++)
                        bytes[b] = (Byte) Math.Floor(random() * 256);

                try
                {
                    Assert.That(ASN1DER.DecodeSubjectPublicKeyInfo(bytes).PublicKey,  Is.Not.Empty);
                }
                catch (FormatException)
                { }

                var signature          = validSig.ToArray();
                var signaturePosition  = (Int32) Math.Floor(random() * signature.Length);
                signature[signaturePosition] ^= (Byte) (1 + (Int32) Math.Floor(random() * 255));

                try
                {
                    var decoded = ASN1DER.DecodeECDSASignature(signature);
                    Assert.That(decoded.RHex,  Is.Not.Empty);
                    Assert.That(decoded.SHex,  Is.Not.Empty);
                }
                catch (FormatException)
                { }

            }

        }

        #endregion


        #region (internal, static) Mulberry32(Seed)

        /// <summary>
        /// The Mulberry32 generator of the ChargyCore.TS fuzz tests: the same seed
        /// yields the same sequence of doubles in [0, 1) as there, because every
        /// step is the same arithmetic modulo 2^32.
        /// </summary>
        /// <param name="Seed">The seed.</param>
        internal static Func<Double> Mulberry32(UInt32 Seed)
        {

            var state = Seed;

            return () => {

                unchecked
                {
                    state += 0x6d2b79f5;
                    var t = (state ^ (state >> 15)) * (1 | state);
                    t     = (t + ((t ^ (t >> 7)) * (61 | t))) ^ t;
                    return (t ^ (t >> 14)) / 4294967296.0;
                }

            };

        }

        #endregion

    }

}
