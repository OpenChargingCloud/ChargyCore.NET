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

using cloud.charging.open.chargy.Crypto;

#endregion

namespace cloud.charging.open.chargy.EV
{

    /// <summary>
    /// The verification of the signatures of a CTR-EV receipt: the
    /// mathematics of every signature, as for any document signature, plus
    /// the CTR-EV assessment of its authority.
    /// </summary>
    /// <param name="Status">What the mathematics says about all signatures together.</param>
    /// <param name="Signatures">The mathematical result of every signature.</param>
    /// <param name="Assessments">The CTR-EV assessment of every signature.</param>
    public sealed class EVSignaturesResult(DocumentSignaturesStatus              Status,
                                           IEnumerable<DocumentSignatureResult>  Signatures,
                                           IEnumerable<EVSignatureAssessment>    Assessments)
    {

        #region Properties

        /// <summary>
        /// What the mathematics says about all signatures together.
        /// </summary>
        public DocumentSignaturesStatus               Status         { get; } = Status;

        /// <summary>
        /// The mathematical result of every signature.
        /// </summary>
        public IReadOnlyList<DocumentSignatureResult> Signatures     { get; } = [ .. Signatures ];

        /// <summary>
        /// The CTR-EV assessment of every signature.
        /// </summary>
        public IReadOnlyList<EVSignatureAssessment>   Assessments    { get; } = [ .. Assessments ];

        /// <summary>
        /// How many signatures verified mathematically.
        /// </summary>
        public Int32                                  ValidCount
            => Signatures.Count(signature => signature.Status == DocumentSignatureStatus.ValidSignature);

        /// <summary>
        /// No signatures at all.
        /// </summary>
        public static EVSignaturesResult              Unsigned       { get; } = new (DocumentSignaturesStatus.Unsigned, [], []);

        #endregion

        #region ToJSON()

        /// <summary>
        /// The JSON representation upstream uses: { status, validCount,
        /// signatures, assessments } when unsigned, otherwise { signatures,
        /// validCount, assessments, status }.
        /// </summary>
        public JObject ToJSON()
        {

            var signatures   = new JArray(Signatures. Select(signature  => signature. ToJSON()));
            var assessments  = new JArray(Assessments.Select(assessment => assessment.ToJSON()));

            return Status == DocumentSignaturesStatus.Unsigned
                       ? new JObject(
                             new JProperty("status",       Status.AsText()),
                             new JProperty("validCount",   ValidCount),
                             new JProperty("signatures",   signatures),
                             new JProperty("assessments",  assessments)
                         )
                       : new JObject(
                             new JProperty("signatures",   signatures),
                             new JProperty("validCount",   ValidCount),
                             new JProperty("assessments",  assessments),
                             new JProperty("status",       Status.AsText())
                         );

        }

        #endregion

    }

}
