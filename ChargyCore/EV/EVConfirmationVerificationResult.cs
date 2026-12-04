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
    /// The verification of one EV confirmation.
    /// </summary>
    /// <param name="ConfirmationId">The "@id" of the confirmation, as written.</param>
    /// <param name="Index">The position of the confirmation.</param>
    /// <param name="Decision">"accepted", "rejected" or "acknowledged", as written.</param>
    /// <param name="Status">The verdict.</param>
    /// <param name="SignatureVerification">The verification of its signatures.</param>
    /// <param name="Findings">What was found.</param>
    /// <param name="SequenceNumber">The sequence number, as written.</param>
    /// <param name="ErrorCode">The error code of a rejection, as written.</param>
    /// <param name="ErrorUrn">The error URN, as written.</param>
    /// <param name="Description">The description, as written.</param>
    /// <param name="StationReadingMatched">Whether the station reading it refers to was found uniquely; null when undecidable.</param>
    /// <param name="EVReadingMatched">Whether the EV reading it refers to was found uniquely; null without a reference.</param>
    /// <param name="ChainValid">Whether the confirmation hash chain holds at this confirmation.</param>
    /// <param name="CountersignatureVerification">The verification of its station countersignatures.</param>
    public sealed class EVConfirmationVerificationResult(JToken?                 ConfirmationId,
                                                         Int32                   Index,
                                                         JToken?                 Decision,
                                                         EVVerificationStatus    Status,
                                                         EVSignaturesResult      SignatureVerification,
                                                         IEnumerable<EVFinding>  Findings,
                                                         JToken?                 SequenceNumber                = null,
                                                         JToken?                 ErrorCode                     = null,
                                                         JToken?                 ErrorUrn                      = null,
                                                         JToken?                 Description                   = null,
                                                         Boolean?                StationReadingMatched         = null,
                                                         Boolean?                EVReadingMatched              = null,
                                                         Boolean?                ChainValid                    = null,
                                                         EVSignaturesResult?     CountersignatureVerification  = null)
    {

        #region Properties

        /// <summary>
        /// The "@id" of the confirmation, as written.
        /// </summary>
        public JToken?                   ConfirmationId                  { get; } = ConfirmationId;

        /// <summary>
        /// The position of the confirmation.
        /// </summary>
        public Int32                     Index                           { get; } = Index;

        /// <summary>
        /// The sequence number, as written.
        /// </summary>
        public JToken?                   SequenceNumber                  { get; } = SequenceNumber;

        /// <summary>
        /// "accepted", "rejected" or "acknowledged", as written.
        /// </summary>
        public JToken?                   Decision                        { get; } = Decision;

        /// <summary>
        /// The error code of a rejection, as written.
        /// </summary>
        public JToken?                   ErrorCode                       { get; } = ErrorCode;

        /// <summary>
        /// The error URN, as written.
        /// </summary>
        public JToken?                   ErrorUrn                        { get; } = ErrorUrn;

        /// <summary>
        /// The description, as written.
        /// </summary>
        public JToken?                   Description                     { get; } = Description;

        /// <summary>
        /// The verdict.
        /// </summary>
        public EVVerificationStatus      Status                          { get; } = Status;

        /// <summary>
        /// Whether the station reading it refers to was found uniquely; null when undecidable.
        /// </summary>
        public Boolean?                  StationReadingMatched           { get; } = StationReadingMatched;

        /// <summary>
        /// Whether the EV reading it refers to was found uniquely; null without a reference.
        /// </summary>
        public Boolean?                  EVReadingMatched                { get; } = EVReadingMatched;

        /// <summary>
        /// Whether the confirmation hash chain holds at this confirmation.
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

            var json = new JObject();

            EVJSON.AddDefined(json, "confirmationId",  ConfirmationId);
            json.Add("index", Index);
            EVJSON.AddDefined(json, "sequenceNumber",  SequenceNumber);
            EVJSON.AddDefined(json, "decision",        Decision);
            EVJSON.AddDefined(json, "errorCode",       ErrorCode);
            EVJSON.AddDefined(json, "errorUrn",        ErrorUrn);
            EVJSON.AddDefined(json, "description",     Description);

            json.Add("status", Status.AsText());

            if (StationReadingMatched.HasValue) json.Add("stationReadingMatched", StationReadingMatched.Value);
            if (EVReadingMatched.     HasValue) json.Add("evReadingMatched",      EVReadingMatched.     Value);
            if (ChainValid.           HasValue) json.Add("chainValid",            ChainValid.           Value);

            json.Add("signatureVerification", SignatureVerification.ToJSON());

            if (CountersignatureVerification is not null)
                json.Add("countersignatureVerification", CountersignatureVerification.ToJSON());

            json.Add("findings", new JArray(Findings.Select(finding => finding.ToJSON())));

            return json;

        }

        #endregion

    }

}
