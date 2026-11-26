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

using org.GraphDefined.Vanaheimr.Illias;

#endregion

namespace cloud.charging.open.chargy.Formats.PTB
{

    /// <summary>
    /// A PTB container was rejected, with everything found wrong.
    /// </summary>
    /// <param name="Message">A summary of the rejection.</param>
    /// <param name="Issues">Everything found wrong.</param>
    /// <param name="Certainty">How sure we are that this was meant to be a PTB container.</param>
    public class PTBValidationResult(I18NString                     Message,
                                     IEnumerable<PTBValidationIssue>  Issues,
                                     Double                         Certainty = 1)

        : SessionCryptoResult(SessionVerificationResult.InvalidSessionFormat,
                              Message,
                              Certainty: Certainty)

    {

        /// <summary>
        /// Everything found wrong.
        /// </summary>
        public IReadOnlyList<PTBValidationIssue> Issues { get; } = Issues.ToArray();

    }

}
