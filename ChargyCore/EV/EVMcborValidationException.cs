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

namespace cloud.charging.open.chargy.EV
{

    /// <summary>
    /// Thrown when a CTR-EV object cannot be encoded as, or decoded from,
    /// Metrological CBOR (upstream: EVMcborValidationError). Every issue names
    /// the JSON Pointer of the field it is about.
    /// </summary>
    /// <param name="Message">What went wrong.</param>
    /// <param name="Issues">The fields that were rejected.</param>
    public sealed class EVMcborValidationException(String                          Message,
                                                   IEnumerable<EVMcborFieldIssue>  Issues)

        : Exception(Message)

    {

        #region Properties

        /// <summary>
        /// The fields that were rejected.
        /// </summary>
        public IReadOnlyList<EVMcborFieldIssue> Issues { get; } = [ .. Issues ];

        #endregion

    }

}
