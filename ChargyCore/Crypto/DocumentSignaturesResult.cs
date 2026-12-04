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

using Newtonsoft.Json.Linq;

#endregion

namespace cloud.charging.open.chargy.Crypto
{

    /// <summary>
    /// The outcome of every entry of a "signatures" array.
    /// </summary>
    /// <param name="Status">How the document as a whole came out.</param>
    /// <param name="Signatures">How each signature came out.</param>
    public sealed class DocumentSignaturesResult(DocumentSignaturesStatus              Status,
                                                 IEnumerable<DocumentSignatureResult>  Signatures)
    {

        #region Properties

        /// <summary>
        /// How the document as a whole came out.
        /// </summary>
        public DocumentSignaturesStatus                Status        { get; } = Status;

        /// <summary>
        /// How each signature came out.
        /// </summary>
        public IReadOnlyList<DocumentSignatureResult>  Signatures    { get; } = [ .. Signatures ];

        /// <summary>
        /// How many of the signatures verified.
        /// </summary>
        public Int32                                   ValidCount
            => Signatures.Count(signature => signature.Status == DocumentSignatureStatus.ValidSignature);

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this result, with the property names
        /// and status texts of ChargyCore.TS.
        /// </summary>
        public JObject ToJSON()

            => new (
                   new JProperty("status",      Status.AsText()),
                   new JProperty("signatures",  new JArray(Signatures.Select(signature => signature.ToJSON()))),
                   new JProperty("validCount",  ValidCount)
               );

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this result.
        /// </summary>
        public override String ToString()

            => $"{Status}: {ValidCount} of {Signatures.Count} valid";

        #endregion

    }

}
