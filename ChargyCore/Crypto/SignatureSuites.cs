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

using System.Collections.Frozen;

#endregion

namespace cloud.charging.open.chargy.Crypto
{

    /// <summary>
    /// The signature algorithms ChargyCore supports, by name.
    /// </summary>
    public static class SignatureSuites
    {

        #region Data

        private static readonly FrozenDictionary<String, ISignatureSuite> suites =
            new Dictionary<String, ISignatureSuite>(StringComparer.Ordinal) {

                { "ECDSA-secp256k1",  new ECDSASignatureSuite("ECDSA-secp256k1", "secp256k1", "SHA-256") },
                { "ECDSA-P256",       new ECDSASignatureSuite("ECDSA-P256",      "secp256r1", "SHA-256") },
                { "ECDSA-P384",       new ECDSASignatureSuite("ECDSA-P384",      "secp384r1", "SHA-384") },
                { "ECDSA-P521",       new ECDSASignatureSuite("ECDSA-P521",      "secp521r1", "SHA-512") },

                { "Ed25519",          new EdDSASignatureSuite("Ed25519")    },
                { "Ed25519ctx",       new EdDSASignatureSuite("Ed25519ctx") },
                { "Ed25519ph",        new EdDSASignatureSuite("Ed25519ph")  },
                { "Ed448",            new EdDSASignatureSuite("Ed448")      },
                { "Ed448ph",          new EdDSASignatureSuite("Ed448ph")    },

                { "ML-DSA-44",        new MLDSASignatureSuite("ML-DSA-44") },
                { "ML-DSA-65",        new MLDSASignatureSuite("ML-DSA-65") },
                { "ML-DSA-87",        new MLDSASignatureSuite("ML-DSA-87") }

            }.ToFrozenDictionary(StringComparer.Ordinal);

        #endregion

        #region Properties

        /// <summary>
        /// The names of all supported signature algorithms.
        /// </summary>
        public static IEnumerable<String> Algorithms
            => suites.Keys;

        #endregion


        #region Get     (Algorithm)

        /// <summary>
        /// The signature suite of the given algorithm.
        /// </summary>
        /// <param name="Algorithm">The name of a signature algorithm.</param>
        /// <exception cref="ArgumentException">When the algorithm is not supported.</exception>
        public static ISignatureSuite Get(String Algorithm)

            => suites.TryGetValue(Algorithm, out var suite)
                   ? suite
                   : throw new ArgumentException($"Unsupported signature algorithm '{Algorithm}'!", nameof(Algorithm));

        #endregion

        #region TryGet  (Algorithm)

        /// <summary>
        /// The signature suite of the given algorithm, or null when it is not supported.
        /// </summary>
        /// <param name="Algorithm">The name of a signature algorithm.</param>
        public static ISignatureSuite? TryGet(String? Algorithm)

            => Algorithm is not null && suites.TryGetValue(Algorithm, out var suite)
                   ? suite
                   : null;

        #endregion

        #region IsKnown (Algorithm)

        /// <summary>
        /// Whether the given signature algorithm is supported.
        /// </summary>
        /// <param name="Algorithm">The name of a signature algorithm.</param>
        public static Boolean IsKnown(String? Algorithm)

            => Algorithm is not null && suites.ContainsKey(Algorithm);

        #endregion

        #region GenerateKeyPair(Algorithm)

        /// <summary>
        /// Generate a new key pair for the given algorithm.
        /// </summary>
        /// <param name="Algorithm">The name of a signature algorithm.</param>
        public static SignatureKeyPair GenerateKeyPair(String Algorithm)

            => Get(Algorithm).GenerateKeyPair();

        #endregion


        #region (internal) DetectECDSAEncoding(Signature, CompactLength = null)

        /// <summary>
        /// Whether the given ECDSA signature is DER encoded or a compact r/s pair.
        ///
        /// Note: The known compact lengths are checked first, because a compact
        /// signature whose r happens to start with 0x30 would otherwise be
        /// mistaken for a DER SEQUENCE. This is "detectECDSAEncoding()" of
        /// ChargyCore.TS, which only ever sees the four curves of its registry.
        /// This port verifies secp192r1 and secp192k1 as well, and without 48
        /// in the list one signature in 256 on them - the ones whose r begins
        /// with 0x30 - was read as DER and found invalid, genuine Alfen records
        /// among them. A suite knows its own compact length and says it, so
        /// that no curve depends on this list being complete.
        /// </summary>
        /// <param name="Signature">A signature.</param>
        /// <param name="CompactLength">The compact length of the curve it was made on, when the caller knows it.</param>
        internal static SignatureEncoding DetectECDSAEncoding(ReadOnlySpan<Byte>  Signature,
                                                              Int32?              CompactLength   = null)
        {

            var isKnownCompactLength = Signature.Length == CompactLength ||
                                       Signature.Length ==  48 ||   // secp192r1, secp192k1
                                       Signature.Length ==  64 ||   // P-256, secp256k1
                                       Signature.Length ==  96 ||   // P-384
                                       Signature.Length == 132;     // P-521

            return Signature.Length > 0 && Signature[0] == 0x30 && !isKnownCompactLength
                       ? SignatureEncoding.DER
                       : SignatureEncoding.Compact;

        }

        #endregion

    }

}
