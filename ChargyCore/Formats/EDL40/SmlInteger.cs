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

using System.Numerics;

#endregion

namespace cloud.charging.open.chargy.Formats.EDL40
{

    /// <summary>
    /// An SML integer.
    ///
    /// SML distinguishes signed from unsigned integers, but only while they are
    /// being read: the sign decides how the bytes become a number, and after that
    /// nothing in the EDL40 format asks which of the two it was. So both arrive
    /// here, with the sign already applied.
    ///
    /// The value is a <see cref="BigInteger"/> because SML puts no upper bound on
    /// the length of an integer, and a meter reading that silently wrapped around
    /// would be a wrong reading rather than a rejected one.
    /// </summary>
    /// <param name="Value">The value.</param>
    public sealed class SmlInteger(BigInteger Value) : SmlValue
    {

        /// <summary>
        /// The value.
        /// </summary>
        public BigInteger Value { get; } = Value;

        /// <summary>
        /// Return a text representation of this integer.
        /// </summary>
        public override String ToString()
            => Value.ToString();

    }

}
