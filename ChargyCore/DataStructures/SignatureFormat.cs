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
    /// How the two integers of an ECDSA signature are serialized.
    /// </summary>
    public enum SignatureFormat
    {

        /// <summary>
        /// ASN.1 DER.
        /// </summary>
        DER,

        /// <summary>
        /// The bare r and s values.
        /// </summary>
        RS

    }


    /// <summary>
    /// Extension methods for signature formats.
    /// </summary>
    public static class SignatureFormatExtensions
    {

        #region TryParse(Text, out SignatureFormat)

        /// <summary>
        /// Try to parse the given text as a signature format.
        /// </summary>
        /// <param name="Text">A text representation of a signature format.</param>
        /// <param name="SignatureFormat">The parsed signature format.</param>
        public static Boolean TryParse(String Text, out SignatureFormat SignatureFormat)
        {

            switch (Text.Trim().ToUpperInvariant())
            {

                case "DER":
                    SignatureFormat = SignatureFormat.DER;
                    return true;

                case "RS":
                    SignatureFormat = SignatureFormat.RS;
                    return true;

                default:
                    SignatureFormat = SignatureFormat.DER;
                    return false;

            }

        }

        #endregion

        #region TryParse(Text)

        /// <summary>
        /// Try to parse the given text as a signature format.
        /// </summary>
        /// <param name="Text">A text representation of a signature format.</param>
        public static SignatureFormat? TryParse(String Text)

            => TryParse(Text, out var format)
                   ? format
                   : null;

        #endregion

        #region AsText  (this SignatureFormat)

        /// <summary>
        /// The wire representation of the given signature format.
        /// </summary>
        /// <param name="SignatureFormat">A signature format.</param>
        public static String AsText(this SignatureFormat SignatureFormat)

            => SignatureFormat.ToString();

        #endregion

    }

}
