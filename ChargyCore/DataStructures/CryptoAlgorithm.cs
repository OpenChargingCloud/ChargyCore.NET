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
    /// The family of signature algorithm.
    /// </summary>
    public enum CryptoAlgorithm
    {

        /// <summary>
        /// RSA.
        /// </summary>
        RSA,

        /// <summary>
        /// Elliptic curve cryptography.
        /// </summary>
        ECC

    }


    /// <summary>
    /// Extension methods for signature algorithms.
    /// </summary>
    public static class CryptoAlgorithmExtensions
    {

        #region TryParse(Text, out CryptoAlgorithm)

        /// <summary>
        /// Try to parse the given text as a signature algorithm.
        /// </summary>
        /// <param name="Text">A text representation of a signature algorithm.</param>
        /// <param name="CryptoAlgorithm">The parsed signature algorithm.</param>
        public static Boolean TryParse(String Text, out CryptoAlgorithm CryptoAlgorithm)
        {

            switch (Text.Trim().ToUpperInvariant())
            {

                case "RSA":
                    CryptoAlgorithm = CryptoAlgorithm.RSA;
                    return true;

                case "ECC":
                    CryptoAlgorithm = CryptoAlgorithm.ECC;
                    return true;

                default:
                    CryptoAlgorithm = CryptoAlgorithm.ECC;
                    return false;

            }

        }

        #endregion

        #region TryParse(Text)

        /// <summary>
        /// Try to parse the given text as a signature algorithm.
        /// </summary>
        /// <param name="Text">A text representation of a signature algorithm.</param>
        public static CryptoAlgorithm? TryParse(String Text)

            => TryParse(Text, out var algorithm)
                   ? algorithm
                   : null;

        #endregion

        #region AsText  (this CryptoAlgorithm)

        /// <summary>
        /// The wire representation of the given signature algorithm.
        /// </summary>
        /// <param name="CryptoAlgorithm">A signature algorithm.</param>
        public static String AsText(this CryptoAlgorithm CryptoAlgorithm)

            => CryptoAlgorithm.ToString();

        #endregion

    }

}
