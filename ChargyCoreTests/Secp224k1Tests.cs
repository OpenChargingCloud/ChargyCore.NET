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

using Org.BouncyCastle.Asn1.Sec;
using Org.BouncyCastle.Math;

using cloud.charging.open.chargy.Crypto;

#endregion

namespace cloud.charging.open.chargy.tests
{

    /// <summary>
    /// The secp224k1 verifier of the legacy ChargePoint and Alfen data
    /// (secp224k1.tests.ts and the secp224k1 boundaries of
    /// CoreBranchCoverage.tests.ts, as of ChargyCore.TS 0946b61).
    ///
    /// ChargyCore.TS has its own implementation of this curve and throws on a
    /// signature component out of range; this port verifies through BouncyCastle
    /// and answers false. Either way, nothing verifies.
    /// </summary>
    [TestFixture]
    public class Secp224k1Tests
    {

        #region Data

        // The generator point of secp224k1, see https://www.secg.org/sec2-v2.pdf
        private static readonly BigInteger Gx          = new ("A1455B334DF099DF30FC28A169A467E9E47075A90F7E650EB6B7A45C", 16);
        private static readonly BigInteger Gy          = new ("7E089FED7FBA344282CAFBD6F7E319F7C0B0BD59E2CA4BDB556D61A5", 16);

        // 2^224 - 2^32 - 2^12 - 2^11 - 2^9 - 2^7 - 2^4 - 2^1 - 1
        private static readonly BigInteger P           = new ("FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFEFFFFE56D", 16);

        // The order of the generator.
        private static readonly BigInteger N           = new ("010000000000000000000000000001DCE8D2EC6184CAF0A971769FB1F7", 16);

        private static readonly BigInteger PrivateKey  = new ("0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF01234567", 16);
        private static readonly BigInteger Nonce       = new ("7F1E2D3C4B5A69788796A5B4C3D2E1F00F1E2D3C4B5A697887968574", 16);
        private static readonly BigInteger Hash        = new ("0BADC0FFEE0DDF00DBAADF00DDEADBEEFCAFEBABE1234567890ABCDE", 16);

        private static readonly ECCurveVerifier curve  = ECCurveVerifier.secp224k1;

        #endregion


        #region (private, static) Hex(Value) / HashBytes(Value) / SignedFixture()

        private static String Hex(BigInteger Value)
            => Value.ToString(16);

        private static Byte[] HashBytes(BigInteger Value)
        {
            var bytes  = Value.ToByteArrayUnsigned();
            var padded = new Byte[28];
            bytes.CopyTo(padded, padded.Length - bytes.Length);
            return padded;
        }

        /// <summary>
        /// A deterministic key pair plus a signature over the hash, computed with
        /// the curve arithmetic of BouncyCastle rather than with the verifier under
        /// test.
        /// </summary>
        private static (BigInteger X, BigInteger Y, BigInteger R, BigInteger S) SignedFixture()
        {

            var parameters  = SecNamedCurves.GetByName("secp224k1");
            var q           = parameters.G.Multiply(PrivateKey).Normalize();
            var r           = parameters.G.Multiply(Nonce).Normalize().AffineXCoord.ToBigInteger().Mod(N);
            var s           = Hash.Add(r.Multiply(PrivateKey)).Multiply(Nonce.ModInverse(N)).Mod(N);

            return (q.AffineXCoord.ToBigInteger(), q.AffineYCoord.ToBigInteger(), r, s);

        }

        #endregion


        [Test]
        public void The_generator_is_on_the_curve()

            => Assert.That(curve.ParsePublicKey(Hex(Gx), Hex(Gy)), Is.Not.Null);


        [Test]
        public void Points_off_the_curve_are_rejected()
        {

            Assert.Multiple(() => {

                // y^2 = x^3 + 5 does not hold for a tweaked ordinate.
                Assert.That(curve.ParsePublicKey(Hex(Gx),         Hex(Gy.Add(BigInteger.One))),  Is.Null);
                Assert.That(curve.ParsePublicKey("00",            "00"),                         Is.Null);
                Assert.That(curve.ParsePublicKey("",              ""),                           Is.Null);

                // Coordinates that are not reduced.
                Assert.That(curve.ParsePublicKey(Hex(Gx.Add(P)),  Hex(Gy)),                      Is.Null);
                Assert.That(curve.ParsePublicKey(Hex(P),          Hex(Gy)),                      Is.Null);

            });

        }


        [Test]
        public void A_valid_signature_over_a_pre_truncated_hash_verifies()
        {

            var (x, y, r, s) = SignedFixture();
            var key          = curve.ParsePublicKey(Hex(x), Hex(y));

            Assert.That(key, Is.Not.Null);
            Assert.That(key!.Verify(HashBytes(Hash), Hex(r), Hex(s)), Is.True);

        }


        [Test]
        public void A_signature_over_another_hash_does_not_verify()
        {

            var (x, y, r, s) = SignedFixture();

            Assert.That(curve.ParsePublicKey(Hex(x), Hex(y))!.Verify(HashBytes(Hash.Add(BigInteger.One)), Hex(r), Hex(s)),
                        Is.False);

        }


        [Test]
        public void An_off_curve_public_key_is_refused_before_any_computation()
        {

            var (x, y, _, _) = SignedFixture();

            Assert.That(curve.ParsePublicKey(Hex(x), Hex(y.Add(BigInteger.One))), Is.Null);

        }


        [Test]
        public void Signature_components_out_of_range_do_not_verify()
        {

            var generator = curve.ParsePublicKey(Hex(Gx), Hex(Gy))!;
            var negated   = curve.ParsePublicKey(Hex(Gx), Hex(P.Subtract(Gy)));
            var one       = HashBytes(BigInteger.One);

            Assert.Multiple(() => {

                Assert.That(generator.Verify(one,                    "0",    "1"),    Is.False);
                Assert.That(generator.Verify(one,                    "1",    "0"),    Is.False);
                Assert.That(generator.Verify(one,                    Hex(N), "1"),    Is.False);
                Assert.That(generator.Verify(one,                    "1",    Hex(N)), Is.False);
                Assert.That(generator.Verify(HashBytes(BigInteger.Zero), "1", "1"),   Is.False);

                // -G is a point on the curve, but no signature of these values.
                Assert.That(negated,                                                  Is.Not.Null);
                Assert.That(negated!.Verify(HashBytes(BigInteger.Five), "5", "7"),    Is.False);

            });

        }

    }

}
