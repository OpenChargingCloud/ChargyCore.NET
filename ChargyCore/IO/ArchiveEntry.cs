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

namespace cloud.charging.open.chargy.IO
{

    /// <summary>
    /// One file taken out of an archive.
    /// </summary>
    /// <param name="Path">The full path of the file within the archive.</param>
    /// <param name="Data">The contents of the file.</param>
    public readonly record struct ArchiveEntry(String                Path,
                                               ReadOnlyMemory<Byte>  Data)
    {

        /// <summary>
        /// The name of the file, without its directories.
        /// </summary>
        public String Name

            => Path[(Path.LastIndexOf('/') + 1)..];

        /// <summary>
        /// Return a text representation of this archive entry.
        /// </summary>
        public override String ToString()

            => $"{Path} ({Data.Length} byte(s))";

    }

}
