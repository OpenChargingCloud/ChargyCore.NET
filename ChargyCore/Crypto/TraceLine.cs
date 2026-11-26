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

namespace cloud.charging.open.chargy.Crypto
{

    /// <summary>
    /// One field of a signed buffer: what it means, what it says, and which bytes
    /// it occupies.
    /// </summary>
    /// <param name="Id">
    /// The name of the field. Either a literal label or an i18n message key,
    /// depending on <paramref name="IsLocalizable"/>.
    /// </param>
    /// <param name="Value">The value of the field, as shown to a user.</param>
    /// <param name="ValueHEX">The bytes of the field within the signed buffer, hexadecimal.</param>
    /// <param name="IsLocalizable">Whether <paramref name="Id"/> is an i18n message key.</param>
    public readonly record struct TraceLine(String   Id,
                                            String   Value,
                                            String   ValueHEX,
                                            Boolean  IsLocalizable = false)
    {

        /// <summary>
        /// Return a text representation of this trace line.
        /// </summary>
        public override String ToString()

            => $"{Id}: {Value} ({ValueHEX})";

    }

}
