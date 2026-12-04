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
    /// The clock offset (peer minus EV) a clock comparison series gives for
    /// one EV timestamp.
    /// </summary>
    /// <param name="Offset">The offset as Metrological Text, e.g. "120 ms".</param>
    /// <param name="OffsetMs">The offset in milliseconds.</param>
    /// <param name="UncertaintyMs">Its uncertainty in milliseconds.</param>
    /// <param name="Interpolated">Whether it lies between two samples rather than on one.</param>
    public sealed class ClockOffsetEstimate(String        Offset,
                                            ExactDecimal  OffsetMs,
                                            ExactDecimal  UncertaintyMs,
                                            Boolean       Interpolated)
    {

        #region Properties

        /// <summary>
        /// The offset as Metrological Text, e.g. "120 ms".
        /// </summary>
        public String        Offset           { get; } = Offset;

        /// <summary>
        /// The offset in milliseconds.
        /// </summary>
        public ExactDecimal  OffsetMs         { get; } = OffsetMs;

        /// <summary>
        /// Its uncertainty in milliseconds.
        /// </summary>
        public ExactDecimal  UncertaintyMs    { get; } = UncertaintyMs;

        /// <summary>
        /// Whether it lies between two samples rather than on one.
        /// </summary>
        public Boolean       Interpolated     { get; } = Interpolated;

        #endregion

    }

}
