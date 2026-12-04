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

namespace cloud.charging.open.chargy.EV
{

    /// <summary>
    /// The CTR-EV assessment of one signature: what it covers, whether it is
    /// bound to the session context and to the expected issuer, and whether
    /// its key had the authority to sign this receipt.
    /// </summary>
    /// <param name="Index">The position of the signature within its array.</param>
    /// <param name="CoveredProperties">The top-level properties the signature covers.</param>
    /// <param name="ContextBound">Whether the signature covers a signature context matching the session.</param>
    /// <param name="IssuerBound">Whether a unique trusted key binds the signature to the expected issuer.</param>
    /// <param name="Authorization">The authorization verdict.</param>
    /// <param name="Findings">What the assessment found.</param>
    public sealed class EVSignatureAssessment(Int32                     Index,
                                              IEnumerable<String>       CoveredProperties,
                                              Boolean                   ContextBound,
                                              Boolean                   IssuerBound,
                                              EVSignatureAuthorization  Authorization,
                                              IEnumerable<EVFinding>    Findings)
    {

        #region Properties

        /// <summary>
        /// The position of the signature within its array.
        /// </summary>
        public Int32                     Index                { get; } = Index;

        /// <summary>
        /// The top-level properties the signature covers.
        /// </summary>
        public IReadOnlyList<String>     CoveredProperties    { get; } = [ .. CoveredProperties ];

        /// <summary>
        /// Whether the signature covers a signature context matching the session.
        /// </summary>
        public Boolean                   ContextBound         { get; } = ContextBound;

        /// <summary>
        /// Whether a unique trusted key binds the signature to the expected issuer.
        /// </summary>
        public Boolean                   IssuerBound          { get; } = IssuerBound;

        /// <summary>
        /// The authorization verdict.
        /// </summary>
        public EVSignatureAuthorization  Authorization        { get; } = Authorization;

        /// <summary>
        /// What the assessment found.
        /// </summary>
        public IReadOnlyList<EVFinding>  Findings             { get; } = [ .. Findings ];

        #endregion

        #region ToJSON()

        /// <summary>
        /// The JSON representation upstream uses:
        /// { index, coveredProperties, contextBound, issuerBound, authorization, findings }.
        /// </summary>
        public JObject ToJSON()

            => new (
                   new JProperty("index",              Index),
                   new JProperty("coveredProperties",  new JArray(CoveredProperties)),
                   new JProperty("contextBound",       ContextBound),
                   new JProperty("issuerBound",        IssuerBound),
                   new JProperty("authorization",      Authorization.AsText()),
                   new JProperty("findings",           new JArray(Findings.Select(finding => finding.ToJSON())))
               );

        #endregion

    }

}
