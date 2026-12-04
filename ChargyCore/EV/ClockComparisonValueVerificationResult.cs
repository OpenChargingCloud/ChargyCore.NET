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
    /// The verification of one clock comparison sample.
    /// </summary>
    /// <param name="Index">The position of the sample.</param>
    /// <param name="Status">The verdict.</param>
    /// <param name="SignatureVerification">The verification of its signatures.</param>
    /// <param name="Findings">What was found.</param>
    /// <param name="Offset">The declared offset, normalized to milliseconds.</param>
    /// <param name="ComputedOffset">The offset computed from t1..t4 or the peer timestamp.</param>
    /// <param name="ComputedRoundTripDelay">The round trip delay computed from t1..t4.</param>
    /// <param name="WithinTolerance">Whether the offset is within the series tolerance, when decidable.</param>
    /// <param name="ChainValid">Whether the hash chain holds at this sample.</param>
    /// <param name="CountersignatureVerification">The verification of its station countersignatures.</param>
    public sealed class ClockComparisonValueVerificationResult(Int32                   Index,
                                                               EVVerificationStatus    Status,
                                                               EVSignaturesResult      SignatureVerification,
                                                               IEnumerable<EVFinding>  Findings,
                                                               String?                 Offset                        = null,
                                                               String?                 ComputedOffset                = null,
                                                               String?                 ComputedRoundTripDelay        = null,
                                                               Boolean?                WithinTolerance               = null,
                                                               Boolean?                ChainValid                    = null,
                                                               EVSignaturesResult?     CountersignatureVerification  = null)
    {

        #region Properties

        /// <summary>
        /// The position of the sample.
        /// </summary>
        public Int32                     Index                           { get; } = Index;

        /// <summary>
        /// The verdict.
        /// </summary>
        public EVVerificationStatus      Status                          { get; } = Status;

        /// <summary>
        /// The declared offset, normalized to milliseconds.
        /// </summary>
        public String?                   Offset                          { get; } = Offset;

        /// <summary>
        /// The offset computed from t1..t4 or the peer timestamp.
        /// </summary>
        public String?                   ComputedOffset                  { get; } = ComputedOffset;

        /// <summary>
        /// The round trip delay computed from t1..t4.
        /// </summary>
        public String?                   ComputedRoundTripDelay          { get; } = ComputedRoundTripDelay;

        /// <summary>
        /// Whether the offset is within the series tolerance, when decidable.
        /// </summary>
        public Boolean?                  WithinTolerance                 { get; } = WithinTolerance;

        /// <summary>
        /// Whether the hash chain holds at this sample.
        /// </summary>
        public Boolean?                  ChainValid                      { get; } = ChainValid;

        /// <summary>
        /// The verification of its signatures.
        /// </summary>
        public EVSignaturesResult        SignatureVerification           { get; } = SignatureVerification;

        /// <summary>
        /// The verification of its station countersignatures.
        /// </summary>
        public EVSignaturesResult?       CountersignatureVerification    { get; } = CountersignatureVerification;

        /// <summary>
        /// What was found.
        /// </summary>
        public IReadOnlyList<EVFinding>  Findings                        { get; } = [ .. Findings ];

        #endregion

        #region ToJSON()

        /// <summary>
        /// The JSON representation upstream uses.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(
                           new JProperty("index",   Index),
                           new JProperty("status",  Status.AsText())
                       );

            if (Offset                 is not null) json.Add("offset",                 Offset);
            if (ComputedOffset         is not null) json.Add("computedOffset",         ComputedOffset);
            if (ComputedRoundTripDelay is not null) json.Add("computedRoundTripDelay", ComputedRoundTripDelay);
            if (WithinTolerance.HasValue)           json.Add("withinTolerance",        WithinTolerance.Value);
            if (ChainValid.HasValue)                json.Add("chainValid",             ChainValid.Value);

            json.Add("signatureVerification", SignatureVerification.ToJSON());

            if (CountersignatureVerification is not null)
                json.Add("countersignatureVerification", CountersignatureVerification.ToJSON());

            json.Add("findings", new JArray(Findings.Select(finding => finding.ToJSON())));

            return json;

        }

        #endregion

    }

}
