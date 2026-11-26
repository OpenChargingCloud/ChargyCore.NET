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
    /// How the bytes of a signature are laid out.
    ///
    /// Note: This is about the signature itself, not about how it is written into
    /// a charge transparency record as text — that is <see cref="DataEncoding"/>.
    /// ChargyCore.TS uses the name "SignatureEncoding" for this one too.
    /// </summary>
    public enum SignatureEncoding
    {

        /// <summary>
        /// The bare r and s values, each padded to the curve's scalar length.
        /// </summary>
        Compact,

        /// <summary>
        /// An ASN.1 DER encoded SEQUENCE of r and s.
        /// </summary>
        DER,

        /// <summary>
        /// A signature that has no alternative layout, as with EdDSA and ML-DSA.
        /// </summary>
        Raw

    }

}
