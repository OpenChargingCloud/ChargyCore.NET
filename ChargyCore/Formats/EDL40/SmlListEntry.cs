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
    /// One entry of an SML value list: a single reading, with the OBIS code that
    /// says what was read.
    /// </summary>
    public class SmlListEntry
    {

        /// <summary>
        /// The OBIS code of the reading.
        /// </summary>
        public Byte[]?    ObjectName        { get; init; }

        /// <summary>
        /// The status word of the meter.
        /// </summary>
        public SmlValue?  Status            { get; init; }

        /// <summary>
        /// When the value was measured.
        /// </summary>
        public SmlTime?   ValueTime         { get; init; }

        /// <summary>
        /// The unit of the value, as a DLMS/COSEM code.
        /// </summary>
        public Int32?     Unit              { get; init; }

        /// <summary>
        /// The scale of the value, as a power of ten.
        /// </summary>
        public Int32?     Scaler            { get; init; }

        /// <summary>
        /// The value itself.
        /// </summary>
        public SmlValue?  Value             { get; init; }

        /// <summary>
        /// An optional signature over this single entry.
        /// </summary>
        public Byte[]?    ValueSignature    { get; init; }

    }

}
