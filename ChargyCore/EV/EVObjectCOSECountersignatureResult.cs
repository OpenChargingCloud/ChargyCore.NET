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
    /// The verification of one RFC 9338 station countersignature on a
    /// COSE_Sign1 CTR-EV object.
    /// </summary>
    /// <param name="Index">The position of the countersignature.</param>
    /// <param name="Verified">Whether the countersignature verified.</param>
    /// <param name="Algorithm">The name of its algorithm, e.g. "ES256".</param>
    /// <param name="Reason">Why it did not verify.</param>
    public sealed class EVObjectCOSECountersignatureResult(Int32    Index,
                                                           Boolean  Verified,
                                                           String?  Algorithm  = null,
                                                           String?  Reason     = null)
    {

        #region Properties

        /// <summary>
        /// The position of the countersignature.
        /// </summary>
        public Int32    Index        { get; } = Index;

        /// <summary>
        /// The name of its algorithm, e.g. "ES256".
        /// </summary>
        public String?  Algorithm    { get; } = Algorithm;

        /// <summary>
        /// Whether the countersignature verified.
        /// </summary>
        public Boolean  Verified     { get; } = Verified;

        /// <summary>
        /// Why it did not verify.
        /// </summary>
        public String?  Reason       { get; } = Reason;

        #endregion

        #region ToJSON()

        /// <summary>
        /// The JSON representation upstream uses: { index, algorithm?, verified, reason? }.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(new JProperty("index", Index));

            if (Algorithm is not null)
                json.Add("algorithm", Algorithm);

            json.Add("verified", Verified);

            if (Reason is not null)
                json.Add("reason", Reason);

            return json;

        }

        #endregion

    }

}
