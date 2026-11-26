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
    /// The original OCMF documents of a charging session, and the keys its
    /// container brought along.
    /// </summary>
    /// <param name="Documents">The original documents, each once, in the order they were read.</param>
    /// <param name="MeterSerialNumber">The one meter the readings were taken on.</param>
    /// <param name="ContainerKeys">The keys the container brought along, if any.</param>
    public sealed record OCMFSessionMaterial(IReadOnlyList<String>            Documents,
                                             String                           MeterSerialNumber,
                                             IReadOnlyList<OCMFContainerKey>  ContainerKeys);

}
