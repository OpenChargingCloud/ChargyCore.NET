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

using System.Buffers.Binary;
using System.Numerics;

#endregion

namespace cloud.charging.open.chargy.Formats.EDL40
{

    /// <summary>
    /// The readings of one signed SML message, together with the exact 320 bytes
    /// the meter put its signature on.
    ///
    /// Those 320 bytes are not in the message. The meter signs a fixed layout it
    /// assembles from its own values, and the message carries the values — so
    /// verifying a reading means rebuilding that layout field by field and hoping
    /// to arrive at the same bytes. Every offset below is therefore load-bearing:
    /// a field written one byte off does not produce a slightly wrong answer, it
    /// produces "invalid signature" on a perfectly honest charging session.
    /// </summary>
    public abstract class AEDL40SignatureData
    {

        #region Data

        /// <summary>
        /// The length of the block an EDL40 meter signs.
        /// </summary>
        public const Int32 SignedDataLength = 320;

        /// <summary>
        /// The unit every EDL40 meter reading has to be in: watt hours.
        /// </summary>
        protected const Int32 RequiredUnit = 30;

        #endregion

        #region OBIS codes

        /// <summary>
        /// The contract identification, i.e. what the driver authorized with.
        /// </summary>
        protected const String OBIS_ContractId       = "8182815401ff";

        /// <summary>
        /// The signed meter reading.
        /// </summary>
        protected const String OBIS_SignedValue      = "0100011100ff";

        /// <summary>
        /// The signed meter reading, as the older meters name it.
        /// </summary>
        protected const String OBIS_SignedValue2     = "0100010800ff";

        /// <summary>
        /// The pagination counter of an EDL40 meter.
        /// </summary>
        protected const String OBIS_EDLPagination    = "8180817101ff";

        /// <summary>
        /// The seconds index of an EDL40 meter.
        /// </summary>
        protected const String OBIS_EDLSecondsIndex  = "810060080001";

        /// <summary>
        /// The version of the signature format.
        /// </summary>
        protected const String OBIS_SignatureVersion = "00af737672ff";

        /// <summary>
        /// The meter reading at the start of the charging session.
        /// </summary>
        protected const String OBIS_StartEC          = "010001080080";

        /// <summary>
        /// The meter reading at the end of the charging session.
        /// </summary>
        protected const String OBIS_ActualEC         = "0100010800ff";

        /// <summary>
        /// The pagination counter of an ISA meter.
        /// </summary>
        protected const String OBIS_ISAPagination    = "8180c7f040ff";

        /// <summary>
        /// The "ESTH" block of an ISA meter.
        /// </summary>
        protected const String OBIS_ESTH             = "8180816101ff";

        #endregion

        #region Properties

        /// <summary>
        /// Which of the two SML layouts this is.
        /// </summary>
        public abstract EDL40Variant  Variant          { get; }

        /// <summary>
        /// The 320 bytes the meter signed.
        /// </summary>
        public required Byte[]        SignedData       { get; init; }

        /// <summary>
        /// The signature the SML message carries.
        /// </summary>
        public required Byte[]        ListSignature    { get; init; }

        /// <summary>
        /// The identification of the meter.
        /// </summary>
        public required Byte[]        ServerId         { get; init; }

        /// <summary>
        /// The contract identification, padded to 128 bytes.
        /// </summary>
        public required Byte[]        ContractId       { get; init; }

        /// <summary>
        /// The pagination counter of the meter.
        /// </summary>
        public required Int64         Pagination       { get; init; }

        #endregion


        #region (static) Parse(Data)

        /// <summary>
        /// Read an EDL40 or ISA document out of an encoded SML message.
        ///
        /// The ISA layout is tried first because it is the stricter of the two:
        /// it insists on five specific OBIS codes, so a message that satisfies it
        /// really is an ISA message, while the EDL40 layout would accept it and
        /// read the wrong reading out of it.
        /// </summary>
        /// <param name="Data">An SML message, base32, base64 or hexadecimal.</param>
        /// <exception cref="EDL40ValidationException">When the data is not an EDL40 document.</exception>
        public static AEDL40SignatureData Parse(String Data)
        {

            var getListRes = SmlReader.ParseGetListRes(Data);

            try
            {
                return ISAEDL40SignatureData.Build(getListRes);
            }
            catch (Exception)
            {
                return EDL40PSignatureData.Build(getListRes);
            }

        }

        #endregion

        #region (static) CanParse(Data)

        /// <summary>
        /// Whether the given text is an EDL40 document.
        /// </summary>
        /// <param name="Data">The contents of a file.</param>
        public static Boolean CanParse(String Data)
        {

            try
            {
                Parse(Data);
                return true;
            }
            catch (Exception)
            {
                return false;
            }

        }

        #endregion


        #region (protected, static) Writing the signed block

