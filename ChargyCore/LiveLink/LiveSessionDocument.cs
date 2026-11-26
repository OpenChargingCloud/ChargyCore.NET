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

using Newtonsoft.Json.Linq;

#endregion

namespace cloud.charging.open.chargy.LiveLink
{

    /// <summary>
    /// A live session document as it was read and checked: the original JSON,
    /// who it is about, its signed readings so far, and the reference the next
    /// update has to name.
    /// </summary>
    /// <param name="JSON">The document, as it was read.</param>
    /// <param name="Id">Its "@id".</param>
    /// <param name="EVSEId">The EVSE it is about.</param>
    /// <param name="MeterSerialNumber">The meter of that EVSE.</param>
    /// <param name="Readings">The original OCMF documents received so far, cumulative.</param>
    /// <param name="Reference">The SHA-256 of the canonical document, lowercase hexadecimal: what its successor names in "updates".</param>
    public sealed record LiveSessionDocument(JObject                JSON,
                                             String                 Id,
                                             String                 EVSEId,
                                             String                 MeterSerialNumber,
                                             IReadOnlyList<String>  Readings,
                                             String                 Reference);

}
