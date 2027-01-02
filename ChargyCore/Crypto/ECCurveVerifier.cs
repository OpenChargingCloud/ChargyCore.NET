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

using System.Globalization;

#endregion

namespace cloud.charging.open.chargy.Crypto
{

    /// <summary>
    /// One named elliptic curve, with everything needed to turn the public key of
    /// a charge transparency record into something that can verify a signature.
    ///
    /// Every method here fails softly: a key that does not parse yields null
    /// rather than an exception, because a record can offer several candidate
    /// keys and Chargy tries them in turn.
    /// </summary>
    /// <param name="CurveName">The SEC name of the curve.</param>
    /// <param name="HashName">The hash the meters on this curve use.</param>
    public class ECCurveVerifier(String  CurveName,
                                 String  HashName)
    {

        #region Data

        /// <summary>
        /// NIST/ANSI X9.62 secp192r1, used by the EMH and GDF energy meters.
        /// </summary>
        public static readonly ECCurveVerifier secp192r1  = new ("secp192r1", "SHA-256");

        /// <summary>
        /// Koblitz curve secp192k1, named by OCMF.
        /// </summary>
        public static readonly ECCurveVerifier secp192k1  = new ("secp192k1", "SHA-256");

        /// <summary>
        /// Koblitz curve secp224k1, used by the legacy ChargePoint and Alfen data.
        /// </summary>
        public static readonly ECCurveVerifier secp224k1  = new ("secp224k1", "SHA-256");

        /// <summary>
        /// Koblitz curve secp256k1.
        /// </summary>
        public static readonly ECCurveVerifier secp256k1  = new ("secp256k1", "SHA-256");

        /// <summary>
        /// NIST/ANSI X9.62 secp256r1, also known as P-256.
        /// </summary>
        public static readonly ECCurveVerifier secp256r1  = new ("secp256r1", "SHA-256");

        /// <summary>
        /// NIST/ANSI X9.62 secp384r1, also known as P-384.
        /// </summary>
        public static readonly ECCurveVerifier secp384r1  = new ("secp384r1", "SHA-384");

        /// <summary>
        /// NIST/ANSI X9.62 secp521r1, also known as P-521.
        /// </summary>
        public static readonly ECCurveVerifier secp521r1  = new ("secp521r1", "SHA-512");

        /// <summary>
        /// RFC 5639 brainpoolP256r1, which OCMF names "brainpool256r1".
        ///
        /// A curve of the same size as secp256r1 but with verifiably pseudo-random
        /// parameters, which is why German and European equipment reaches for it.
        /// </summary>
        public static readonly ECCurveVerifier brainpoolP256r1  = new ("brainpoolP256r1", "SHA-256");

        /// <summary>
        /// RFC 5639 brainpoolP384r1, which OCMF names "brainpool384r1".
        /// </summary>
        public static readonly ECCurveVerifier brainpoolP384r1  = new ("brainpoolP384r1", "SHA-384");

        #endregion

        #region Properties

        /// <summary>
        /// The SEC name of the curve.
        /// </summary>
        public String                CurveName    { get; } = CurveName;

        /// <summary>
        /// The signature suite doing the actual work.
        /// </summary>
        public ECDSASignatureSuite   Suite        { get; } = new (CurveName, CurveName, HashName);

        /// <summary>
        /// The length of one point coordinate in bytes.
        /// </summary>
        public Int32                 CoordinateLength
            => Suite.CoordinateLength;

        /// <summary>
        /// The length of one signature scalar in bytes.
        /// </summary>
        public Int32                 ScalarLength
            => Suite.ScalarLength;

        #endregion


        #region (static) Get(Curve)

        /// <summary>
        /// The verifier of the given curve.
        /// </summary>
        /// <param name="Curve">An elliptic curve.</param>
        public static ECCurveVerifier Get(ECCurve Curve)

            => Curve switch {
                   ECCurve.secp192r1  => secp192r1,
                   ECCurve.secp224k1  => secp224k1,
                   ECCurve.secp256k1  => secp256k1,
                   ECCurve.secp384r1  => secp384r1,
                   ECCurve.secp521r1  => secp521r1,
                   _                  => secp256r1
               };

        #endregion

        #region (static) TryGet(CurveName)

        /// <summary>
        /// The verifier of the given curve, or null when it is unknown.
        ///
        /// A curve reaches this by many names. Charge transparency records spell
        /// it the SEC way, PEM files carry the ANSI X9.62 name, NIST calls the
        /// same curves P-256 and friends, and Chargy's own key parser names a key
        /// after the *algorithm* it belongs to. All of them are accepted, because
        /// which spelling a file happened to use says nothing about the curve.
        ///
        /// The brainpool curves are the sharpest case of that: OCMF writes
        /// "brainpool256r1" while RFC 5639, BouncyCastle and the object identifier
        /// registry all write "brainpoolP256r1". One dropped letter, and a
        /// perfectly checkable charging session would go unverified.
        /// </summary>
        /// <param name="CurveName">The name of an elliptic curve, or of an algorithm on one.</param>
        public static ECCurveVerifier? TryGet(String? CurveName)

            => CurveName?.Trim().ToLowerInvariant() switch {

                   "secp192k1"                                                       => secp192k1,
                   "secp192r1" or "p192" or "p-192" or "prime192v1"                  => secp192r1,
                   "secp224k1"                                                       => secp224k1,
                   "secp256k1" or "ecdsa-secp256k1"                                  => secp256k1,
                   "secp256r1" or "p256" or "p-256" or "prime256v1" or "ecdsa-p256"  => secp256r1,
                   "secp384r1" or "p384" or "p-384" or "ecdsa-p384"                  => secp384r1,
                   "secp521r1" or "p521" or "p-521" or "ecdsa-p521"                  => secp521r1,

                   "brainpool256r1" or "brainpoolp256r1"                             => brainpoolP256r1,
                   "brainpool384r1" or "brainpoolp384r1"                             => brainpoolP384r1,

                   _                                                                 => null

               };

        #endregion


        #region ParsePublicKey(PublicKeyHEX)

        /// <summary>
        /// The given hexadecimal public key as a key on this curve, or null when
        /// it is not a point on it.
        ///
        /// A key of exactly two coordinates without the SEC1 prefix gets the
        /// uncompressed marker 0x04 prepended, which is how several charge
        /// transparency data formats write it.
        /// </summary>
        /// <param name="PublicKeyHEX">A public key, hexadecimal.</param>
        public ECVerificationKey? ParsePublicKey(String? PublicKeyHEX)
        {

            if (PublicKeyHEX is null)
                return null;

            var bytes = TryParseHex(PublicKeyHEX);

            if (bytes is null)
                return null;

            if (bytes.Length == 2 * CoordinateLength)
                bytes = [ 0x04, .. bytes ];

            return Suite.IsValidPublicKey(bytes)
                       ? new ECVerificationKey(this, bytes)
                       : null;

        }

        #endregion

        #region (internal) IsUncompressed(PublicKeyHEX)

        /// <summary>
        /// Whether the text has the form of an uncompressed point of this curve. That
        /// does not mean that it is one.
        /// </summary>
        /// <param name="PublicKeyHEX">A public key, hexadecimal.</param>
        internal Boolean IsUncompressed(String? PublicKeyHEX)

            => PublicKeyHEX is not null                     &&
               TryParseHex(PublicKeyHEX) is [ 0x04, .. ] bytes &&
               bytes.Length == 1 + 2 * CoordinateLength;

        #endregion

        #region ParsePublicKey(X, Y)

        /// <summary>
        /// The given pair of coordinates as a key on this curve, or null when it
        /// is not a point on it.
        /// </summary>
        /// <param name="X">The x coordinate, hexadecimal.</param>
        /// <param name="Y">The y coordinate, hexadecimal.</param>
        public ECVerificationKey? ParsePublicKey(String? X, String? Y)
        {

            if (X is null || Y is null)
                return null;

            var x = TryParseHex(X);
            var y = TryParseHex(Y);

            if (x is null || y is null ||
                x.Length > CoordinateLength ||
                y.Length > CoordinateLength)
            {
                return null;
            }

            var bytes = new Byte[1 + 2 * CoordinateLength];

            bytes[0] = 0x04;
            x.CopyTo(bytes, 1                    + CoordinateLength - x.Length);
            y.CopyTo(bytes, 1 + CoordinateLength + CoordinateLength - y.Length);

            return Suite.IsValidPublicKey(bytes)
                       ? new ECVerificationKey(this, bytes)
                       : null;

        }

        #endregion

        #region (internal) TryEncodeCompactSignature(R, S)

        /// <summary>
        /// The given hexadecimal r and s as a compact signature, or null when
        /// either does not fit this curve.
        /// </summary>
        internal Byte[]? TryEncodeCompactSignature(String R, String S)
        {

            var r = TryParseHex(R);
            var s = TryParseHex(S);

            if (r is null || s is null ||
                r.Length > ScalarLength ||
                s.Length > ScalarLength)
            {
                return null;
            }

            var signature = new Byte[2 * ScalarLength];

            r.CopyTo(signature,                ScalarLength - r.Length);
            s.CopyTo(signature, ScalarLength + ScalarLength - s.Length);

            return signature;

        }

        #endregion

        #region (static) TryDecodeDERSignature(Signature)

        /// <summary>
        /// Take the two integers apart that a DER encoded ECDSA signature holds.
        ///
        /// Several data formats carry the DER blob but show an EV driver the r
        /// and s separately, so both forms are needed. The values are returned
        /// without a sign byte and without leading zeroes, which is how every
        /// charge transparency format writes them.
        ///
        /// Only canonical DER is taken apart (see <see cref="ASN1DER"/>): a length
        /// with a leading zero, an integer with a redundant sign byte or bytes after
        /// the end would each be a second spelling of the same signature.
        /// </summary>
        /// <param name="Signature">A DER encoded ECDSA signature.</param>
        public static (String R, String S)? TryDecodeDERSignature(ReadOnlySpan<Byte> Signature)
        {

            try
            {

                var decoded = ASN1DER.DecodeECDSASignature(Signature);

                return (
                           decoded.RHex,
                           decoded.SHex
                       );

            }
            catch (FormatException)
            {
                return null;
            }

        }

        #endregion

        #region (internal) TryParseHex(Value)

        /// <summary>
        /// The given hexadecimal string as bytes, or null when it is not
        /// hexadecimal. An odd number of digits is left padded, matching the
        /// "hexToBytes()" of ChargyCore.TS.
        /// </summary>
        internal static Byte[]? TryParseHex(String? Value)
        {

            if (Value is null)
                return null;

            var hex = Value.Trim();

            if (hex.Length == 0)
                return [];

            if (hex.Length % 2 != 0)
                hex = "0" + hex;

            var bytes = new Byte[hex.Length / 2];

            for (var i = 0; i < bytes.Length; i++)
                if (!Byte.TryParse(hex.AsSpan(2 * i, 2),
                                   NumberStyles.HexNumber,
                                   CultureInfo.InvariantCulture,
                                   out bytes[i]))
                {
                    return null;
                }

            return bytes;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this curve.
        /// </summary>
        public override String ToString()

            => CurveName;

        #endregion


    }

}
