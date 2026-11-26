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
    /// An SML value that is present but carries nothing.
    /// </summary>
    public sealed class SmlEmpty : SmlValue
    {

        /// <summary>
        /// The empty SML value.
        /// </summary>
        public static SmlEmpty Instance { get; } = new ();

        private SmlEmpty()
        { }

        /// <summary>
        /// Return a text representation of this value.
        /// </summary>
        public override String ToString()
            => "empty";

    }

}
