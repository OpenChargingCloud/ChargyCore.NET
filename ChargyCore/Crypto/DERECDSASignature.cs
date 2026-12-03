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

using Org.BouncyCastle.Math;

#endregion

namespace cloud.charging.open.chargy.Crypto
{

    /// <summary>
    /// An ECDSA signature (RFC 3279, SEC 1) as the strict DER decoder read it.
    ///
    /// ECDSA-Sig-Value ::= SEQUENCE { r INTEGER, s INTEGER }
    /// </summary>
    /// <param name="R">The strictly positive integer r.</param>
    /// <param name="S">The strictly positive integer s.</param>
    public sealed class DERECDSASignature(BigInteger  R,
                                          BigInteger  S)
    {

        #region Properties

        /// <summary>
        /// The strictly positive integer r.
        /// </summary>
        public BigInteger  R       { get; } = R;

        /// <summary>
        /// The strictly positive integer s.
        /// </summary>
        public BigInteger  S       { get; } = S;

        /// <summary>
        /// r in lower case hexadecimal, without a sign byte and without leading
        /// zeroes, exactly as "bigint.toString(16)" writes it in ChargyCore.TS.
        /// </summary>
        public String      RHex    { get; } = R.ToString(16);

        /// <summary>
        /// s in lower case hexadecimal, without a sign byte and without leading
        /// zeroes, exactly as "bigint.toString(16)" writes it in ChargyCore.TS.
        /// </summary>
        public String      SHex    { get; } = S.ToString(16);

        #endregion


        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this signature.
        /// </summary>
        public override String ToString()

            => $"r: {RHex}, s: {SHex}";

        #endregion

    }

}
