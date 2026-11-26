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
    /// A public key as a document lists it.
    /// </summary>
    /// <param name="Algorithm">The key type, e.g. "ECDSA-secp256r1".</param>
    /// <param name="Encodings">How the value was encoded, innermost first.</param>
    /// <param name="Value">The value.</param>
    /// <param name="KeyUsage">What the key may be used for.</param>
    public sealed class DocumentPublicKey(String               Algorithm,
                                          IEnumerable<String>  Encodings,
                                          String               Value,
                                          IEnumerable<String>  KeyUsage)
    {

        /// <summary>
        /// The key type, e.g. "ECDSA-secp256r1".
        /// </summary>
        public String                 Algorithm    { get; } = Algorithm;

        /// <summary>
        /// How the value was encoded, innermost first.
        /// </summary>
        public IReadOnlyList<String>  Encodings    { get; } = [ .. Encodings ];

        /// <summary>
        /// The value.
        /// </summary>
        public String                 Value        { get; } = Value;

        /// <summary>
        /// What the key may be used for.
        /// </summary>
        public IReadOnlyList<String>  KeyUsage     { get; } = [ .. KeyUsage ];

    }

}
