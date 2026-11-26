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
    /// An SML octet string: raw bytes, used for identifications, OBIS codes and
    /// signatures.
    /// </summary>
    /// <param name="Bytes">The bytes.</param>
    public sealed class SmlOctetString(Byte[] Bytes) : SmlValue
    {

        /// <summary>
        /// The bytes.
        /// </summary>
        public Byte[] Bytes { get; } = Bytes;

        /// <summary>
        /// Return a text representation of this octet string.
        /// </summary>
        public override String ToString()
            => Convert.ToHexStringLower(Bytes);

    }

}
