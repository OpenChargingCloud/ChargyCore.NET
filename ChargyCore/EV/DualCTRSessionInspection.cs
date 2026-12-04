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
    /// The CTR-EV verification of one session of an original charge
    /// transparency record, before merging.
    /// </summary>
    /// <param name="SessionId">The "@id" of the session, as written.</param>
    /// <param name="Verification">Its CTR-EV verification; null without CTR-EV evidence.</param>
    public sealed class DualCTRSessionInspection(JToken?                       SessionId,
                                                 EVSessionVerificationResult?  Verification)
    {

        #region Properties

        /// <summary>
        /// The "@id" of the session, as written.
        /// </summary>
        public JToken?                       SessionId       { get; } = SessionId;

        /// <summary>
        /// Its CTR-EV verification; null without CTR-EV evidence.
        /// </summary>
        public EVSessionVerificationResult?  Verification    { get; } = Verification;

        #endregion

        #region ToJSON()

        /// <summary>
        /// The JSON representation upstream uses.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            EVJSON.AddDefined(json, "sessionId", SessionId);

            if (Verification is not null)
                json.Add("verification", Verification.ToJSON());

            return json;

        }

        #endregion

    }

}
