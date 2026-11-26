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

namespace cloud.charging.open.chargy.Formats.PCDF
{

    /// <summary>
    /// A PCDF document is not shaped the way it claims to be.
    /// </summary>
    /// <param name="Code">A stable, language-neutral code for the reason.</param>
    /// <param name="Message">What went wrong.</param>
    /// <param name="Field">The field the reason is about, if any.</param>
    public class PCDFParseException(String   Code,
                                    String   Message,
                                    String?  Field = null) : Exception(Message)
    {

        /// <summary>
        /// A stable, language-neutral code for the reason.
        /// </summary>
        public String   Code     { get; } = Code;

        /// <summary>
        /// The field the reason is about, if any.
        /// </summary>
        public String?  Field    { get; } = Field;

    }

}
