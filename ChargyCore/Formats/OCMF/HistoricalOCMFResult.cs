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
    /// How the original documents of a charging session came out, each against
    /// the key that was the meter's when it was signed.
    /// </summary>
    /// <param name="Checks">One check per original document.</param>
    public sealed class HistoricalOCMFResult(IEnumerable<BoundOCMFResult> Checks)
    {

        /// <summary>
        /// The time basis: the timestamps the meter signed, not the time of the check.
        /// </summary>
        public const String TimeBasis = "signed-measurement-timestamps";

        /// <summary>
        /// One check per original document.
        /// </summary>
        public IReadOnlyList<BoundOCMFResult>  Checks              { get; } = [ .. Checks ];

        /// <summary>
        /// Whether every original document verified.
        /// </summary>
        public HistoricalOCMFStatus            Status
            => this.Checks.Count > 0 && this.Checks.All(check => check.Status == MeterKeyVerificationStatus.Verified)
                   ? HistoricalOCMFStatus.Verified
                   : HistoricalOCMFStatus.Failed;

        /// <summary>
        /// Whether every original reading verified with its key.
        /// </summary>
        public Boolean                         SignaturesValid
            => this.Checks.Count > 0 && this.Checks.All(check => check.SignaturesValid);

        /// <summary>
        /// How many original documents were checked.
        /// </summary>
        public Int32                           SignatureCount
            => this.Checks.Sum(check => check.SignatureCount);

        /// <summary>
        /// How many readings they held.
        /// </summary>
        public Int32                           MeasurementCount
            => this.Checks.Sum(check => check.MeasurementCount);

    }

}
