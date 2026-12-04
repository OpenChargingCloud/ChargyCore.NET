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
    /// The verification of one original charge transparency record, before merging.
    /// </summary>
    /// <param name="Document">The verification of its document signatures.</param>
    /// <param name="Sessions">The CTR-EV verification of each of its sessions.</param>
    public sealed class DualCTROriginal(DocumentSignaturesResult               Document,
                                        IEnumerable<DualCTRSessionInspection>  Sessions)
    {

        #region Properties

        /// <summary>
        /// The verification of its document signatures.
        /// </summary>
        public DocumentSignaturesResult                Document    { get; } = Document;

        /// <summary>
        /// The CTR-EV verification of each of its sessions.
        /// </summary>
        public IReadOnlyList<DualCTRSessionInspection>  Sessions    { get; } = [ .. Sessions ];

        #endregion

        #region ToJSON()

        /// <summary>
        /// The JSON representation upstream uses.
        /// </summary>
        public JObject ToJSON()

            => new (
                   new JProperty("document", Document.ToJSON()),
                   new JProperty("sessions", new JArray(Sessions.Select(session => session.ToJSON())))
               );

        #endregion

    }

}
