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
    /// The verification of a COSE_Sign1 CTR-EV object: the EV's primary
    /// signature, the decoded Metrological CBOR payload and every station
    /// countersignature on its own.
    /// </summary>
    /// <param name="Verified">Whether the primary signature verified and the payload decoded.</param>
    /// <param name="PrimaryVerified">Whether the EV's primary signature verified.</param>
    /// <param name="Countersignatures">The verification of every countersignature.</param>
    /// <param name="CountersignatureCount">How many countersignatures the message carries.</param>
    /// <param name="Algorithm">The name of the primary algorithm, e.g. "ES256".</param>
    /// <param name="Payload">The decoded payload.</param>
    /// <param name="FailureReason">Why the object did not verify.</param>
    /// <param name="CountersignatureVerified">Whether at least one countersignature verified; null without a station key or without countersignatures.</param>
    public sealed class EVObjectCOSEVerificationResult(Boolean                                          Verified,
                                                       Boolean                                          PrimaryVerified,
                                                       IEnumerable<EVObjectCOSECountersignatureResult>  Countersignatures,
                                                       Int32                                            CountersignatureCount,
                                                       String?                                          Algorithm                  = null,
                                                       JToken?                                          Payload                    = null,
                                                       String?                                          FailureReason              = null,
                                                       Boolean?                                         CountersignatureVerified   = null)
    {

        #region Properties

        /// <summary>
        /// Whether the primary signature verified and the payload decoded.
        /// </summary>
        public Boolean                                           Verified                    { get; } = Verified;

        /// <summary>
        /// Whether the EV's primary signature verified.
        /// </summary>
        public Boolean                                           PrimaryVerified             { get; } = PrimaryVerified;

        /// <summary>
        /// The name of the primary algorithm, e.g. "ES256".
        /// </summary>
        public String?                                           Algorithm                   { get; } = Algorithm;

        /// <summary>
        /// The decoded payload, with canonical Metrological Text strings.
        /// </summary>
        public JToken?                                           Payload                     { get; } = Payload;

        /// <summary>
        /// Why the object did not verify.
        /// </summary>
        public String?                                           FailureReason               { get; } = FailureReason;

        /// <summary>
        /// How many countersignatures the message carries.
        /// </summary>
        public Int32                                             CountersignatureCount       { get; } = CountersignatureCount;

        /// <summary>
        /// Whether at least one countersignature verified; null without a
        /// station key or without countersignatures.
        /// </summary>
        public Boolean?                                          CountersignatureVerified    { get; } = CountersignatureVerified;

        /// <summary>
        /// The verification of every countersignature.
        /// </summary>
        public IReadOnlyList<EVObjectCOSECountersignatureResult> Countersignatures           { get; } = [ .. Countersignatures ];

        #endregion

        #region ToJSON()

        /// <summary>
        /// The JSON representation upstream uses.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(
                           new JProperty("verified",         Verified),
                           new JProperty("primaryVerified",  PrimaryVerified)
                       );

            if (Algorithm is not null)
                json.Add("algorithm", Algorithm);

            if (Payload is not null)
                json.Add("payload", Payload.DeepClone());

            if (FailureReason is not null)
                json.Add("failureReason", FailureReason);

            json.Add("countersignatureCount", CountersignatureCount);

            if (CountersignatureVerified.HasValue)
                json.Add("countersignatureVerified", CountersignatureVerified.Value);

            json.Add("countersignatures", new JArray(Countersignatures.Select(countersignature => countersignature.ToJSON())));

            return json;

        }

        #endregion

    }

}
