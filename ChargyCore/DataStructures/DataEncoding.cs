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
    /// How a signature or a public key is encoded.
    /// </summary>
    public enum DataEncoding
    {

        /// <summary>
        /// Hexadecimal.
        /// </summary>
        Hex,

        /// <summary>
        /// Base64.
        /// </summary>
        Base64,

        /// <summary>
        /// Base32, as defined by RFC 4648.
        ///
        /// Used by the Alfen format, because its signed meter values have to
        /// survive being printed on a receipt and typed back in by hand: base32
        /// has no lower case and no characters an EV driver could confuse.
        /// </summary>
        Base32

    }


    /// <summary>
    /// Extension methods for signature encodings.
    /// </summary>
    public static class DataEncodingExtensions
    {

        #region TryParse(Text, out DataEncoding)

        /// <summary>
        /// Try to parse the given text as a signature encoding.
        /// </summary>
        /// <param name="Text">A text representation of a signature encoding.</param>
        /// <param name="DataEncoding">The parsed signature encoding.</param>
        public static Boolean TryParse(String Text, out DataEncoding DataEncoding)
        {

            switch (Text.Trim().ToLowerInvariant())
            {

                case "hex":
                    DataEncoding = DataEncoding.Hex;
                    return true;

                case "base64":
                    DataEncoding = DataEncoding.Base64;
                    return true;

                case "base32":
                    DataEncoding = DataEncoding.Base32;
                    return true;

                default:
                    DataEncoding = DataEncoding.Hex;
                    return false;

            }

        }

        #endregion

        #region TryParse(Text)

        /// <summary>
        /// Try to parse the given text as a signature encoding.
        /// </summary>
        /// <param name="Text">A text representation of a signature encoding.</param>
        public static DataEncoding? TryParse(String Text)

            => TryParse(Text, out var encoding)
                   ? encoding
                   : null;

        #endregion

        #region AsText  (this DataEncoding)

        /// <summary>
        /// The wire representation of the given signature encoding.
        /// </summary>
        /// <param name="DataEncoding">A signature encoding.</param>
        public static String AsText(this DataEncoding DataEncoding)

            => DataEncoding switch {
                   DataEncoding.Base64  => "base64",
                   DataEncoding.Base32  => "base32",
                   _                    => "hex"
               };

        #endregion

    }

}
