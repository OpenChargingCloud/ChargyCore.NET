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

namespace cloud.charging.open.chargy.Formats.PTB
{

    /// <summary>
    /// One thing wrong with a PTB container, and where it is.
    /// </summary>
    /// <param name="Path">Where the problem is, as a JSON path.</param>
    /// <param name="Message">What is wrong with it.</param>
    public class PTBValidationIssue(String  Path,
                                    String  Message)
    {

        /// <summary>
        /// Where the problem is, as a JSON path.
        /// </summary>
        public String  Path       { get; } = Path;

        /// <summary>
        /// What is wrong with it.
        /// </summary>
        public String  Message    { get; } = Message;

        /// <summary>
        /// Return a text representation of this issue.
        /// </summary>
        public override String ToString()
            => $"{Path} {Message}";

    }

}
