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

using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.EV;

#endregion

namespace cloud.charging.open.chargy.Formats
{

    /// <summary>
    /// Whether the reading a record shows is the one its signature covers.
    ///
    /// A valid signature covers bytes, not the fields of the record that are shown.
    /// A record read as CTR JSON can state both and let them differ: a unit text
    /// beside the signed unit code, or a number that only fits its signed field
    /// after the upper bits are cut off. The verifiers of the formats that rebuild
    /// their signed bytes from the record use these checks once the signature holds.
    ///
    /// All of them look at the JSON as it was written and not at the typed
    /// properties made from it: those have already rounded a fraction, cut a wide
    /// number or dropped a value of an unexpected type, which is exactly what must
    /// not go unnoticed here.
    /// </summary>
    internal static partial class SignedReadings
    {

        #region (private) JSON helpers

        /// <summary>
        /// Whether the given JSON is absent or null.
        /// </summary>
        /// <param name="JSON">A JSON value.</param>
        internal static Boolean IsAbsent(JToken? JSON)

            => JSON is null || JSON.Type is JTokenType.Null or JTokenType.Undefined;

        /// <summary>
        /// The text of a JSON string, or null when the value is anything else.
        /// </summary>
        /// <param name="JSON">A JSON value.</param>
        internal static String? TextOf(JToken? JSON)

            => JSON is JValue { Type: JTokenType.String or JTokenType.Date } value
                   ? value.Value<String>()
                   : null;

        /// <summary>
        /// The integer a JSON number is, or null for a fraction or anything else.
        /// </summary>
        /// <param name="JSON">A JSON value.</param>
        internal static BigInteger? IntegerOf(JToken? JSON)

            => JSON is JValue number
                   ? number.Value switch {
                         BigInteger value                                    => value,
                         Double     value when Double. IsInteger(value)      => new BigInteger(value),
                         Decimal    value when Decimal.IsInteger(value)      => new BigInteger(value),
                         Int64      value                                    => value,
                         Int32      value                                    => value,
                         UInt16     value                                    => value,
                         UInt32     value                                    => value,
                         UInt64     value                                    => value,
                         _                                                   => null
                     }
                   : null;

        /// <summary>
        /// Whether the given JSON is exactly this integer.
        /// </summary>
        /// <param name="JSON">A JSON value.</param>
        /// <param name="Value">The expected integer.</param>
        internal static Boolean IsInteger(JToken? JSON, BigInteger Value)

            => IntegerOf(JSON) == Value;

        #endregion


        #region FitsUnsigned     (JSON, Bits)

        /// <summary>
        /// Whether an unsigned field of this width holds the value unchanged. The
        /// value may be written as a number or as its digits.
        /// </summary>
        /// <param name="JSON">The value shown.</param>
        /// <param name="Bits">The width of the signed field.</param>
        public static Boolean FitsUnsigned(JToken?  JSON,
                                           Int32    Bits)

            => NumberOf(JSON) is BigInteger number &&
               number.Sign >= 0 &&
               number < BigInteger.One << Bits;

        /// <summary>
        /// The integer a JSON number or the digits of a text state, or null.
        /// </summary>
        /// <param name="JSON">A JSON value.</param>
        internal static BigInteger? NumberOf(JToken? JSON)

            => TextOf(JSON) is String text
                   ? text.Length > 0 && text.All(Char.IsAsciiDigit)
                         ? BigInteger.Parse(text, CultureInfo.InvariantCulture)
                         : null
                   : IntegerOf(JSON);

        #endregion

        #region FitsSigned       (JSON, Bits)

        /// <summary>
        /// Whether a two's complement field of this width holds the value unchanged.
        /// </summary>
        /// <param name="JSON">The value shown.</param>
        /// <param name="Bits">The width of the signed field.</param>
        public static Boolean FitsSigned(JToken?  JSON,
                                         Int32    Bits)

            => IntegerOf(JSON) is BigInteger number &&
               number >= -(BigInteger.One << (Bits - 1)) &&
               number <    BigInteger.One << (Bits - 1);

        #endregion

        #region FitsHex          (JSON, Bytes)

