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
    /// A metrological field of a CTR-EV object that cannot be encoded or
    /// decoded as Metrological CBOR.
    /// </summary>
    /// <param name="Path">The JSON Pointer of the field, e.g. "/values/0/value".</param>
    /// <param name="Reason">Why the field was rejected.</param>
    public sealed class EVMcborFieldIssue(String  Path,
                                          String  Reason)
    {

        #region Properties

        /// <summary>
        /// The JSON Pointer of the field, e.g. "/values/0/value".
        /// </summary>
        public String  Path      { get; } = Path;

        /// <summary>
        /// Why the field was rejected.
        /// </summary>
        public String  Reason    { get; } = Reason;

        #endregion

        #region ToJSON()

        /// <summary>
        /// The JSON representation upstream uses: { path, reason }.
        /// </summary>
        public JObject ToJSON()

            => new (
                   new JProperty("path",    Path),
                   new JProperty("reason",  Reason)
               );

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this issue.
        /// </summary>
        public override String ToString()

            => $"{Path}: {Reason}";

        #endregion

    }

}
