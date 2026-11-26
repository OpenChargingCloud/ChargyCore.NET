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
    /// How the original readings of a charging session came out against a key
    /// the caller vouches for.
    /// </summary>
    public enum MeterKeyVerificationStatus
    {

        /// <summary>
        /// Every original reading verified with the authorized key.
        /// </summary>
        Verified,

        /// <summary>
        /// The key the container brought along is another one; the readings were checked with the authorized key anyway.
        /// </summary>
        KeyConflict,

        /// <summary>
        /// The signed meter or EVSE is not the one the binding is about.
        /// </summary>
        IdentityConflict,

        /// <summary>
        /// What the session displays differs from what the original documents say.
        /// </summary>
        RecordConflict,

        /// <summary>
        /// An original reading does not verify with the authorized key.
        /// </summary>
        InvalidSignature,

        /// <summary>
        /// The input or the key is of a kind this check does not handle.
        /// </summary>
        Unsupported,

        /// <summary>
        /// The binding was not current when the check began or ended.
        /// </summary>
        EvidenceExpired

    }

}
