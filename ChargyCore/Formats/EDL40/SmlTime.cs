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

namespace cloud.charging.open.chargy.Formats.EDL40
{

    /// <summary>
    /// How an SML value says when it was measured.
    /// </summary>
    /// <param name="Kind">Whether this is a seconds index, a timestamp, or a local timestamp.</param>
    /// <param name="Timestamp">Seconds since the UNIX epoch, or the seconds index.</param>
    /// <param name="LocalOffsetMinutes">The offset of the meter's local time, in minutes.</param>
    /// <param name="SeasonOffsetMinutes">The offset of the meter's summer time, in minutes.</param>
    public class SmlTime(SmlTimeKind  Kind,
                         Int64        Timestamp,
                         Int64        LocalOffsetMinutes   = 0,
                         Int64        SeasonOffsetMinutes  = 0)
    {

        #region Properties

        /// <summary>
        /// Whether this is a seconds index, a timestamp, or a local timestamp.
        /// </summary>
        public SmlTimeKind  Kind                   { get; } = Kind;

        /// <summary>
        /// Seconds since the UNIX epoch, or the seconds index.
        /// </summary>
        public Int64        Timestamp              { get; } = Timestamp;

        /// <summary>
        /// The offset of the meter's local time, in minutes.
        /// </summary>
        public Int64        LocalOffsetMinutes     { get; } = LocalOffsetMinutes;

        /// <summary>
        /// The offset of the meter's summer time, in minutes.
        /// </summary>
        public Int64        SeasonOffsetMinutes    { get; } = SeasonOffsetMinutes;

        #endregion

        #region LocalEpoch

        /// <summary>
        /// The moment as the meter's own clock reads it.
        ///
        /// This is what goes into the signed buffer: an EDL40 meter signs the time
        /// it displays, not the UTC instant behind it. The two differ by exactly
        /// the German winter or summer time offset, so treating one as the other
        /// invalidates every signature for half the year.
        /// </summary>
        public Int64 LocalEpoch

            => Timestamp + (LocalOffsetMinutes + SeasonOffsetMinutes) * 60;

        #endregion

        #region UTCTimestamp

        /// <summary>
        /// The moment as a point in time.
        /// </summary>
        public DateTimeOffset UTCTimestamp

            => DateTimeOffset.FromUnixTimeSeconds(Timestamp);

        #endregion

    }

}
