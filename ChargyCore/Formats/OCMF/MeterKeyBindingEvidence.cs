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

namespace cloud.charging.open.chargy.Formats.OCMF
{

    /// <summary>
    /// Where a meter key binding comes from, and how long it may be relied on.
    /// </summary>
    /// <param name="VerifiedAt">When the caller verified its trust evidence.</param>
    /// <param name="ValidUntil">Until when that verification may be relied on.</param>
    /// <param name="Association">What the binding says about the time the key was the meter's.</param>
    /// <param name="RoamingNetworkId">The roaming network that vouches for the key.</param>
    /// <param name="RoamingNetworkOperatorId">The operator of that roaming network.</param>
    /// <param name="CommitId">The commit of the network's key statements the key was found in.</param>
    /// <param name="Revision">The revision of that commit.</param>
    /// <param name="TreeRoot">The root of the tree the commit belongs to.</param>
    /// <param name="KeyStatementDigest">The digest of the key statement.</param>
    /// <param name="MeasurementTimes">For a historical attestation: the reading times it covers.</param>
    /// <param name="HistoricalStatementDigest">For a historical attestation: the digest of the historical statement, or null.</param>
    /// <param name="AttestationValidUntil">For a historical attestation: no reading after this instant is covered, or null.</param>
    public sealed record MeterKeyBindingEvidence(DateTimeOffset                  VerifiedAt,
                                                 DateTimeOffset                  ValidUntil,
                                                 MeterKeyAssociation             Association,
                                                 String                          RoamingNetworkId,
                                                 String                          RoamingNetworkOperatorId,
                                                 String                          CommitId,
                                                 UInt64                          Revision,
                                                 String                          TreeRoot,
                                                 String                          KeyStatementDigest,
                                                 IReadOnlyList<DateTimeOffset>?  MeasurementTimes   = null,
                                                 String?                         HistoricalStatementDigest = null,
                                                 DateTimeOffset?                 AttestationValidUntil     = null);

}
