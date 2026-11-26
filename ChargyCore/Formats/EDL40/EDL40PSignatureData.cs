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

using System.Numerics;

#endregion

namespace cloud.charging.open.chargy.Formats.EDL40
{

    /// <summary>
    /// An EDL40 document: one signed meter reading.
    ///
    /// A charging session therefore needs at least two of these — one from the
    /// start and one from the end — and what an EV driver was billed for is the
    /// difference between them.
    /// </summary>
    public class EDL40PSignatureData : AEDL40SignatureData
    {

        #region Properties

        /// <summary>
        /// Which of the two SML layouts this is.
        /// </summary>
        public override EDL40Variant  Variant    => EDL40Variant.EDL_40_P;

        /// <summary>
        /// The version of the signature format.
        /// </summary>
        public required Int64         Version           { get; init; }

        /// <summary>
        /// Whether the meter is an eMobility charging controller, which encodes
        /// its status word differently from a plain meter.
        /// </summary>
        public required Boolean       IsEMOC            { get; init; }

        /// <summary>
        /// The unit of the reading, as a DLMS/COSEM code.
        /// </summary>
        public required Int32         Unit              { get; init; }

        /// <summary>
        /// The scale of the reading, as a power of ten.
        /// </summary>
        public required Int32         Scaler            { get; init; }

        /// <summary>
        /// The meter reading itself.
        /// </summary>
        public required BigInteger    MeterValue        { get; init; }

        /// <summary>
        /// The OBIS code of the reading.
        /// </summary>
        public required Byte[]        ObisId            { get; init; }

        /// <summary>
        /// The status word of the meter.
        /// </summary>
        public required Int32         Status            { get; init; }

        /// <summary>
        /// When the meter took the reading.
        /// </summary>
        public required DateTimeOffset MeterTimestamp   { get; init; }

        #endregion


        #region (static) Build(GetListRes)

        /// <summary>
        /// Rebuild the 320 bytes an EDL40 meter signed.
        /// </summary>
        /// <param name="GetListRes">A signed list of readings.</param>
        /// <exception cref="EDL40ValidationException">When the readings do not make up an EDL40 document.</exception>
        public static EDL40PSignatureData Build(SmlGetListRes GetListRes)
        {

            var listSignature     = GetListRes.ListSignature;

            // A 66 byte signature is what an eMobility charging controller sends.
            var isEMOC            = listSignature.Length == 66;

            var signedValueEntry  = GetListRes.FindEntryByOBIS(OBIS_SignedValue)
                                        ?? GetListRes.FindEntryByOBIS(OBIS_SignedValue2)
                                        ?? throw new EDL40ValidationException("MISSING_FIELD", "EDL40: missing signed value entry");

            var contractEntry     = GetListRes.FindEntryByOBIS(OBIS_ContractId);
            var paginationEntry   = GetListRes.FindEntryByOBIS(OBIS_EDLPagination);
            var secondsIndexEntry = GetListRes.FindEntryByOBIS(OBIS_EDLSecondsIndex);
            var versionEntry      = GetListRes.FindEntryByOBIS(OBIS_SignatureVersion);

            var unit              = signedValueEntry.Unit ?? 0;

            if (unit != RequiredUnit)
                throw new EDL40ValidationException("INVALID_UNIT", "EDL40: unit must be 30 (Wh)");

            var scaler            = signedValueEntry.Scaler ?? 0;
            var meterValue        = ValueOf(signedValueEntry);
            var obisId            = signedValueEntry.ObjectName ?? new Byte[6];
            var contractId        = ContractIdOf(contractEntry);

            #region The status word, which an eMobility charging controller scatters over 32 bits

            var status = 0;

            if (signedValueEntry.Status is SmlInteger statusValue)
            {

                var status32 = (UInt32) (statusValue.Value & UInt32.MaxValue);

                status = isEMOC
                             ? TransformEMOCStatus(status32)
                             : (Int32) (status32 & 0xff);

            }

            #endregion

            var pagination        = CounterOf(paginationEntry?.  Value);
            var secondsIndex      = CounterOf(secondsIndexEntry?.Value);
            var version           = CounterOf(versionEntry?.     Value);

            #region The 320 bytes, in the order the meter assembles them

            var signedData = new Byte[SignedDataLength];
            var buffer     = signedData.AsSpan();

            WriteBytes (buffer, GetListRes.ServerId,                     0,  10);   //   0.. 10  the meter
            WriteTime  (buffer, signedValueEntry,                       10);        //  10.. 14  when it was read, meter local time
            buffer[14] = (Byte) status;                                             //  14.. 15
            WriteUInt32(buffer, (UInt32) secondsIndex,                  15);        //  15.. 19
            WriteUInt32(buffer, (UInt32) pagination,                    19);        //  19.. 23
            WriteBytes (buffer, obisId,                                 23,   6);   //  23.. 29  what was read
            buffer[29] = (Byte) unit;                                               //  29.. 30  1e => 30 => Wh
            buffer[30] = (Byte) scaler;                                             //  30.. 31
            WriteInt64 (buffer, meterValue,                             31);        //  31.. 39  the reading itself
            WriteBytes (buffer, LastTwoBytes(listSignature),            39,   2);   //  39.. 41
            WriteBytes (buffer, contractId,                             41, 128);   //  41..169  the token the driver authorized with

            if (contractEntry is not null)
                WriteTime(buffer, contractEntry,                       169);        // 169..173

            #endregion

            return new EDL40PSignatureData {
                       SignedData      = signedData,
                       ListSignature   = listSignature,
                       ServerId        = GetListRes.ServerId,
                       ContractId      = contractId,
                       Pagination      = pagination,
                       Version         = version,
                       IsEMOC          = isEMOC,
                       Unit            = unit,
                       Scaler          = scaler,
                       MeterValue      = meterValue,
                       ObisId          = obisId,
                       Status          = status,
                       MeterTimestamp  = signedValueEntry.ValueTime?.UTCTimestamp
                                             ?? DateTimeOffset.UnixEpoch
                   };

        }

        #endregion

        #region (static) TransformEMOCStatus(Status)

        /// <summary>
        /// Collect the eight status bits an eMobility charging controller spreads
        /// across its 32 bit status word.
        ///
        /// The mapping is not a compression of the word — it picks six specific
        /// bits and leaves bits 1 and 2 of the result clear, because a charging
        /// controller has no equivalent of them.
        /// </summary>
        /// <param name="Status">The 32 bit status word of the controller.</param>
        public static Int32 TransformEMOCStatus(UInt32 Status)
        {

            var result = 0;

            void Map(Int32 TargetBit, Int32 SourceBit)
            {
                if ((Status & (1u << SourceBit)) != 0)
                    result |= 1 << TargetBit;
            }

            Map(0, 17);
            Map(3, 31);
            Map(4, 16);
            Map(5, 11);
            Map(6,  9);
            Map(7,  8);

            return result & 0xff;

        }

        #endregion

    }

}
