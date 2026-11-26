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
    /// The SML "GetListRes" message: a set of readings from one meter, signed as
    /// a whole.
    /// </summary>
    /// <param name="ServerId">The identification of the meter that produced the readings.</param>
    /// <param name="ListName">An optional OBIS code naming what kind of list this is.</param>
    /// <param name="ValueList">The readings.</param>
    /// <param name="ListSignature">The signature over the readings.</param>
    public class SmlGetListRes(Byte[]                     ServerId,
                               Byte[]?                    ListName,
                               IEnumerable<SmlListEntry>  ValueList,
                               Byte[]                     ListSignature)
    {

        #region Properties

        /// <summary>
        /// The identification of the meter that produced the readings.
        /// </summary>
        public Byte[]                       ServerId         { get; } = ServerId;

        /// <summary>
        /// An optional OBIS code naming what kind of list this is.
        /// </summary>
        public Byte[]?                      ListName         { get; } = ListName;

        /// <summary>
        /// The readings.
        /// </summary>
        public IReadOnlyList<SmlListEntry>  ValueList        { get; } = ValueList.ToArray();

        /// <summary>
        /// The signature over the readings.
        /// </summary>
        public Byte[]                       ListSignature    { get; } = ListSignature;

        #endregion

        #region FindEntryByOBIS(OBISHex)

        /// <summary>
        /// The reading with the given OBIS code, or null when the meter did not
        /// send one.
        /// </summary>
        /// <param name="OBISHex">An OBIS code, hexadecimal.</param>
        public SmlListEntry? FindEntryByOBIS(String OBISHex)
        {

            var target = OBISHex.ToLowerInvariant();

            foreach (var entry in ValueList)
                if (entry.ObjectName is not null &&
                    Convert.ToHexStringLower(entry.ObjectName) == target)
                {
                    return entry;
                }

            return null;

        }

        #endregion

    }

}
