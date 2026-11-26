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
    /// The outcome of verifying every signature of a message.
    /// </summary>
    /// <param name="Status">Whether all signatures are valid.</param>
    /// <param name="Description">An optional explanation.</param>
    /// <param name="Signatures">The outcome per signature, by its index.</param>
    public class JSONMessageSignaturesVerificationResult(JSONSignatureVerificationStatus                            Status,
                                                         String?                                                    Description  = null,
                                                         IReadOnlyDictionary<Int32, JSONSignatureVerificationResult>? Signatures  = null)
    {

        /// <summary>
        /// Whether all signatures are valid.
        /// </summary>
        public JSONSignatureVerificationStatus                             Status         { get; } = Status;

        /// <summary>
        /// An optional explanation.
        /// </summary>
        public String?                                                     Description    { get; } = Description;

        /// <summary>
        /// The outcome per signature, by its index.
        /// </summary>
        public IReadOnlyDictionary<Int32, JSONSignatureVerificationResult>  Signatures     { get; } = Signatures ?? new Dictionary<Int32, JSONSignatureVerificationResult>();

        /// <summary>
        /// Whether all signatures are valid.
        /// </summary>
        public Boolean                                                     IsValid
            => Status == JSONSignatureVerificationStatus.True;

        /// <summary>
        /// Return a text representation of this result.
        /// </summary>
        public override String ToString()
            => $"{Status} ({Signatures.Count} signature(s))";

    }

}
