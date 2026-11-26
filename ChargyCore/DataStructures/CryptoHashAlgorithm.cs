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

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// The hash algorithm a signature is computed over.
    /// </summary>
    public enum CryptoHashAlgorithm
    {

        /// <summary>
        /// SHA-256.
        /// </summary>
        SHA256,

        /// <summary>
        /// SHA-384.
        /// </summary>
        SHA384,

        /// <summary>
        /// SHA-512.
        /// </summary>
        SHA512

    }


    /// <summary>
    /// Extension methods for hash algorithms.
    /// </summary>
    public static class CryptoHashAlgorithmExtensions
    {

        #region TryParse(Text, out CryptoHashAlgorithm)

        /// <summary>
        /// Try to parse the given text as a hash algorithm.
        /// Both "SHA256" and "SHA-256" are accepted.
        /// </summary>
        /// <param name="Text">A text representation of a hash algorithm.</param>
        /// <param name="CryptoHashAlgorithm">The parsed hash algorithm.</param>
        public static Boolean TryParse(String Text, out CryptoHashAlgorithm CryptoHashAlgorithm)
        {

            switch (Text.Trim().ToUpperInvariant().Replace("-", ""))
            {

                case "SHA256":
                    CryptoHashAlgorithm = CryptoHashAlgorithm.SHA256;
                    return true;

                case "SHA384":
                    CryptoHashAlgorithm = CryptoHashAlgorithm.SHA384;
                    return true;

                case "SHA512":
                    CryptoHashAlgorithm = CryptoHashAlgorithm.SHA512;
                    return true;

                default:
                    CryptoHashAlgorithm = CryptoHashAlgorithm.SHA256;
                    return false;

            }

        }

        #endregion

        #region TryParse(Text)

        /// <summary>
        /// Try to parse the given text as a hash algorithm.
        /// </summary>
        /// <param name="Text">A text representation of a hash algorithm.</param>
        public static CryptoHashAlgorithm? TryParse(String Text)

            => TryParse(Text, out var hash)
                   ? hash
                   : null;

        #endregion

        #region AsText  (this CryptoHashAlgorithm)

        /// <summary>
        /// The wire representation of the given hash algorithm.
        /// </summary>
        /// <param name="CryptoHashAlgorithm">A hash algorithm.</param>
        public static String AsText(this CryptoHashAlgorithm CryptoHashAlgorithm)

            => CryptoHashAlgorithm.ToString();

        #endregion

    }

}