        /// <summary>
        /// Write the local time of a reading, as four little endian bytes.
        /// </summary>
        /// <param name="Buffer">The block being assembled.</param>
        /// <param name="Entry">A reading.</param>
        /// <param name="Offset">Where to write.</param>
        /// <exception cref="EDL40ValidationException">When the reading carries no time.</exception>
        protected static void WriteTime(Span<Byte>    Buffer,
                                        SmlListEntry  Entry,
                                        Int32         Offset)
        {

            if (Entry.ValueTime is null)
                throw new EDL40ValidationException("MISSING_FIELD", "EDL40/ISA: missing valTime");

            WriteUInt32(Buffer, (UInt32) Entry.ValueTime.LocalEpoch, Offset);

        }

        /// <summary>
        /// Write an unsigned 32 bit value, least significant byte first.
        /// </summary>
        protected static void WriteUInt32(Span<Byte>  Buffer,
                                          UInt32      Value,
                                          Int32       Offset)

            => BinaryPrimitives.WriteUInt32LittleEndian(Buffer[Offset..(Offset + 4)], Value);

        /// <summary>
        /// Write a meter reading as eight bytes, least significant byte first.
        ///
        /// A reading wider than 64 bits is truncated rather than rejected, because
        /// that is what the meter's own eight byte field does with it.
        /// </summary>
        protected static void WriteInt64(Span<Byte>  Buffer,
                                         BigInteger  Value,
                                         Int32       Offset)

            => BinaryPrimitives.WriteUInt64LittleEndian(
                   Buffer[Offset..(Offset + 8)],
                   (UInt64) (Value & UInt64.MaxValue)
               );

        /// <summary>
        /// Copy at most the given number of bytes, leaving the rest of the field
        /// as it was.
        /// </summary>
        protected static void WriteBytes(Span<Byte>  Buffer,
                                         Byte[]?     Bytes,
                                         Int32       Offset,
                                         Int32       MaxLength)
        {

            if (Bytes is null || Bytes.Length == 0)
                return;

            var length = Math.Min(Bytes.Length, MaxLength);

            Bytes.AsSpan(0, length).CopyTo(Buffer[Offset..]);

        }

        /// <summary>
        /// The last two bytes of the SML signature, which the signed block repeats.
        /// </summary>
        protected static Byte[] LastTwoBytes(Byte[] Bytes)

            => Bytes.Length >= 2
                   ? Bytes[^2..]
                   : Bytes;

        #endregion

        #region (protected, static) Reading the SML values

        /// <summary>
        /// The value of a reading, whether the meter sent it as a number or as
        /// raw bytes.
        /// </summary>
        /// <param name="Entry">A reading.</param>
        protected static BigInteger ValueOf(SmlListEntry Entry)

            => Entry.Value switch {
                   SmlInteger      integer  => integer.Value,
                   SmlOctetString  octets   => octets.Bytes.Length > 0
                                                   ? new BigInteger(octets.Bytes, isUnsigned: false, isBigEndian: true)
                                                   : BigInteger.Zero,
                   _                        => BigInteger.Zero
               };

        /// <summary>
        /// The contract identification, padded to the 128 bytes the signed block
        /// reserves for it.
        /// </summary>
        /// <param name="Entry">The contract identification reading, if there is one.</param>
        protected static Byte[] ContractIdOf(SmlListEntry? Entry)
        {

            var contractId = new Byte[128];

            if (Entry?.Value is SmlOctetString octets)
                octets.Bytes.AsSpan(0, Math.Min(octets.Bytes.Length, 128)).CopyTo(contractId);

            return contractId;

        }

        /// <summary>
        /// The status word of a reading as eight big endian bytes.
        /// </summary>
        /// <param name="Entry">A reading.</param>
        protected static Byte[] Status8Of(SmlListEntry Entry)
        {

            var status = new Byte[8];

            if (Entry.Status is SmlInteger integer)
                BinaryPrimitives.WriteUInt64BigEndian(status, (UInt64) (integer.Value & UInt64.MaxValue));

            return status;

        }

        /// <summary>
        /// The reading with the given OBIS code, or a failure naming what is missing.
        /// </summary>
        /// <param name="GetListRes">A signed list of readings.</param>
        /// <param name="OBIS">An OBIS code, hexadecimal.</param>
        /// <param name="Label">What the reading is called, for the error message.</param>
        /// <exception cref="EDL40ValidationException">When the meter did not send it.</exception>
        protected static SmlListEntry RequireEntry(SmlGetListRes  GetListRes,
                                                   String         OBIS,
                                                   String         Label)

            => GetListRes.FindEntryByOBIS(OBIS)
                   ?? throw new EDL40ValidationException("MISSING_FIELD", $"ISA: missing {Label} entry (OBIS {OBIS})");

        /// <summary>
        /// A counter of the meter — a pagination, a seconds index, a version —
        /// which the meter may have wrapped in a list.
        /// </summary>
        /// <param name="Value">An SML value.</param>
        protected static Int64 CounterOf(SmlValue? Value)

            => SmlReader.FindInteger(Value) is BigInteger counter &&
               counter >= Int64.MinValue &&
               counter <= Int64.MaxValue
                   ? (Int64) counter
                   : 0;

        #endregion

    }

}
