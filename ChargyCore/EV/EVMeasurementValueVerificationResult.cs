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
    /// The verification of one EV measurement value.
    /// </summary>
    /// <param name="Index">The position of the value.</param>
    /// <param name="Status">The verdict.</param>
    /// <param name="SignatureVerification">The verification of its signatures.</param>
    /// <param name="Findings">What was found.</param>
    /// <param name="Reading">The reading as written, when it is valid Metrological Text.</param>
    /// <param name="ChainValid">Whether the hash chain holds at this value.</param>
    /// <param name="MonotonicValid">Whether a cumulative counter is non-negative and did not decrease here.</param>
    /// <param name="CountersignatureVerification">The verification of its station countersignatures.</param>
    public sealed class EVMeasurementValueVerificationResult(Int32                   Index,
                                                             EVVerificationStatus    Status,
                                                             EVSignaturesResult      SignatureVerification,
                                                             IEnumerable<EVFinding>  Findings,
                                                             JToken?                 Reading                       = null,
                                                             Boolean?                ChainValid                    = null,
                                                             Boolean?                MonotonicValid                = null,
                                                             EVSignaturesResult?     CountersignatureVerification  = null)
    {

        #region Properties

        /// <summary>
        /// The position of the value.
        /// </summary>
        public Int32                     Index                           { get; } = Index;

        /// <summary>
        /// The verdict.
        /// </summary>
        public EVVerificationStatus      Status                          { get; } = Status;

        /// <summary>
        /// The reading as written, when it is valid Metrological Text.
        /// </summary>
        public JToken?                   Reading                         { get; } = Reading;

        /// <summary>
        /// Whether the hash chain holds at this value.
        /// </summary>
        public Boolean?                  ChainValid                      { get; } = ChainValid;

        /// <summary>
        /// Whether a cumulative counter is non-negative and did not decrease here.
        /// </summary>
        public Boolean?                  MonotonicValid                  { get; } = MonotonicValid;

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

            EVJSON.AddDefined(json, "reading", Reading);

            if (ChainValid.    HasValue) json.Add("chainValid",     ChainValid.    Value);
            if (MonotonicValid.HasValue) json.Add("monotonicValid", MonotonicValid.Value);

            json.Add("signatureVerification", SignatureVerification.ToJSON());

            if (CountersignatureVerification is not null)
                json.Add("countersignatureVerification", CountersignatureVerification.ToJSON());

            json.Add("findings", new JArray(Findings.Select(finding => finding.ToJSON())));

            return json;

        }

        #endregion

    }

}
