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

namespace cloud.charging.open.chargy.Crypto
{

    /// <summary>
    /// A public key on a named elliptic curve, ready to verify the signatures of
    /// an energy meter.
    ///
    /// The energy meter formats assemble the signed buffer themselves and hash it,
    /// so verification here always works on a hash that is already computed.
    /// </summary>
    /// <param name="Curve">The curve this key lives on.</param>
    /// <param name="PublicKey">The uncompressed SEC1 encoding of the key.</param>
    public class ECVerificationKey(ECCurveVerifier  Curve,
                                   Byte[]           PublicKey)
    {

        #region Properties

        /// <summary>
        /// The curve this key lives on.
        /// </summary>
        public ECCurveVerifier  Curve        { get; } = Curve;

        /// <summary>
        /// The uncompressed SEC1 encoding of the key.
        /// </summary>
        public Byte[]           PublicKey    { get; } = PublicKey;

        #endregion


        #region Verify(Hash, Signature)

        /// <summary>
        /// Verify a signature over an already computed hash.
        /// </summary>
        /// <param name="Hash">The hash of the signed buffer.</param>
        /// <param name="Signature">The signature, DER encoded or a compact r/s pair.</param>
        public Boolean Verify(ReadOnlySpan<Byte> Hash,
                              ReadOnlySpan<Byte> Signature)

            => Verify(Hash, Signature, Encoding: null);

        #endregion

        #region (private) Verify(Hash, Signature, Encoding)

        /// <summary>
        /// Verify a signature over an already computed hash, in the given layout
        /// or, without one, in the layout its bytes suggest.
        /// </summary>
        /// <param name="Hash">The hash of the signed buffer.</param>
        /// <param name="Signature">The signature.</param>
        /// <param name="Encoding">Its layout, when the caller knows it.</param>
        private Boolean Verify(ReadOnlySpan<Byte>  Hash,
                               ReadOnlySpan<Byte>  Signature,
                               SignatureEncoding?  Encoding)

            => Curve.Suite.Verify(
                   Hash,
                   Signature,
                   PublicKey,
                   new SignatureOptions(
                       Prehashed: true,
                       // Energy meters in the field produced both halves of s.
                       LowS:      false,
                       Encoding:  Encoding
                   )
               );

        #endregion

        #region Verify(Hash, R, S)

        /// <summary>
        /// Verify a signature given as its two hexadecimal integers.
        ///
        /// Several charge transparency data formats carry r and s separately
        /// rather than as a DER blob.
        /// </summary>
        /// <param name="Hash">The hash of the signed buffer.</param>
        /// <param name="R">The r value, hexadecimal.</param>
        /// <param name="S">The s value, hexadecimal.</param>
        public Boolean Verify(ReadOnlySpan<Byte>  Hash,
                              String              R,
                              String              S)
        {

            var signature = Curve.TryEncodeCompactSignature(R, S);

            // Put together right here in the compact layout, so that is said
            // rather than guessed from the bytes: a compact signature whose r
            // begins with 0x30 looks like the start of a DER SEQUENCE.
            return signature is not null &&
                   Verify(Hash, signature, SignatureEncoding.Compact);

        }

        #endregion

        #region Verify(HashHEX, Signature)

        /// <summary>
        /// Verify a signature over an already computed hash given as hexadecimal.
        /// </summary>
        /// <param name="HashHEX">The hash of the signed buffer, hexadecimal.</param>
        /// <param name="Signature">The signature, DER encoded or a compact r/s pair.</param>
        public Boolean Verify(String              HashHEX,
                              ReadOnlySpan<Byte>  Signature)
        {

            var hash = ECCurveVerifier.TryParseHex(HashHEX);

            return hash is not null &&
                   Verify(hash, Signature);

        }

        #endregion

        #region Verify(HashHEX, R, S)

        /// <summary>
        /// Verify a signature given as its two hexadecimal integers, over a hash
        /// given as hexadecimal.
        /// </summary>
        /// <param name="HashHEX">The hash of the signed buffer, hexadecimal.</param>
        /// <param name="R">The r value, hexadecimal.</param>
        /// <param name="S">The s value, hexadecimal.</param>
        public Boolean Verify(String  HashHEX,
                              String  R,
                              String  S)
        {

            var hash = ECCurveVerifier.TryParseHex(HashHEX);

            return hash is not null &&
                   Verify(hash, R, S);

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this public key.
        /// </summary>
        public override String ToString()

            => $"{Curve.CurveName}: {Convert.ToHexStringLower(PublicKey)}";

        #endregion


    }

}
