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
    /// Extension methods for the severity of CTR-EV findings.
    /// </summary>
    public static class EVFindingSeverityExtensions
    {

        /// <summary>
        /// The text upstream uses: "informational", "warning" or "error".
        /// </summary>
        /// <param name="Severity">A severity.</param>
        public static String AsText(this EVFindingSeverity Severity)

            => Severity switch {
                   EVFindingSeverity.Informational  => "informational",
                   EVFindingSeverity.Warning        => "warning",
                   _                                => "error"
               };

    }

    /// <summary>
    /// How serious a CTR-EV finding is.
    /// </summary>
    public enum EVFindingSeverity
    {

        /// <summary>
        /// Worth knowing, no reservation.
        /// </summary>
        Informational,

        /// <summary>
        /// A reservation.
        /// </summary>
        Warning,

        /// <summary>
        /// The evidence does not hold.
        /// </summary>
        Error

    }

}
