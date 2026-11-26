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

namespace cloud.charging.open.chargy.LiveLink
{

    /// <summary>
    /// One thing a charging station said while charging was going on.
    /// </summary>
    /// <param name="Timestamp">When this arrived.</param>
    /// <param name="Transport">How it arrived.</param>
    /// <param name="Endpoint">Where it came from.</param>
    /// <param name="Result">
    /// What it turned out to be: a verified charge transparency record, or
    /// whatever else the detector made of it.
    /// </param>
    public class LiveLinkUpdate(DateTimeOffset  Timestamp,
                                TransportType   Transport,
                                String          Endpoint,
                                Object          Result)
    {

        #region Properties

        /// <summary>
        /// When this arrived.
        /// </summary>
        public DateTimeOffset  Timestamp    { get; } = Timestamp;

        /// <summary>
        /// How it arrived.
        /// </summary>
        public TransportType   Transport    { get; } = Transport;

        /// <summary>
        /// Where it came from.
        /// </summary>
        public String          Endpoint     { get; } = Endpoint;

        /// <summary>
        /// What it turned out to be.
        /// </summary>
        public Object          Result       { get; } = Result;

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this update.
        /// </summary>
        public override String ToString()

            => $"{Timestamp:O} {Transport.AsText()} {Endpoint}: {Result.GetType().Name}";

        #endregion

    }

}
