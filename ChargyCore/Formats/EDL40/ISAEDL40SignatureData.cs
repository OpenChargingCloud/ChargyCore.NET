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
    /// An ISA document: a start and a stop reading in one signed message.
    ///
    /// A single ISA message is therefore already a whole charging session, which
    /// is why it also names itself — as a start, an intermediate update, or the
    /// final reading of the session.
    /// </summary>
    public class ISAEDL40SignatureData : AEDL40SignatureData
    {

        #region Properties

        /// <summary>
        /// Which of the two SML layouts this is.
        /// </summary>
        public override EDL40Variant   Variant    => EDL40Variant.ISA_EDL_40_P;

        /// <summary>
        /// The signature over the readings, without its two trailing bytes.
        /// </summary>
        public required Byte[]         DataSignature      { get; init; }

        /// <summary>
        /// The OBIS code naming what kind of list this is.
        /// </summary>
        public required Byte[]?        ListName           { get; init; }

        /// <summary>
        /// The unit of the readings, as a DLMS/COSEM code.
        /// </summary>
        public required Int32          Unit               { get; init; }

        /// <summary>
        /// The meter reading at the end of the charging session.
        /// </summary>
        public required BigInteger     ActualECValue      { get; init; }

        /// <summary>
        /// The scale of the reading at the end of the charging session.
        /// </summary>
        public required Int32          ActualECScaler     { get; init; }

        /// <summary>
        /// The OBIS code of the reading at the end of the charging session.
        /// </summary>
        public required Byte[]         ActualECObis       { get; init; }

        /// <summary>
        /// The status word at the end of the charging session.
        /// </summary>
        public required Byte[]         ActualECStatus     { get; init; }

        /// <summary>
        /// When the reading at the end of the charging session was taken.
        /// </summary>
        public required DateTimeOffset ActualECTimestamp  { get; init; }

        /// <summary>
        /// The meter reading at the start of the charging session.
        /// </summary>
        public required BigInteger     StartECValue       { get; init; }

        /// <summary>
        /// The scale of the reading at the start of the charging session.
        /// </summary>
        public required Int32          StartECScaler      { get; init; }

        /// <summary>
        /// The OBIS code of the reading at the start of the charging session.
        /// </summary>
        public required Byte[]         StartECObis        { get; init; }

        /// <summary>
        /// The status word at the start of the charging session.
        /// </summary>
        public required Byte[]         StartECStatus      { get; init; }

        /// <summary>
        /// When the reading at the start of the charging session was taken.
        /// </summary>
        public required DateTimeOffset StartECTimestamp   { get; init; }

        #endregion

        #region ListNameContext

        /// <summary>
        /// Whether this message is the start, an update, or the end of a charging
        /// session.
        /// </summary>
        public String ListNameContext

            => ContextOf(ListName);

        #endregion


        #region (static) Build(GetListRes)

        /// <summary>
        /// Rebuild the 320 bytes an ISA meter signed.
        /// </summary>
        /// <param name="GetListRes">A signed list of readings.</param>
        /// <exception cref="EDL40ValidationException">When the readings do not make up an ISA document.</exception>
        public static ISAEDL40SignatureData Build(SmlGetListRes GetListRes)
        {

            var contractEntry    = RequireEntry(GetListRes, OBIS_ContractId,    "contract-id");
            var startEntry       = RequireEntry(GetListRes, OBIS_StartEC,       "start-ec");
            var actualEntry      = RequireEntry(GetListRes, OBIS_ActualEC,      "actual-ec");
            var paginationEntry  = RequireEntry(GetListRes, OBIS_ISAPagination, "pagination");
            var esthEntry        = RequireEntry(GetListRes, OBIS_ESTH,          "esth");

            var actualUnit       = actualEntry.Unit ?? 0;
            var startUnit        = startEntry. Unit ?? 0;

            if (actualUnit != RequiredUnit ||
                startUnit  != RequiredUnit)
            {
                throw new EDL40ValidationException("INVALID_UNIT", "ISA: unit must be 30 (Wh)");
            }

            if (paginationEntry.Value is not SmlInteger paginationValue)
                throw new EDL40ValidationException("MISSING_FIELD", "ISA: pagination is not an unsigned integer");

            var contractId       = ContractIdOf(contractEntry);
            var esth             = SmlReader.AsOctetString(esthEntry.Value) ?? new Byte[20];
            var actualStatus     = Status8Of(actualEntry);
            var startStatus      = Status8Of(startEntry);
            var actualValue      = ValueOf  (actualEntry);
            var startValue       = ValueOf  (startEntry);
            var actualSignature  = actualEntry.ValueSignature ?? new Byte[66];
            var listName         = GetListRes.ListName ?? new Byte[6];
            var listSignature    = GetListRes.ListSignature;
            var pagination       = CounterOf(paginationValue);

            // The last two bytes of the SML signature are not part of the signature
            // itself: they are repeated inside the signed block instead.
            var dataSignature    = listSignature.Length >= 2
                                       ? listSignature[..^2]
                                       : listSignature;

            #region The 320 bytes, in the order the meter assembles them

            var signedData = new Byte[SignedDataLength];
            var buffer     = signedData.AsSpan();

            WriteBytes (buffer, GetListRes.ServerId,                     0,  10);   //   0.. 10  the meter
            WriteTime  (buffer, actualEntry,                            10);        //  10.. 14  the end of the session
            buffer[14] = actualStatus[7];                                           //  14.. 15
            WriteBytes (buffer, actualEntry.ObjectName,                 15,   6);   //  15.. 21
            buffer[21] = (Byte)  actualUnit;                                        //  21.. 22
            buffer[22] = (Byte) (actualEntry.Scaler ?? 0);                          //  22.. 23
            WriteInt64 (buffer, actualValue,                            23);        //  23.. 31  the reading at the end
            WriteBytes (buffer, LastTwoBytes(listSignature),            31,   2);   //  31.. 33
            WriteBytes (buffer, actualSignature,                        33,  66);   //  33.. 99
            WriteBytes (buffer, contractId,                             99, 128);   //  99..227  the token the driver authorized with
            WriteTime  (buffer, startEntry,                            227);        // 227..231  the start of the session
            WriteBytes (buffer, esth,                                  231,  20);   // 231..251
            buffer[251] = startStatus[7];                                           // 251..252
            WriteBytes (buffer, startEntry.ObjectName,                 252,   6);   // 252..258
            buffer[258] = (Byte)  startUnit;                                        // 258..259
            buffer[259] = (Byte) (startEntry.Scaler ?? 0);                          // 259..260
            WriteInt64 (buffer, startValue,                            260);        // 260..268  the reading at the start
            WriteBytes (buffer, listName,                              268,   6);   // 268..274  start, update or stop
            WriteUInt32(buffer, (UInt32) pagination,                   274);        // 274..278

            #endregion

            return new ISAEDL40SignatureData {
                       SignedData         = signedData,
                       ListSignature      = listSignature,
                       DataSignature      = dataSignature,
                       ServerId           = GetListRes.ServerId,
                       ListName           = GetListRes.ListName,
                       ContractId         = contractId,
                       Pagination         = pagination,
                       Unit               = actualUnit,
                       ActualECValue      = actualValue,
                       ActualECScaler     = actualEntry.Scaler ?? 0,
                       ActualECObis       = actualEntry.ObjectName ?? new Byte[6],
                       ActualECStatus     = actualStatus,
                       ActualECTimestamp  = actualEntry.ValueTime?.UTCTimestamp ?? DateTimeOffset.UnixEpoch,
                       StartECValue       = startValue,
                       StartECScaler      = startEntry.Scaler ?? 0,
                       StartECObis        = startEntry.ObjectName ?? new Byte[6],
                       StartECStatus      = startStatus,
                       StartECTimestamp   = startEntry.ValueTime?.UTCTimestamp ?? DateTimeOffset.UnixEpoch
                   };

        }

        #endregion

        #region (static) ContextOf(ListName)

        /// <summary>
        /// Whether a list name says this is the start, an update, or the end of a
        /// charging session.
        ///
        /// An unknown name reads as the start, which is the reference
        /// implementation's choice: a message that does not say is treated as an
        /// opening reading rather than as a closing one, so it can never on its
        /// own be taken to conclude a session.
        /// </summary>
        /// <param name="ListName">The OBIS code naming a list.</param>
        public static String ContextOf(Byte[]? ListName)

            => (ListName is not null ? Convert.ToHexStringLower(ListName) : "") switch {
                   "8180816201ff"  => "UPDATE",
                   "8180816202ff"  => "STOP",
                   _               => "START"
               };

        #endregion

    }

}
