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
    /// The elliptic curves the supported energy meters sign with.
    /// </summary>
    public enum ECCurve
    {

        /// <summary>
        /// NIST/ANSI X9.62 secp192r1, used by the older EMH and GDF meters.
        /// </summary>
        secp192r1,

        /// <summary>
        /// Koblitz curve secp224k1.
        /// </summary>
        secp224k1,

        /// <summary>
        /// Koblitz curve secp256k1.
        /// </summary>
        secp256k1,

        /// <summary>
        /// NIST/ANSI X9.62 secp256r1.
        /// </summary>
        secp256r1,

        /// <summary>
        /// NIST/ANSI X9.62 secp384r1.
        /// </summary>
        secp384r1,

        /// <summary>
        /// NIST/ANSI X9.62 secp521r1.
        /// </summary>
        secp521r1

    }


    /// <summary>
    /// Extension methods for elliptic curves.
    /// </summary>
    public static class ECCurveExtensions
    {

        #region TryParse(Text, out ECCurve)

        /// <summary>
        /// Try to parse the given text as an elliptic curve.
        /// </summary>
        /// <param name="Text">A text representation of an elliptic curve.</param>
        /// <param name="ECCurve">The parsed elliptic curve.</param>
        public static Boolean TryParse(String Text, out ECCurve ECCurve)
        {

            switch (Text.Trim().ToLowerInvariant())
            {

                case "secp192r1":
                    ECCurve = ECCurve.secp192r1;
                    return true;

                case "secp224k1":
                    ECCurve = ECCurve.secp224k1;
                    return true;

                case "secp256k1":
                    ECCurve = ECCurve.secp256k1;
                    return true;

                case "secp256r1":
                    ECCurve = ECCurve.secp256r1;
                    return true;

                case "secp384r1":
                    ECCurve = ECCurve.secp384r1;
                    return true;

                case "secp521r1":
                // "secp512r1" is not a curve that exists. It was a typo in the
                // IECCurves enum of ChargyCore.TS, fixed there in the meantime,
                // but charge transparency records written before that carry the
                // misspelling. Accepted on input, never written back out.
                case "secp512r1":
                    ECCurve = ECCurve.secp521r1;
                    return true;

                default:
                    ECCurve = ECCurve.secp256r1;
                    return false;

            }

        }

        #endregion

        #region TryParse(Text)

        /// <summary>
        /// Try to parse the given text as an elliptic curve.
        /// </summary>
        /// <param name="Text">A text representation of an elliptic curve.</param>
        public static ECCurve? TryParse(String Text)

            => TryParse(Text, out var curve)
                   ? curve
                   : null;

        #endregion

        #region AsText  (this ECCurve)

        /// <summary>
        /// The wire representation of the given elliptic curve.
        /// </summary>
        /// <param name="ECCurve">An elliptic curve.</param>
        public static String AsText(this ECCurve ECCurve)

            => ECCurve.ToString();

        #endregion

    }

}
