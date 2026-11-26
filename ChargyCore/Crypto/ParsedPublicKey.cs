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
    /// A public key read from a DER, PEM or hexadecimal SubjectPublicKeyInfo.
    /// </summary>
    /// <param name="Algorithm">
    /// The algorithm name Chargy uses for this key, e.g. "ECDSA-P256", "Ed25519"
    /// or "ML-DSA-65".
    /// </param>
    /// <param name="KeyType">The key type, e.g. "ECC", "EdDSA" or "ML-DSA".</param>
    /// <param name="Value">
    /// The key material: the SEC1 point for ECDSA, the raw key for EdDSA and ML-DSA.
    /// </param>
    /// <param name="CurveName">The curve, for the elliptic curve keys.</param>
    /// <param name="AlgorithmOID">The object identifier the key was labelled with.</param>
    public class ParsedPublicKey(String   Algorithm,
                                 String   KeyType,
                                 Byte[]   Value,
                                 String?  CurveName     = null,
                                 String?  AlgorithmOID  = null)
    {

        #region Properties

        /// <summary>
        /// The algorithm name Chargy uses for this key.
        /// </summary>
        public String   Algorithm       { get; } = Algorithm;

        /// <summary>
        /// The key type, e.g. "ECC", "EdDSA" or "ML-DSA".
        /// </summary>
        public String   KeyType         { get; } = KeyType;

        /// <summary>
        /// The key material.
        /// </summary>
        public Byte[]   Value           { get; } = Value;

        /// <summary>
        /// The curve, for the elliptic curve keys.
        /// </summary>
        public String?  CurveName       { get; } = CurveName;

        /// <summary>
        /// The object identifier the key was labelled with.
        /// </summary>
        public String?  AlgorithmOID    { get; } = AlgorithmOID;

        /// <summary>
        /// The key material as a hexadecimal string.
        /// </summary>
        public String   ValueHEX
            => Convert.ToHexStringLower(Value);

        #endregion


        #region ToPublicKey()

        /// <summary>
        /// This key as the public key data structure of a charge transparency record.
        /// </summary>
        public PublicKey ToPublicKey()

            => new (
                   ValueHEX,
                   new OIDInfo(Algorithm, AlgorithmOID),
                   Encoding: "hex",
                   Type:     new OIDInfo(KeyType)
               );

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this public key.
        /// </summary>
        public override String ToString()

            => $"{Algorithm}: {ValueHEX}";

        #endregion


    }

}
