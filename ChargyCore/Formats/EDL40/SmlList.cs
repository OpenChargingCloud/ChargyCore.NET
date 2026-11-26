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
    /// An SML list.
    ///
    /// An item may be null, which is how SML says "this optional field was left
    /// out" — as opposed to <see cref="SmlEmpty"/>, which says "this field is
    /// present and empty".
    /// </summary>
    /// <param name="Items">The items.</param>
    public sealed class SmlList(IEnumerable<SmlValue?> Items) : SmlValue
    {

        #region Properties

        /// <summary>
        /// The items.
        /// </summary>
        public IReadOnlyList<SmlValue?>  Items    { get; } = Items.ToArray();

        /// <summary>
        /// The number of items.
        /// </summary>
        public Int32                     Count
            => Items.Count;

        #endregion

        #region ItemAt(Index)

        /// <summary>
        /// The item at the given position, or null when the list is shorter.
        ///
        /// Reading past the end is normal here rather than exceptional: SML lists
        /// grew over the years, and a meter that predates a field simply sends a
        /// shorter list.
        /// </summary>
        /// <param name="Index">A position within the list.</param>
        public SmlValue? ItemAt(Int32 Index)

            => Index >= 0 && Index < Items.Count
                   ? Items[Index]
                   : null;

        #endregion

        /// <summary>
        /// Return a text representation of this list.
        /// </summary>
        public override String ToString()
            => $"[{Items.Count} items]";

    }

}