        /// <summary>
        /// Whether the text is the complete hexadecimal form of a field of this width.
        /// </summary>
        /// <param name="JSON">The value shown.</param>
        /// <param name="Bytes">The width of the signed field.</param>
        public static Boolean FitsHex(JToken?  JSON,
                                      Int32    Bytes)

            => TextOf(JSON) is String text &&
               text.Length == 2 * Bytes &&
               text.All(Char.IsAsciiHexDigit);

        #endregion

        #region FitsText         (JSON, Bytes)

        /// <summary>
        /// Whether the text ends within its field instead of running into the next one.
        /// </summary>
        /// <param name="JSON">The value shown.</param>
        /// <param name="Bytes">The width of the signed field.</param>
        public static Boolean FitsText(JToken?  JSON,
                                       Int32    Bytes)

            => TextOf(JSON) is String text &&
               Encoding.UTF8.GetByteCount(text) <= Bytes;

        #endregion

        #region FitsTime32       (JSON)

        /// <summary>
        /// Whether a 32 bit field holds the time unchanged. Some meters sign their
        /// local time, so a clock that was never set can lie a day before 1970.
        /// </summary>
        /// <param name="JSON">The timestamp shown.</param>
        public static Boolean FitsTime32(JToken? JSON)

            => InstantOf(TextOf(JSON)) is DateTimeOffset instant &&
               instant >= DateTimeOffset.UnixEpoch.AddDays(-1) &&
               instant <  DateTimeOffset.UnixEpoch.AddSeconds(1L << 32).AddDays(1);

        #endregion

        #region InstantOf        (Timestamp)

        /// <summary>
        /// The instant a timestamp states, or null when it is none.
        /// </summary>
        /// <param name="Timestamp">A timestamp.</param>
        public static DateTimeOffset? InstantOf(String? Timestamp)
        {

            try
            {
                // .NET reads more than ISO 8601, e.g. a year with leading zeros. Such a
                // text is no timestamp for the other implementations.
                return Timestamp is not null && ISO8601Regex().IsMatch(Timestamp)
                           ? ChargyLib.ParseUTC(Timestamp)
                           : null;
            }
            catch (FormatException)
            {
                return null;
            }

        }

        [GeneratedRegex(@"^\s*\d{4}-\d{2}-\d{2}[Tt ]")]
        private static partial Regex ISO8601Regex();

        #endregion

        #region IsWholeOBIS      (JSON)

        /// <summary>
        /// Whether <see cref="ChargyLib.OBIS2Hex(String)"/> encodes the complete
        /// text, without an ignored remainder.
        /// </summary>
        /// <param name="JSON">The OBIS code shown.</param>
        public static Boolean IsWholeOBIS(JToken? JSON)
        {

            if (TextOf(JSON) is not String obis)
                return false;

            var match = ChargyLib.OBISRegex().Match(obis);

            return match.Success       &&
                   match.Value == obis &&
                   new[] { 2, 4, 6, 7, 9, 11 }.All(group => !match.Groups[group].Success ||
                                                            Byte.TryParse(match.Groups[group].Value, NumberStyles.None, CultureInfo.InvariantCulture, out _));

        }

        #endregion


        #region IsUnitOfCode     (Unit, Code)

        /// <summary>
        /// Whether the unit shown is the one of the signed DLMS unit code. The scale
        /// is signed for the base unit, so a prefix like kWh would multiply it once
        /// more. Codes 0 and 255 state no unit.
        /// </summary>
        /// <param name="Unit">The unit shown.</param>
        /// <param name="Code">The signed unit code.</param>
        public static Boolean IsUnitOfCode(JToken?     Unit,
                                           BigInteger  Code)
        {

            if (IsAbsent(Unit) || Code == 0 || Code == 255)
                return true;

            if (TextOf(Unit)?.Trim() is not String text)
                return false;

            if (text.Length == 0)
                return true;

            if (Code == 27)
                return text.Equals("W",    StringComparison.OrdinalIgnoreCase) ||
                       text.Equals("Watt", StringComparison.OrdinalIgnoreCase);

            var symbol = EnergyQuantities.EnergyUnitOf(text);

            return Code == 30             ? symbol == "Wh"
                 : Code == 22 || Code == 25 ? symbol == "J"
                 : symbol is null;

        }

        #endregion

