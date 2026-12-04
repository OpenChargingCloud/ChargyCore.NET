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

namespace cloud.charging.open.chargy.EV
{

    /// <summary>
    /// What to do with JCS signatures a CTR-EV object already carries when it
    /// is encoded as Metrological CBOR.
    /// </summary>
    public enum EVMcborJCSSignaturePolicy
    {

        /// <summary>
        /// Fail closed whenever the round trip through Metrological CBOR would
        /// change the canonical JSON the existing signatures cover (default).
        /// </summary>
        Strict,

        /// <summary>
        /// Remove "signatures" and "stationCountersignatures" before encoding,
        /// e.g. when the payload is to be signed with COSE instead.
        /// </summary>
        StripSignatures,

        /// <summary>
        /// Encode even when the existing signatures would no longer verify.
        /// </summary>
        AllowRewrite

    }

}
