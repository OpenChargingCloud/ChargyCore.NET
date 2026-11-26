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
    /// What a meter key binding says about the time its key was the meter's.
    /// </summary>
    public enum MeterKeyAssociation
    {

        /// <summary>
        /// The key is the meter's now, as observed; nothing is said about earlier readings.
        /// </summary>
        CurrentSnapshot,

        /// <summary>
        /// The key was the meter's at the reading times the binding names.
        /// </summary>
        HistoricalAttestation

    }

}
