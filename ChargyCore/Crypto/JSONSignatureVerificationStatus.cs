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
    /// Why a signed JSON message did or did not verify.
    /// </summary>
    public enum JSONSignatureVerificationStatus
    {

        /// <summary>
        /// The signature is valid.
        /// </summary>
        True,

        /// <summary>
        /// The signature does not match the message.
        /// </summary>
        False,

        /// <summary>
        /// The message is not a JSON object.
        /// </summary>
        InvalidJSON,

        /// <summary>
        /// The message carries no signatures at all.
        /// </summary>
        MissingSignatures,

        /// <summary>
        /// The signatures property is present but not an array.
        /// </summary>
        InvalidSignaturesArray,

        /// <summary>
        /// A signature object is missing one of its mandatory fields.
        /// </summary>
        InvalidSignatureStructure,

        /// <summary>
        /// The base64 and hexadecimal spellings of a value disagree.
        /// </summary>
        InvalidSignatureEncoding,

        /// <summary>
        /// The public key is not usable for the selected algorithm.
        /// </summary>
        InvalidPublicKey,

        /// <summary>
        /// The signature could not be decoded.
        /// </summary>
        InvalidSignature,

        /// <summary>
        /// The message could not be canonicalized.
        /// </summary>
        InvalidCanonicalJSON

    }

}
