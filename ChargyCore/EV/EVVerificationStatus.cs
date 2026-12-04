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
    /// Extension methods for CTR-EV verification states.
    /// </summary>
    public static class EVVerificationStatusExtensions
    {

        /// <summary>
        /// The text upstream uses: "valid", "unsigned", "warning" or "invalid".
        /// </summary>
        /// <param name="Status">A CTR-EV verification status.</param>
        public static String AsText(this EVVerificationStatus Status)

            => Status switch {
                   EVVerificationStatus.Valid     => "valid",
                   EVVerificationStatus.Unsigned  => "unsigned",
                   EVVerificationStatus.Warning   => "warning",
                   _                              => "invalid"
               };

        /// <summary>
        /// The worse of two states, in the order valid &lt; unsigned &lt; warning &lt; invalid.
        /// </summary>
        /// <param name="Current">A CTR-EV verification status.</param>
        /// <param name="Next">Another one.</param>
        public static EVVerificationStatus Worst(this EVVerificationStatus Current, EVVerificationStatus Next)

            => Next > Current ? Next : Current;

        /// <summary>
        /// The worst of the given states, or valid when there are none.
        /// </summary>
        /// <param name="Statuses">CTR-EV verification states.</param>
        public static EVVerificationStatus Worst(params IEnumerable<EVVerificationStatus> Statuses)

            => Statuses.Aggregate(EVVerificationStatus.Valid, (current, next) => current.Worst(next));

    }

    /// <summary>
    /// The verdict on a piece of CTR-EV evidence, ordered from best to worst.
    /// </summary>
    public enum EVVerificationStatus
    {

        /// <summary>
        /// Signed by an authorized key and consistent.
        /// </summary>
        Valid,

        /// <summary>
        /// Consistent, but not signed.
        /// </summary>
        Unsigned,

        /// <summary>
        /// Consistent, but with reservations.
        /// </summary>
        Warning,

        /// <summary>
        /// Inconsistent or wrongly signed.
        /// </summary>
        Invalid

    }

}
