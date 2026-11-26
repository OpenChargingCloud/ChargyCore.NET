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
    /// Who authorized a PCDF charging session, and under which transaction.
    /// </summary>
    /// <param name="IdTag">The token the driver authorized with.</param>
    /// <param name="IdTagType">What kind of token it is, "1" through "5".</param>
    /// <param name="TransactionId">The identification of the transaction.</param>
    public class PCDFSessionInfo(String  IdTag,
                                 String  IdTagType,
                                 String  TransactionId)
    {

        /// <summary>
        /// The token the driver authorized with.
        /// </summary>
        public String  IdTag            { get; } = IdTag;

        /// <summary>
        /// What kind of token it is.
        /// </summary>
        public String  IdTagType        { get; } = IdTagType;

        /// <summary>
        /// The identification of the transaction.
        /// </summary>
        public String  TransactionId    { get; } = TransactionId;

    }

}