        #region StatesPhenomena  (Measurement)

        /// <summary>
        /// Whether the measurement lists phenomena. The applications show the first
        /// one instead of the measurement. Only the BSM import creates them.
        /// </summary>
        /// <param name="Measurement">The measurement shown.</param>
        public static Boolean StatesPhenomena(JObject Measurement)

            => !IsAbsent(Measurement["phenomena"]) &&
               Measurement["phenomena"] is not JArray { Count: 0 };

        #endregion

        #region ReplacesSignedUnit(Measurement)

        /// <summary>
        /// Whether a field replaces the signed unit and scale: "alreadyScaled"
        /// drops the scale.
        /// </summary>
        /// <param name="Measurement">The measurement shown.</param>
        public static Boolean ReplacesSignedUnit(JObject Measurement)

            => StatesPhenomena(Measurement) ||
               !IsAbsent(Measurement["alreadyScaled"]) && !IsBoolean(Measurement["alreadyScaled"], false);

        /// <summary>
        /// Whether the given JSON is exactly this boolean.
        /// </summary>
        /// <param name="JSON">A JSON value.</param>
        /// <param name="Value">The expected boolean.</param>
        public static Boolean IsBoolean(JToken? JSON, Boolean Value)

            => JSON is JValue { Value: Boolean value } && value == Value;

        #endregion

        #region ShowsSignedUnit  (Measurement)

        /// <summary>
        /// Whether unit and scale shown are those of the signed unit code and scale.
        /// </summary>
        /// <param name="Measurement">The measurement shown.</param>
        public static Boolean ShowsSignedUnit(JObject Measurement)

            => FitsUnitCode(Measurement, out var code)      &&
               FitsSigned  (Measurement["scale"], 8)        &&
               IsUnitOfCode(Measurement["unit"],  code)     &&
               !ReplacesSignedUnit(Measurement);

        /// <summary>
        /// Whether the unit code shown fits its signed byte. An absent one is signed as 0.
        /// </summary>
        /// <param name="Measurement">The measurement shown.</param>
        /// <param name="Code">The unit code.</param>
        private static Boolean FitsUnitCode(JObject Measurement, out BigInteger Code)
        {

            Code = 0;

            if (IsAbsent(Measurement["unitEncoded"]))
                return true;

            // The signed byte is the same for a code given as text.
            if (NumberOf(Measurement["unitEncoded"]) is not BigInteger code || code < 0 || code > 255)
                return false;

            Code = code;

            return true;

        }

        #endregion

        #region IsSignedMeter    (Measurement, Session, SignedId)

        /// <summary>
        /// Whether a session names no other meter than the one of its signed readings.
        /// </summary>
        /// <param name="Measurement">The measurement shown.</param>
        /// <param name="Session">The charging session shown.</param>
        /// <param name="SignedId">The identification of the meter that signed.</param>
        public static Boolean IsSignedMeter(JObject  Measurement,
                                            JObject  Session,
                                            String   SignedId)
        {

            var signedId = WithoutWhitespace(SignedId);

            Boolean IsSame(JToken? Id)
                => IsAbsent(Id) ||
                   TextOf(Id) is String id && WithoutWhitespace(id).Equals(signedId, StringComparison.OrdinalIgnoreCase);

            return IsSame(Measurement["energyMeterId"]) &&
                   IsSame(Session    ["meterId"]);

        }

        /// <summary>
        /// The text without any whitespace, the way hexadecimal texts are compared.
        /// </summary>
        /// <param name="Text">A text.</param>
        public static String WithoutWhitespace(String Text)

            => String.Concat(Text.Where(character => !Char.IsWhiteSpace(character)));

        #endregion


        #region LowUInt32        (Number)

        /// <summary>
        /// The number as a 32 bit field takes it: the lowest 32 bits, or 0 for a
        /// text that is no number. Whether anything was cut off is only checked
        /// once the signature holds, so that a wrong signature stays the reason.
        /// </summary>
        /// <param name="Number">A number written as text.</param>
        public static UInt32 LowUInt32(String? Number)

            => BigInteger.TryParse(Number, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
                   ? (UInt32) (number & UInt32.MaxValue)
                   : 0;

        #endregion

    }

}
