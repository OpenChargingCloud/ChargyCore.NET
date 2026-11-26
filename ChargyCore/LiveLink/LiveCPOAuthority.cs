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

using cloud.charging.open.chargy.Crypto;

#endregion

namespace cloud.charging.open.chargy.LiveLink
{

    /// <summary>
    /// The operator, station and EVSE of a live session, and the document keys
    /// of that operator — as a roaming network vouches for them, not as the
    /// document lists them.
    /// </summary>
    /// <param name="EVSEId">The EVSE.</param>
    /// <param name="ChargingStationId">Its charging station.</param>
    /// <param name="OperatorId">The charging station operator.</param>
    /// <param name="Keys">The operator's document keys.</param>
    public sealed record LiveCPOAuthority(String                            EVSEId,
                                          String                            ChargingStationId,
                                          String                            OperatorId,
                                          IReadOnlyList<DocumentPublicKey>  Keys);

}
