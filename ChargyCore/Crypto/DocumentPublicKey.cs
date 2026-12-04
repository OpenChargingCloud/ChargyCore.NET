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

        /// <summary>
        /// The explicit "@id" of the key entry, e.g. the URN a CTR-EV signature
        /// names its key by.
        /// </summary>
        public String?                Id           { get; init; }

        /// <summary>
        /// The party the key belongs to, e.g. the "@id" of an electric vehicle
        /// or of a charging station. For a key the caller provides, this is the
        /// identity the caller verified; for one a document lists, it is a claim.
        /// </summary>
        public String?                Subject      { get; init; }

        /// <summary>
        /// Where a document lists the key, e.g. "electricVehicles[0].publicKeys[1]".
        /// </summary>
        public String?                Source       { get; init; }

        /// <summary>
        /// An optional restriction of the caller: the EV energy meters whose
        /// measurements this key may sign.
        /// </summary>
        public IReadOnlyList<String>? EnergyMeterIds    { get; init; }

        /// <summary>
        /// The certificate role of the key, e.g. "station", "oem-measurement" or
        /// "iso15118-20-vehicle".
        /// </summary>
        public String?                CertificateRole   { get; init; }

    }

}
