/*
 * Copyright (c) 2018-2027 GraphDefined GmbH <achim.friedland@graphdefined.com>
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
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

#endregion

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// Low-level helpers shared by all charge transparency data format parsers:
    /// hexadecimal conversion, OBIS numbers, timestamps and the writers that
    /// assemble the byte buffers over which energy meters compute their signatures.
    ///
    /// This is the C# port of "chargyLib.ts". The buffer writers deliberately
    /// reproduce the JavaScript semantics of the original bit for bit, including
    /// its quirks — see <see cref="GetInt64Bytes"/> — because those bytes are what
    /// real energy meters signed, and a "cleaner" implementation would simply fail
    /// to verify genuine charge transparency records.
    /// </summary>
    public static partial class ChargyLib
    {

        #region (private) JavaScript number semantics

        /// <summary>
        /// The ECMAScript ToInt32 conversion.
        ///
        /// JavaScript bitwise operators coerce their operands to signed 32 bit
        /// integers, which is why the byte writers below lose everything above
        /// 2^31 even though they emit eight bytes.
        /// </summary>
        private static Int32 ToInt32(Int64 Value)

            => unchecked((Int32) Value);

        #endregion


        #region GetInt8Bytes    (Value)

        /// <summary>
        /// The lowest byte of the given value.
        /// </summary>
        public static Byte[] GetInt8Bytes(Int64 Value)

            => [ (Byte) (ToInt32(Value) & 0xFF) ];

        #endregion

        #region GetInt16Bytes   (Value)

        /// <summary>
        /// The lowest two bytes of the given value, most significant byte first.
        /// </summary>
        public static Byte[] GetInt16Bytes(Int64 Value)
        {

            var value = ToInt32(Value);

            return [
                       (Byte) ((value >> 8) & 0xFF),
                       (Byte) ( value       & 0xFF)
                   ];

        }

        #endregion

        #region GetInt32Bytes   (Value)

        /// <summary>
        /// The four bytes of the given value, most significant byte first.
        /// </summary>
        public static Byte[] GetInt32Bytes(Int64 Value)
        {

            var value  = ToInt32(Value);
            var bytes  = new Byte[4];

            for (var i = 3; i >= 0; i--)
            {
                bytes[i]  = (Byte) (value & 0xFF);
                value   >>= 8;
            }

            return bytes;

        }

        #endregion

        #region GetInt64Bytes   (Value)

        /// <summary>
        /// The eight bytes of the given value, most significant byte first.
        ///
        /// Note: This mirrors "getInt64Bytes()" of ChargyCore.TS, which shifts
        /// through JavaScript bitwise operators and therefore works on a signed
        /// 32 bit value. The upper four bytes are consequently always 0x00 for
        /// non-negative values and 0xFF for negative ones, no matter how large
        /// the input was.
        ///
        /// This is not an oversight in the port: energy meter readings are well
        /// below 2^31, and the bytes produced here are exactly the bytes the
        /// meters signed. Emitting a mathematically correct 64 bit encoding
        /// instead would break the verification of genuine measurements.
        /// </summary>
        public static Byte[] GetInt64Bytes(Int64 Value)
        {

            var value  = ToInt32(Value);
            var bytes  = new Byte[8];

            for (var i = 7; i >= 0; i--)
            {
                bytes[i]  = (Byte) (value & 0xFF);
                value   >>= 8;
            }

            return bytes;

        }

        #endregion


        #region ToHex           (Bytes)

        /// <summary>
        /// The lower case hexadecimal representation of the given bytes.
        /// </summary>
        public static String ToHex(ReadOnlySpan<Byte> Bytes)

            => Convert.ToHexStringLower(Bytes);

        #endregion

        #region ParseHexString  (Hex)

        /// <summary>
        /// Parse a hexadecimal string into its bytes, as leniently as
        /// "parseHexString()" of ChargyCore.TS does.
        ///
        /// A trailing half byte is dropped, because some vendors pad their hex
        /// strings — and a pair that is not hexadecimal at all becomes a zero byte
        /// rather than an exception.
        ///
        /// That leniency is deliberate. This is what assembles the buffers the
        /// energy meters signed, and those buffers hold identifications a vendor
        /// may well have filled with something that is not hexadecimal. Refusing
        /// them would turn "this signature does not match" — a verdict an EV driver
        /// can act on — into a crash on a file somebody handed us. Use
        /// <see cref="HexToBytes"/> where a malformed hex string really is an error.
        /// </summary>
        /// <param name="Hex">A hexadecimal string.</param>
        public static Byte[] ParseHexString(String Hex)
        {

            var length  = Hex.Length / 2;
            var bytes   = new Byte[length];

            for (var i = 0; i < length; i++)
                bytes[i] = ParseHexPair(Hex.AsSpan(2 * i, 2));

            return bytes;

        }

        #endregion

        #region FromLenientBase64(Base64)

        /// <summary>
        /// Decode a Base64 text the way "Buffer.from(text, 'base64')" of Node.js
        /// does, which is how ChargyCore.TS reads public keys: the URL alphabet and
        /// a missing padding are fine, any other character is skipped, and the
        /// text ends at the first padding character.
        /// </summary>
        /// <param name="Base64">A Base64 text.</param>
        public static Byte[] FromLenientBase64(String Base64)
        {

            var bytes   = new List<Byte>(Base64.Length * 3 / 4);
            var buffer  = 0;
            var bits    = 0;

            foreach (var character in Base64)
            {

                if (character == '=')
                    break;

                var digit = character switch {
                                >= 'A' and <= 'Z'  => character - 'A',
                                >= 'a' and <= 'z'  => character - 'a' + 26,
                                >= '0' and <= '9'  => character - '0' + 52,
                                '+' or '-'         => 62,
                                '/' or '_'         => 63,
                                _                  => -1
                            };

                if (digit < 0)
                    continue;

                buffer  = (buffer << 6 | digit) & 0xFFFF;
                bits   += 6;

                if (bits >= 8)
                {
                    bits -= 8;
                    bytes.Add((Byte) (buffer >> bits));
                }

            }

            // The bits that are left over are less than a byte, and dropped.
            return [.. bytes];

        }

        #endregion

        #region IsJavaScriptWhiteSpace(Character)

        /// <summary>
        /// Whether "String.prototype.trim()" of ECMAScript removes the character:
        /// its WhiteSpace and LineTerminator. Unlike .NET that has the byte order
        /// mark and does not have U+0085.
        /// </summary>
        /// <param name="Character">A character.</param>
        public static Boolean IsJavaScriptWhiteSpace(Char Character)

            => Character is '\t' or '\n' or '\v' or '\f' or '\r' or ' ' or '\u00A0' or '\u1680'
                         or (>= '\u2000' and <= '\u200A') or '\u2028' or '\u2029' or '\u202F' or '\u205F' or '\u3000' or '\uFEFF';

        #endregion

        #region (private) ParseHexPair  (Pair)

        /// <summary>
        /// Two characters as a byte, reading as many leading hexadecimal digits as
        /// there are and yielding zero when there is none — which is what
        /// JavaScript's "parseInt(pair, 16)" does, and what an energy meter's
        /// signed buffer therefore has to contain.
        /// </summary>
        /// <param name="Pair">Two characters of a hexadecimal string.</param>
        private static Byte ParseHexPair(ReadOnlySpan<Char> Pair)
        {

            var value  = 0;
            var digits = 0;

            foreach (var character in Pair.TrimStart())
            {

                var digit = HexDigit(character);

                if (digit < 0)
                    break;

                value = value * 16 + digit;
                digits++;

            }

            return digits > 0
                       ? (Byte) value
                       : (Byte) 0;

        }

        /// <summary>
        /// The value of a hexadecimal digit, or -1 when it is not one.
        /// </summary>
        private static Int32 HexDigit(Char Character)

            => Character switch {
                   >= '0' and <= '9'  => Character - '0',
                   >= 'a' and <= 'f'  => Character - 'a' + 10,
                   >= 'A' and <= 'F'  => Character - 'A' + 10,
                   _                  => -1
               };

        #endregion

        #region CreateHexString (Bytes)

        /// <summary>
        /// The hexadecimal representation of the given values.
        ///
        /// Note: Values above 255 are truncated to their lowest byte rather than
        /// rejected, mirroring "createHexString()" of ChargyCore.TS, which keeps
        /// only the last two hexadecimal digits.
        /// </summary>
        public static String CreateHexString(IEnumerable<Int32> Values)
        {

            var result = new System.Text.StringBuilder();

            foreach (var value in Values)
                result.Append((value & 0xFF).ToString("x2", CultureInfo.InvariantCulture));

            return result.ToString();

        }

        #endregion

        #region IntFromBytes    (Bytes)

        /// <summary>
        /// The given bytes read as one integer, most significant byte first.
        ///
        /// Note: This shifts through 32 bits like its JavaScript original, so more
        /// than four bytes overflow instead of widening.
        /// </summary>
        public static Int32 IntFromBytes(ReadOnlySpan<Byte> Bytes)
        {

            var value = 0;

            for (var i = 0; i < Bytes.Length; i++)
            {

                value += Bytes[i];

                if (i < Bytes.Length - 1)
                    value <<= 8;

            }

            return value;

        }

        #endregion

        #region CleanHex        (Hex)

        /// <summary>
        /// Remove all whitespace and an optional "0x" prefix from a hexadecimal string.
        /// </summary>
        public static String CleanHex(String Hex)
        {

            var cleaned = WhitespaceRegex().Replace(Hex, "");

            return cleaned.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                       ? cleaned[2..]
                       : cleaned;

        }

        #endregion

        #region HexToBytes      (Hex)

        /// <summary>
        /// Parse a hexadecimal string into its bytes, tolerating whitespace and
        /// a "0x" prefix, and requiring an even number of hexadecimal digits.
        /// </summary>
        /// <exception cref="ArgumentException">When the string has an odd length or contains non-hexadecimal characters.</exception>
        public static Byte[] HexToBytes(String Hex)
        {

            var cleaned = CleanHex(Hex);

            if (cleaned.Length % 2 != 0)
                throw new ArgumentException(
                          $"The hexadecimal string '{Hex}' has an odd number of characters!",
                          nameof(Hex)
                      );

            return Convert.FromHexString(cleaned);

        }

        #endregion

        #region Hex32           (Value)

        /// <summary>
        /// The given value as an eight character upper case hexadecimal string.
        /// </summary>
        public static String Hex32(Int64 Value)

            => (unchecked((UInt32) ToInt32(Value))).ToString("X8", CultureInfo.InvariantCulture);

        #endregion

        #region Hex2Bin         (Hex, Reverse = false)

        /// <summary>
        /// The lowest eight bits of the given hexadecimal string as a binary string.
        /// </summary>
        /// <param name="Hex">A hexadecimal string.</param>
        /// <param name="Reverse">Whether to reverse the order of the hexadecimal byte pairs first.</param>
        public static String Hex2Bin(String Hex, Boolean Reverse = false)
        {

            var hex = Hex;

            if (Reverse)
            {

                var pairs = new List<String>();

                for (var i = 0; i < hex.Length; i += 2)
                    pairs.Add(hex.Substring(i, Math.Min(2, hex.Length - i)));

                pairs.Reverse();
                hex = String.Concat(pairs);

            }

            var value = Convert.ToUInt64(hex, 16);

            return Convert.ToString((Int64) (value & 0xFF), 2).PadLeft(8, '0');

        }

        #endregion


        #region ParseOBIS               (OBIS)

        /// <summary>
        /// Parse a 12 character hexadecimal OBIS number into its human readable
        /// "A-B:C.D.E*F" representation, e.g. "0100010800ff" => "1-0:1.8.0*255".
        ///
        /// DIN EN 62056-61:2002, see https://wiki.volkszaehler.org/software/obis
        /// </summary>
        /// <exception cref="ArgumentException">When the given string is not 12 characters long.</exception>
        public static String ParseOBIS(String OBIS)
        {

            if (OBIS.Length != 12)
                throw new ArgumentException($"Invalid OBIS number '{OBIS}'!", nameof(OBIS));

            static Byte Part(String obis, Int32 offset)
                => Byte.Parse(obis.AsSpan(offset, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

            var media       = Part(OBIS,  0);   // A =>  1: Energy
            var channel     = Part(OBIS,  2);   // B =>  0: No channels available
            var indicator   = Part(OBIS,  4);   // C =>  1: Active energy import P+, kWh
            var mode        = Part(OBIS,  6);   // D => 17: Signed instantaneous value
            var quantities  = Part(OBIS,  8);   // E =>  0: Total
            var storage     = Part(OBIS, 10);   // F

            return $"{media}-{channel}:{indicator}.{mode}.{quantities}*{storage}";

        }

        #endregion

        #region OBIS2Hex                (OBIS)

        /// <summary>
        /// The 12 character hexadecimal representation of a human readable OBIS
        /// number, e.g. "1-0:1.8.0*255" => "0100010800ff".
        ///
        /// Returns "000000000000" when the given string is not an OBIS number.
        /// </summary>
        public static String OBIS2Hex(String OBIS)
        {

            var match = OBISRegex().Match(OBIS);

            if (!match.Success)
                return "000000000000";

            static String Part(Group group)
                => Byte.Parse(
                       group.Success ? group.Value : "0",
                       CultureInfo.InvariantCulture
                   ).ToString("x2", CultureInfo.InvariantCulture);

            return Part(match.Groups[ 2]) +   // optional  A
                   Part(match.Groups[ 4]) +   // optional  B
                   Part(match.Groups[ 6]) +   // mandatory C
                   Part(match.Groups[ 7]) +   // mandatory D
                   Part(match.Groups[ 9]) +   // optional  E
                   Part(match.Groups[11]);    // optional  F

        }

        #endregion

        #region ObisEnergyDirection     (OBIS)

        /// <summary>
        /// Classify a total active energy register as import ("charge") or export
        /// ("discharge"), or null for anything else. The original identifier is kept
        /// for signature checks; OCMF also uses a literal "b" channel and may omit the
        /// storage suffix.
        /// </summary>
        public static String? ObisEnergyDirection(String? OBIS)
        {

            if (OBIS is null)
                return null;

            var register = ObisEnergyRegisterRegex().Match(OBIS);
            if (register.Success)
                return register.Groups[1].Value == "1" ? "charge" : "discharge";

            // Six-byte hexadecimal OBIS as used in some meter exports.
            var hex = ObisEnergyHexRegex().Match(OBIS);
            if (hex.Success)
                return hex.Groups[1].Value == "1" ? "charge" : "discharge";

            // https://www.dzg.de/fileadmin/dzg/content/downloads/produkte-zaehler/gsh/DZG_GSH01_product_manual_2022_12_08.pdf
            // 1-0:152.8.0*255   Total Transaction Import Device Energy
            return OBIS is "1-0:1.17.0*255" or "1-0:152.8.0*255" or "01-00:98.08.00.FF"
                       ? "charge"
                       : null;

        }

        #endregion

        #region OBIS2MeasurementName    (OBIS)

        /// <summary>
        /// The derived measurement name of a total energy register ("ENERGY_TOTAL" for
        /// import, "ENERGY_DISCHARGED" for export), "Total Real Power" for 1-0:1.7.0*255,
        /// or the OBIS number itself.
        /// </summary>
        public static String OBIS2MeasurementName(String OBIS)

            => ObisEnergyDirection(OBIS) switch {
                   "charge"     => "ENERGY_TOTAL",
                   "discharge"  => "ENERGY_DISCHARGED",
                   _            => OBIS == "1-0:1.7.0*255" ? "Total Real Power" : OBIS
               };

        #endregion

        #region MeasurementName2Human   (MeasurementName)

        /// <summary>
        /// The human readable form of a measurement name.
        /// </summary>
        public static String MeasurementName2Human(String MeasurementName)

            => MeasurementName switch {
                   "ENERGY_TOTAL"       => "Bezogene Energiemenge",
                   "ENERGY_DISCHARGED"  => "Rückgespeiste Energiemenge",
                   _                    => MeasurementName
               };

        #endregion


        #region ParseUTC                (Timestamp)

        /// <summary>
        /// Parse an ISO 8601 timestamp. A timestamp without an explicit UTC offset
        /// is interpreted as UTC, matching "moment.utc()" of ChargyCore.TS.
        /// </summary>
        /// <exception cref="FormatException">When the timestamp cannot be parsed.</exception>
        public static DateTimeOffset ParseUTC(String Timestamp)

            => DateTimeOffset.Parse(
                   Timestamp,
                   CultureInfo.InvariantCulture,
                   DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal
               );

        #endregion

        #region ParseUnixTimestamp      (UnixTime)

        /// <summary>
        /// The given number of seconds since the UNIX epoch as a timestamp.
        /// </summary>
        public static DateTimeOffset ParseUnixTimestamp(Int64 UnixTime)

            => DateTimeOffset.FromUnixTimeSeconds(UnixTime);

        #endregion

        #region ParseJSON               (Text)

        /// <summary>
        /// Parse JSON without letting the reader reinterpret any of it.
        ///
        /// Newtonsoft.Json turns every string that looks like a date into a
        /// DateTime by default, and reading it back out as a string then yields
        /// .NET's rendering rather than the one in the file. For a charge
        /// transparency record that is not a formatting detail: the meters sign
        /// their timestamps as text, several formats keep the meter's own UTC
        /// offset in them, and a re-rendered timestamp is a different timestamp.
        /// So the reader is told to leave strings alone.
        ///
        /// Numbers are deliberately left as doubles, which is Newtonsoft's default.
        /// Reading them as decimals looks like the safer choice and is not: a
        /// decimal remembers that a meter wrote "0.00" rather than "0", canonical
        /// JSON renders numbers the ECMAScript way, and the OCMF session identity
        /// is a hash over that canonical form. Preserving the trailing zeros
        /// therefore gives the same charging session a different identity from the
        /// one every other implementation computes. The precision a double costs
        /// is irrelevant here — meter readings stay far inside the fifteen
        /// significant digits a double round-trips exactly — while the identity is
        /// not negotiable.
        /// </summary>
        /// <param name="Text">A JSON document.</param>
        /// <exception cref="Newtonsoft.Json.JsonReaderException">When the text is not valid JSON.</exception>
        public static JObject ParseJSON(String Text)

            => ParseJSON(Text, FloatParseHandling.Double);


        /// <summary>
        /// Parse JSON, but choose how numbers with a fraction or an exponent are held.
        /// Only what is hashed as the canonical JSON of WWCP needs decimals: there
        /// "0.50" and "0.5" are different numbers.
        /// </summary>
        private static JObject ParseJSON(String Text, FloatParseHandling Numbers)
        {

            using var reader = new JsonTextReader(new StringReader(Text)) {
                                   DateParseHandling  = DateParseHandling.None,
                                   FloatParseHandling = Numbers
                               };

            var json = JObject.Load(reader);

            // Anything after the object would silently be ignored otherwise, and
            // a file with a second document appended is not the file it claims.
            if (reader.Read())
                throw new JsonReaderException("Additional text found after the JSON object!");

            return json;

        }

        #endregion

        #region ParseJSONWithoutDuplicateKeys(Text)

        /// <summary>
        /// Parse JSON exactly like <see cref="ParseJSON(String)"/>, but refuse any object
        /// that names a member twice — also when one of the two spellings uses a
        /// Unicode escape, since that is the same name once decoded.
        ///
        /// JSON leaves duplicate names undefined, and parsers disagree: one keeps
        /// the first value, another the last. For signed JSON such as an OCMF
        /// payload that is a parser differential an attacker can use, showing the
        /// driver one meter reading while a different verifier checks another. A
        /// document that is ambiguous is therefore not read at all.
        /// </summary>
        /// <param name="Text">A JSON document.</param>
        /// <exception cref="JsonReaderException">When the text is not valid JSON, or an object holds a member name twice ("Duplicate JSON property key: ...").</exception>
        public static JObject ParseJSONWithoutDuplicateKeys(String Text)

            => ParseJSONWithoutDuplicateKeys(Text, FloatParseHandling.Double);


        /// <summary>
        /// The same, but choose how numbers with a fraction or an exponent are held.
        /// </summary>
        internal static JObject ParseJSONWithoutDuplicateKeys(String Text, FloatParseHandling Numbers)
        {

            var json = ParseJSON(Text, Numbers);

            // A second pass over the tokens, where the reader has already decoded
            // every escape in the member names.
            using var reader = new JsonTextReader(new StringReader(Text)) {
                                   DateParseHandling  = DateParseHandling.None,
                                   FloatParseHandling = FloatParseHandling.Double
                               };

            var objects = new Stack<HashSet<String>?>();

            while (reader.Read())
            {
                switch (reader.TokenType)
                {

                    case JsonToken.StartObject:
                        objects.Push(new HashSet<String>(StringComparer.Ordinal));
                        break;

                    case JsonToken.StartArray:
                        objects.Push(null);
                        break;

                    case JsonToken.EndObject:
                    case JsonToken.EndArray:
                        objects.Pop();
                        break;

                    case JsonToken.PropertyName:
                        var name = (String) reader.Value!;
                        if (objects.Peek()?.Add(name) == false)
                            throw new JsonReaderException($"Duplicate JSON property key: {name}");
                        break;

                }
            }

            return json;

        }

        #endregion

        #region ToISO8601               (Timestamp)

        /// <summary>
        /// An ISO 8601 timestamp exactly as JavaScript's Date.toISOString() writes
        /// it: always in UTC, always with three decimal places.
        /// </summary>
        /// <param name="Timestamp">A point in time.</param>
        public static String ToISO8601(DateTimeOffset Timestamp)

            => Timestamp.UtcDateTime.
                         ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);

        #endregion

        #region UnixTimestampToISO8601  (Seconds)

        /// <summary>
        /// The given number of seconds since the UNIX epoch as an ISO 8601
        /// timestamp, in the form JavaScript writes it.
        ///
        /// The formats keep their timestamps as text rather than as points in
        /// time, because the verification reports shared with ChargyCore.TS print
        /// them verbatim — so how they are written is part of the contract, not a
        /// presentation detail.
        /// </summary>
        /// <param name="Seconds">Seconds since the UNIX epoch.</param>
        public static String UnixTimestampToISO8601(Int64 Seconds)

            => ToISO8601(DateTimeOffset.FromUnixTimeSeconds(Seconds));

        #endregion


        #region MeterTimeZone

        /// <summary>
        /// The time zone the EMH and GDF energy meters are assumed to run in.
        ///
        /// Those meters write their own <em>local</em> time into the signed buffer
        /// as if it were a UNIX timestamp, so reconstructing that buffer needs the
        /// offset the meter used. Taking it from the verifying machine would make
        /// the same charge transparency record verify in one time zone and fail in
        /// another. These meters are deployed under German calibration law, so
        /// their local time is Europe/Berlin unless the record says otherwise.
        /// </summary>
        public static readonly TimeZoneInfo MeterTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

        #endregion

        #region MeterLocalTime          (Timestamp, TimeZone = null)

        /// <summary>
        /// Resolve a timestamp into the instant it denotes plus the UTC offset the
        /// energy meter used when it signed it.
        ///
        /// A timestamp ending in a numeric offset, e.g. "2019-02-19T08:47:50+01:00",
        /// states the meter's own offset, and chargeIT writes the meter's local and
        /// season offset exactly that way. A "Z" suffix does not: it only says that
        /// the record stores the instant in UTC, which reveals nothing about the
        /// meter, so <paramref name="TimeZone"/> is consulted for that instant
        /// instead — daylight saving time included.
        /// </summary>
        /// <param name="Timestamp">An ISO 8601 timestamp.</param>
        /// <param name="TimeZone">The time zone of the energy meter; defaults to <see cref="MeterTimeZone"/>.</param>
        /// <exception cref="FormatException">When the timestamp cannot be parsed.</exception>
        public static (DateTimeOffset Instant, TimeSpan UTCOffset) MeterLocalTime(String         Timestamp,
                                                                                  TimeZoneInfo?  TimeZone = null)
        {

            if (StatesItsOwnUTCOffsetRegex().IsMatch(Timestamp.Trim()))
            {

                var stated = DateTimeOffset.Parse(
                                 Timestamp,
                                 CultureInfo.InvariantCulture,
                                 DateTimeStyles.None
                             );

                return (stated, stated.Offset);

            }

            var instant = ParseUTC(Timestamp);

            return (instant, (TimeZone ?? MeterTimeZone).GetUtcOffset(instant));

        }

        #endregion

        #region SetHex              (CryptoBuffer, Hex,   Offset, Reverse = false)

        /// <summary>
        /// Write the given hexadecimal string into the signature buffer.
        /// </summary>
        /// <param name="CryptoBuffer">The buffer over which the signature is computed.</param>
        /// <param name="Hex">The value as a hexadecimal string.</param>
        /// <param name="Offset">The position within the buffer.</param>
        /// <param name="Reverse">Whether to reverse the byte order.</param>
        /// <returns>The written bytes as a hexadecimal string, for the verification trace.</returns>
        public static String SetHex(Span<Byte>  CryptoBuffer,
                                    String      Hex,
                                    Int32       Offset,
                                    Boolean     Reverse = false)
        {

            var bytes = ParseHexString(Hex);

            if (Reverse)
                Array.Reverse(bytes);

            bytes.CopyTo(CryptoBuffer[Offset..]);

            return ToHex(bytes);

        }

        #endregion

        #region SetTimestamp        (CryptoBuffer, Timestamp, Offset, AddMeterOffset = true, TimeZone = null)

        /// <summary>
        /// Write the lowest four bytes of a UNIX timestamp into the signature buffer
        /// in little endian byte order.
        ///
        /// Note: Despite its name this writes four bytes, not eight — the returned
        /// trace string is padded to eight bytes because ChargyCore.TS builds it in an
        /// eight byte scratch buffer of which only the first four are ever written.
        /// </summary>
        /// <param name="CryptoBuffer">The buffer over which the signature is computed.</param>
        /// <param name="Timestamp">The ISO 8601 timestamp of the measurement.</param>
        /// <param name="Offset">The position within the buffer.</param>
        /// <param name="AddMeterOffset">
        /// Whether to add the UTC offset the energy meter used. The EMH and GDF
        /// meters sign their local wall clock time, so their measurements only
        /// verify when this is enabled; Alfen passes false.
        ///
        /// ChargyCore.TS calls this parameter "addLocalOffset". It is deliberately
        /// not called that here: the offset is the meter's, never the verifying
        /// machine's, and conflating the two is what made correctly signed records
        /// fail outside Germany.
        /// </param>
        /// <param name="TimeZone">The time zone of the energy meter; defaults to <see cref="MeterTimeZone"/>.</param>
        /// <returns>The written bytes as a hexadecimal string, for the verification trace.</returns>
        public static String SetTimestamp(Span<Byte>     CryptoBuffer,
                                          String         Timestamp,
                                          Int32          Offset,
                                          Boolean        AddMeterOffset  = true,
                                          TimeZoneInfo?  TimeZone        = null)
        {

            var (instant, utcOffset) = MeterLocalTime(Timestamp, TimeZone);

            return SetTimestamp(
                       CryptoBuffer,
                       instant,
                       Offset,
                       AddMeterOffset
                           ? utcOffset
                           : TimeSpan.Zero
                   );

        }

        #endregion

        #region SetTimestamp        (CryptoBuffer, Timestamp, Offset, UTCOffset = null)

        /// <summary>
        /// Write the lowest four bytes of a UNIX timestamp into the signature buffer
        /// in little endian byte order.
        ///
        /// A caller passing a <see cref="DateTimeOffset"/> has already chosen an
        /// offset, so it is used as it is unless one is given explicitly.
        /// </summary>
        /// <param name="CryptoBuffer">The buffer over which the signature is computed.</param>
        /// <param name="Timestamp">The timestamp of the measurement.</param>
        /// <param name="Offset">The position within the buffer.</param>
        /// <param name="UTCOffset">The UTC offset the energy meter used; defaults to the offset of <paramref name="Timestamp"/>.</param>
        /// <returns>The written bytes as a hexadecimal string, for the verification trace.</returns>
        public static String SetTimestamp(Span<Byte>      CryptoBuffer,
                                          DateTimeOffset  Timestamp,
                                          Int32           Offset,
                                          TimeSpan?       UTCOffset = null)
        {

            Span<Byte> trace = stackalloc Byte[8];

            WriteUnixTimestamp32(
                CryptoBuffer,
                trace,
                Timestamp,
                Offset,
                UTCOffset ?? Timestamp.Offset
            );

            return ToHex(trace);

        }

        #endregion

        #region SetTimestamp32      (CryptoBuffer, Timestamp, Offset, AddMeterOffset = true, TimeZone = null)

        /// <summary>
        /// Write the lowest four bytes of a UNIX timestamp into the signature buffer
        /// in little endian byte order.
        ///
        /// Identical to <see cref="SetTimestamp(Span{Byte}, String, Int32, Boolean, TimeZoneInfo)"/>,
        /// but the returned trace string covers only the four bytes actually written.
        /// </summary>
        /// <param name="CryptoBuffer">The buffer over which the signature is computed.</param>
        /// <param name="Timestamp">The ISO 8601 timestamp of the measurement.</param>
        /// <param name="Offset">The position within the buffer.</param>
        /// <param name="AddMeterOffset">Whether to add the UTC offset the energy meter used.</param>
        /// <param name="TimeZone">The time zone of the energy meter; defaults to <see cref="MeterTimeZone"/>.</param>
        /// <returns>The written bytes as a hexadecimal string, for the verification trace.</returns>
        public static String SetTimestamp32(Span<Byte>     CryptoBuffer,
                                            String         Timestamp,
                                            Int32          Offset,
                                            Boolean        AddMeterOffset  = true,
                                            TimeZoneInfo?  TimeZone        = null)
        {

            var (instant, utcOffset) = MeterLocalTime(Timestamp, TimeZone);

            return SetTimestamp32(
                       CryptoBuffer,
                       instant,
                       Offset,
                       AddMeterOffset
                           ? utcOffset
                           : TimeSpan.Zero
                   );

        }

        #endregion

        #region SetTimestamp32      (CryptoBuffer, Timestamp, Offset, UTCOffset = null)

        /// <summary>
        /// Write the lowest four bytes of a UNIX timestamp into the signature buffer
        /// in little endian byte order.
        /// </summary>
        /// <param name="CryptoBuffer">The buffer over which the signature is computed.</param>
        /// <param name="Timestamp">The timestamp of the measurement.</param>
        /// <param name="Offset">The position within the buffer.</param>
        /// <param name="UTCOffset">The UTC offset the energy meter used; defaults to the offset of <paramref name="Timestamp"/>.</param>
        /// <returns>The written bytes as a hexadecimal string, for the verification trace.</returns>
        public static String SetTimestamp32(Span<Byte>      CryptoBuffer,
                                            DateTimeOffset  Timestamp,
                                            Int32           Offset,
                                            TimeSpan?       UTCOffset = null)
        {

            Span<Byte> trace = stackalloc Byte[4];

            WriteUnixTimestamp32(
                CryptoBuffer,
                trace,
                Timestamp,
                Offset,
                UTCOffset ?? Timestamp.Offset
            );

            return ToHex(trace);

        }

        #endregion

        #region (private) WriteUnixTimestamp32(...)

        private static void WriteUnixTimestamp32(Span<Byte>      CryptoBuffer,
                                                 Span<Byte>      Trace,
                                                 DateTimeOffset  Timestamp,
                                                 Int32           Offset,
                                                 TimeSpan        UTCOffset)
        {

            var unixTime = Timestamp.ToUnixTimeSeconds() +
                           (Int64) UTCOffset.TotalSeconds;

            var bytes    = GetInt64Bytes(unixTime);

            // The four least significant bytes, least significant byte first.
            for (var i = 0; i < 4; i++)
            {
                CryptoBuffer[Offset + i]  = bytes[7 - i];
                Trace       [        i]   = bytes[7 - i];
            }

        }

        #endregion

        #region SetInt8             (CryptoBuffer, Value, Offset)

        /// <summary>
        /// Write a single byte into the signature buffer.
        /// </summary>
        /// <returns>The written byte as a hexadecimal string, for the verification trace.</returns>
        public static String SetInt8(Span<Byte>  CryptoBuffer,
                                     Int64       Value,
                                     Int32       Offset)
        {

            var value = (Byte) (ToInt32(Value) & 0xFF);

            CryptoBuffer[Offset] = value;

            return value.ToString("x2", CultureInfo.InvariantCulture);

        }

        #endregion

        #region SetUInt32           (CryptoBuffer, Value, Offset, Reverse = false)

        /// <summary>
        /// Write a 32 bit value into the signature buffer, most significant byte
        /// first, or least significant byte first when reversed.
        /// </summary>
        /// <returns>The written bytes as a hexadecimal string, for the verification trace.</returns>
        public static String SetUInt32(Span<Byte>  CryptoBuffer,
                                       Int64       Value,
                                       Int32       Offset,
                                       Boolean     Reverse = false)
        {

            var bytes = GetInt32Bytes(Value);

            if (Reverse)
                Array.Reverse(bytes);

            bytes.CopyTo(CryptoBuffer[Offset..]);

            return ToHex(bytes);

        }

        #endregion

        #region SetUInt64           (CryptoBuffer, Value, Offset, Reverse = false)

        /// <summary>
        /// Write a 64 bit value into the signature buffer, most significant byte
        /// first, or least significant byte first when reversed.
        ///
        /// See <see cref="GetInt64Bytes"/> for why values above 2^31 are truncated.
        /// </summary>
        /// <returns>The written bytes as a hexadecimal string, for the verification trace.</returns>
        public static String SetUInt64(Span<Byte>  CryptoBuffer,
                                       Int64       Value,
                                       Int32       Offset,
                                       Boolean     Reverse = false)
        {

            var bytes = GetInt64Bytes(Value);

            if (Reverse)
                Array.Reverse(bytes);

            bytes.CopyTo(CryptoBuffer[Offset..]);

            return ToHex(bytes);

        }

        #endregion

        #region SetUInt64           (CryptoBuffer, Value, Offset, Reverse = false)

        /// <summary>
        /// Write a decimal measurement value into the signature buffer as a 64 bit value.
        /// </summary>
        /// <returns>The written bytes as a hexadecimal string, for the verification trace.</returns>
        public static String SetUInt64(Span<Byte>  CryptoBuffer,
                                       Decimal     Value,
                                       Int32       Offset,
                                       Boolean     Reverse = false)

            => SetUInt64(
                   CryptoBuffer,
                   (Int64) Value,
                   Offset,
                   Reverse
               );

        #endregion

        #region SetUInt64D          (CryptoBuffer, Value, Offset, Reverse = false)

        /// <summary>
        /// Write an unsigned meter reading into the signature buffer as a true
        /// 64 bit value, most significant byte first, or least significant byte
        /// first when reversed.
        ///
        /// Unlike <see cref="SetUInt64(Span{Byte}, Int64, Int32, Boolean)"/> this
        /// keeps all 64 bits: a reading above 2^31 is written as itself rather than
        /// as its lower 32 bits, so a signature over the large value can verify and
        /// a signature over the truncated one can no longer be passed off for it.
        /// A value the meter cannot have signed — a fraction, a negative number, or
        /// one beyond 2^64 - 1 — is refused instead of being silently wrapped.
        /// </summary>
        /// <param name="CryptoBuffer">The signature buffer.</param>
        /// <param name="Value">The meter reading.</param>
        /// <param name="Offset">Where in the buffer to write.</param>
        /// <param name="Reverse">Whether to write the least significant byte first.</param>
        /// <returns>The written bytes as a hexadecimal string, for the verification trace.</returns>
        /// <exception cref="ArgumentOutOfRangeException">When the value is no integer in [0, 2^64 - 1].</exception>
        public static String SetUInt64D(Span<Byte>  CryptoBuffer,
                                        Decimal     Value,
                                        Int32       Offset,
                                        Boolean     Reverse = false)
        {

            if (Value != Decimal.Truncate(Value) || Value < 0m || Value > UInt64.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(Value), Value, "Unsigned 64-bit meter reading must be an integer in [0, 2^64 - 1]");

            var target = CryptoBuffer.Slice(Offset, 8);

            if (Reverse)
                BinaryPrimitives.WriteUInt64LittleEndian(target, (UInt64) Value);
            else
                BinaryPrimitives.WriteUInt64BigEndian   (target, (UInt64) Value);

            return ToHex(target);

        }

        #endregion

        #region SetInt64D           (CryptoBuffer, Value, Offset, Reverse = false)

        /// <summary>
        /// Write a signed meter reading into the signature buffer as a true 64 bit
        /// two's complement value, most significant byte first, or least
        /// significant byte first when reversed.
        ///
        /// For the meters whose register is signed (Alfen). A value outside
        /// [-2^63, 2^63 - 1], or a fraction, is refused for the same reason as in
        /// <see cref="SetUInt64D"/>.
        /// </summary>
        /// <param name="CryptoBuffer">The signature buffer.</param>
        /// <param name="Value">The meter reading.</param>
        /// <param name="Offset">Where in the buffer to write.</param>
        /// <param name="Reverse">Whether to write the least significant byte first.</param>
        /// <returns>The written bytes as a hexadecimal string, for the verification trace.</returns>
        /// <exception cref="ArgumentOutOfRangeException">When the value is no integer in [-2^63, 2^63 - 1].</exception>
        public static String SetInt64D(Span<Byte>  CryptoBuffer,
                                       Decimal     Value,
                                       Int32       Offset,
                                       Boolean     Reverse = false)
        {

            if (Value != Decimal.Truncate(Value) || Value < Int64.MinValue || Value > Int64.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(Value), Value, "Signed 64-bit meter reading must be an integer in [-2^63, 2^63 - 1]");

            var target = CryptoBuffer.Slice(Offset, 8);

            if (Reverse)
                BinaryPrimitives.WriteInt64LittleEndian(target, (Int64) Value);
            else
                BinaryPrimitives.WriteInt64BigEndian   (target, (Int64) Value);

            return ToHex(target);

        }

        #endregion

        #region SetText             (CryptoBuffer, Text,  Offset)

        /// <summary>
        /// Write the UTF-8 encoded text into the signature buffer.
        /// </summary>
        /// <returns>The written bytes as a hexadecimal string, for the verification trace.</returns>
        public static String SetText(Span<Byte>  CryptoBuffer,
                                     String      Text,
                                     Int32       Offset)
        {

            var bytes = Encoding.UTF8.GetBytes(Text);

            bytes.CopyTo(CryptoBuffer[Offset..]);

            return ToHex(bytes);

        }

        #endregion

        #region SetUInt32WithCode   (CryptoBuffer, Value, Scale, OBIS, Offset, Reverse = false)

        /// <summary>
        /// Write a 32 bit measurement value followed by its scale factor and its
        /// OBIS code into the signature buffer.
        /// </summary>
        /// <returns>
        /// The written bytes as a hexadecimal string, with the value, the scale factor
        /// and the OBIS code separated by middle dots for the verification trace.
        /// </returns>
        public static String SetUInt32WithCode(Span<Byte>  CryptoBuffer,
                                               Int64       Value,
                                               Int64       Scale,
                                               Int64       OBIS,
                                               Int32       Offset,
                                               Boolean     Reverse = false)
        {

            var valueBytes = GetInt32Bytes(Value);

            if (Reverse)
                Array.Reverse(valueBytes);

            Span<Byte> trace = stackalloc Byte[valueBytes.Length + 2];

            valueBytes.CopyTo(CryptoBuffer[Offset..]);
            valueBytes.CopyTo(trace);

            var scaleByte  = (Byte) (ToInt32(Scale) & 0xFF);
            var obisByte   = (Byte) (ToInt32(OBIS)  & 0xFF);

            CryptoBuffer[Offset + valueBytes.Length]      = scaleByte;
            trace       [         valueBytes.Length]      = scaleByte;
            CryptoBuffer[Offset + valueBytes.Length + 1]  = obisByte;
            trace       [         valueBytes.Length + 1]  = obisByte;

            var hex = ToHex(trace);

            return $"{hex[..8]}·{hex[8..10]}·{hex[10..12]}";

        }

        #endregion

        #region SetTextWithLength   (CryptoBuffer, Text,  Offset)

        /// <summary>
        /// Write the length of the UTF-8 encoded text as a big endian 32 bit value,
        /// followed by the text itself, into the signature buffer.
        /// </summary>
        /// <returns>
        /// The written bytes as a hexadecimal string, with the length separated from
        /// the text by a middle dot for the verification trace.
        /// </returns>
        public static String SetTextWithLength(Span<Byte>  CryptoBuffer,
                                               String      Text,
                                               Int32       Offset)
        {

            var bytes = Encoding.UTF8.GetBytes(Text);

            Span<Byte> trace = stackalloc Byte[4 + bytes.Length];

            BinaryPrimitives.WriteInt32BigEndian(CryptoBuffer[Offset..], bytes.Length);
            BinaryPrimitives.WriteInt32BigEndian(trace,                  bytes.Length);

            bytes.CopyTo(CryptoBuffer[(Offset + 4)..]);
            bytes.CopyTo(trace[4..]);

            var hex = ToHex(trace);

            return bytes.Length > 0
                       ? $"{hex[..8]}·{hex[8..]}"
                       : hex;

        }

        #endregion


        #region IsNullOrEmpty       (Value)

        /// <summary>
        /// Whether the given string is null or empty.
        /// </summary>
        public static Boolean IsNullOrEmpty(String? Value)

            => String.IsNullOrEmpty(Value);

        #endregion

        #region WhenNullOrEmpty     (Value, Replacement)

        /// <summary>
        /// The given string, or the replacement when it is null or empty.
        /// </summary>
        public static String WhenNullOrEmpty(String? Value, String Replacement)

            => String.IsNullOrEmpty(Value)
                   ? Replacement
                   : Value;

        #endregion


        #region (private) Regular expressions

        /// <summary>
        /// An OBIS number of the form "A-B:C.D.E*F", where only C and D are mandatory.
        /// </summary>
        [GeneratedRegex(@"((\d+)\-)?((\d+):)?((\d+)\.)(\d+)(\.(\d+))?(\*(\d+))?")]
        internal static partial Regex OBISRegex();

        /// <summary>A total active energy register: [1-B:|0:]C.8.0[*F] with C = 1 or 2.</summary>
        [GeneratedRegex(@"\A(?:1-(?:[0-9]+|b):|0:)?([12])\.8\.0(?:\*[0-9]+)?\z")]
        private static partial Regex ObisEnergyRegisterRegex();

        /// <summary>A six-byte hexadecimal total active energy register.</summary>
        [GeneratedRegex(@"\A01[0-9a-fA-F]{2}0([12])0800[0-9a-fA-F]{2}\z")]
        private static partial Regex ObisEnergyHexRegex();

        [GeneratedRegex(@"\s+")]
        private static partial Regex WhitespaceRegex();

        /// <summary>
        /// A timestamp ending in a numeric UTC offset, e.g. "2019-02-19T08:47:50+01:00".
        /// A "Z" suffix deliberately does not match: it says the record stores the
        /// instant in UTC, which reveals nothing about the energy meter.
        /// </summary>
        [GeneratedRegex(@"[+-]\d{2}:?\d{2}$")]
        private static partial Regex StatesItsOwnUTCOffsetRegex();

        #endregion


    }

}
