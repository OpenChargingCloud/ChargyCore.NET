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
    public sealed class BoundOCMFResult
    {

        #region Properties

        /// <summary>
        /// The verdict.
        /// </summary>
        public MeterKeyVerificationStatus      Status                   { get; }

        /// <summary>
        /// Whether every original reading verified with the authorized key.
        /// </summary>
        public Boolean                         SignaturesValid          { get; }

        /// <summary>
        /// How many original documents were checked.
        /// </summary>
        public Int32                           SignatureCount           { get; }

        /// <summary>
        /// How many readings they held.
        /// </summary>
        public Int32                           MeasurementCount         { get; }

        /// <summary>
        /// What the binding says about the time its key was the meter's.
        /// </summary>
        public MeterKeyAssociation             Association
            => Binding.Evidence.Association;

        /// <summary>
        /// The reading times the binding covers, for a historical attestation.
        /// </summary>
        public IReadOnlyList<DateTimeOffset>?  MeasurementTimes
            => Binding.Evidence.MeasurementTimes;

        /// <summary>
        /// Whether the result says the key was the meter's when the readings were
        /// taken: only a historical attestation whose readings all verified does.
        /// </summary>
        public OCMFHistoricalAssociation       HistoricalAssociation    { get; }

        /// <summary>
        /// Which part of the charging session the readings cover.
        /// </summary>
        public OCMFReadingPhase                ReadingPhase             { get; }

        /// <summary>
        /// The binding the readings were checked against.
        /// </summary>
        public MeterKeyBinding                 Binding                  { get; }

        /// <summary>
        /// Why the verdict is what it is.
        /// </summary>
        public String                          Detail                   { get; }

        /// <summary>
        /// The record read anew from the original documents with the authorized key, once it was.
        /// </summary>
        public ChargeTransparencyRecord?       Record                   { get; }

        #endregion

        #region Constructor(s)

        internal BoundOCMFResult(MeterKeyVerificationStatus  Status,
                                 String                      Detail,
                                 MeterKeyBinding             Binding,
                                 OCMFReadingPhase            ReadingPhase,
                                 Int32                       SignatureCount    = 0,
                                 Int32                       MeasurementCount  = 0,
                                 ChargeTransparencyRecord?   Record            = null,
                                 Boolean                     SignaturesValid   = false)
        {

            this.Status                 = Status;
            this.Detail                 = Detail;
            this.Binding                = Binding;
            this.ReadingPhase           = ReadingPhase;
            this.SignatureCount         = SignatureCount;
            this.MeasurementCount       = MeasurementCount;
            this.Record                 = Record;
            this.SignaturesValid        = SignaturesValid;

            this.HistoricalAssociation  = Binding.Evidence.Association == MeterKeyAssociation.HistoricalAttestation &&
                                          SignaturesValid &&
                                          (Status == MeterKeyVerificationStatus.Verified || Status == MeterKeyVerificationStatus.KeyConflict)

                                              ? OCMFHistoricalAssociation.RNOAttestedAtReadingTimes
                                              : OCMFHistoricalAssociation.NotProven;

        }

        #endregion

        #region (override) ToString()

        /// <inheritdoc/>
        public override String ToString()

            => $"{Status}: {Detail}";

        #endregion

    }

}
