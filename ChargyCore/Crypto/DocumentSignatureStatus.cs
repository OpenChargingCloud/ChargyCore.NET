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
    /// How one signature over a whole document came out.
    /// </summary>
    public enum DocumentSignatureStatus
    {

        /// <summary>
        /// The key is known and the signature matches the signed data.
        /// </summary>
        ValidSignature,

        /// <summary>
        /// Everything resolved, but the signature does not match the signed data.
        /// </summary>
        InvalidSignature,

        /// <summary>
        /// No public key of the document carries the key id the signature names.
        /// </summary>
        UnknownPublicKey,

        /// <summary>
        /// The algorithm or one of the encodings is not supported here.
        /// </summary>
        UnsupportedAlgorithm,

        /// <summary>
        /// The entry is not a well-formed signature at all.
        /// </summary>
        Malformed,

        /// <summary>Several distinct key identities claim the same identifier.</summary>
        AmbiguousPublicKey

    }


    /// <summary>
    /// Extension methods for <see cref="DocumentSignatureStatus"/>.
    /// </summary>
    public static class DocumentSignatureStatusExtensions
    {

        /// <summary>
        /// The text ChargyCore.TS uses for the given status, e.g. in JSON.
        /// </summary>
        /// <param name="Status">A status.</param>
        public static String AsText(this DocumentSignatureStatus Status)

            => Status switch {
                   DocumentSignatureStatus.ValidSignature        => "validSignature",
                   DocumentSignatureStatus.InvalidSignature      => "invalidSignature",
                   DocumentSignatureStatus.UnknownPublicKey      => "unknownPublicKey",
                   DocumentSignatureStatus.UnsupportedAlgorithm  => "unsupportedAlgorithm",
                   DocumentSignatureStatus.Malformed             => "malformed",
                   DocumentSignatureStatus.AmbiguousPublicKey    => "ambiguousPublicKey",
                   _                                             => Status.ToString()
               };

    }

}
