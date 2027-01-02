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

using System.Buffers;
using System.Globalization;
using System.Text;

using Newtonsoft.Json.Linq;

#endregion

namespace cloud.charging.open.chargy.Crypto
{

    /// <summary>
    /// The JSON Canonicalization Scheme of RFC 8785, as canonicalJSONStringify() of
    /// ChargyCore.TS and json::canonical() of ChargyCore.RS write it: what a Chargy
    /// signs, hashes and archives as JSON.
    ///
    /// This is not the canonical JSON of Styx (Illias.CanonicalJSON). That one is a
    /// format of its own, which escapes more characters and keeps the scale of a
    /// decimal. WWCP signs and hashes with it, so a published proof of a meter key
    /// (PublishedMeterEvidence) needs it, and nothing else here may use it: a valid
    /// signature over a text with an emoji or over the number 1e-7 would be refused.
    /// </summary>
    public static class JCS
    {

        #region Data

        private const String hexDigits = "0123456789abcdef";

        /// <summary>
        /// The characters that are not always written as they are.
        /// </summary>
        private static readonly SearchValues<Char> special
            = SearchValues.Create([.. Enumerable.Range(0x0000, 0x20). Select(code => (Char) code),
                                   '"', '\\',
                                   .. Enumerable.Range(0xD800, 0x800).Select(code => (Char) code)]);

        #endregion


        #region Serialize  (JSON)

        /// <summary>
        /// The canonical JSON of the given value.
        /// </summary>
        /// <param name="JSON">A JSON value.</param>
        /// <exception cref="NotSupportedException">When the value has no representation in JSON.</exception>
        public static String Serialize(JToken JSON)
        {

            ArgumentNullException.ThrowIfNull(JSON);

            var text = new StringBuilder();
            Write(text, JSON);
            return text.ToString();

        }

        #endregion

        #region ToUTF8Bytes(JSON)

        /// <summary>
        /// The UTF-8 bytes of the canonical JSON of the given value.
        /// </summary>
        /// <param name="JSON">A JSON value.</param>
        /// <exception cref="NotSupportedException">When the value has no representation in JSON.</exception>
        public static Byte[] ToUTF8Bytes(JToken JSON)

            => Encoding.UTF8.GetBytes(Serialize(JSON));

        #endregion


        #region (private) Write      (Text, JSON)

        private static void Write(StringBuilder Text, JToken JSON)
        {

            switch (JSON)
            {

                case JObject obj:
                {
                    Text.Append('{');
                    var first = true;
                    foreach (var property in obj.Properties().OrderBy(property => property.Name, StringComparer.Ordinal))
                    {
                        if (!first)
                            Text.Append(',');
                        first = false;
                        WriteString(Text, property.Name);
                        Text.Append(':');
                        Write(Text, property.Value);
                    }
                    Text.Append('}');
                    return;
                }

                case JArray array:
                {
                    Text.Append('[');
                    for (var i = 0; i < array.Count; i++)
                    {
                        if (i > 0)
                            Text.Append(',');
                        Write(Text, array[i]);
                    }
                    Text.Append(']');
                    return;
                }

                case JValue value:
                    WriteValue(Text, value);
                    return;

                default:
                    throw new NotSupportedException($"A JSON token of type '{JSON.Type}' can not be represented as canonical JSON.");

            }

        }

        #endregion

        #region (private) WriteValue (Text, JSON)

        private static void WriteValue(StringBuilder Text, JValue JSON)
        {

            if (JSON.Type == JTokenType.Null || (JSON.Value is null && JSON.Type != JTokenType.Undefined))
            {
                Text.Append("null");
                return;
            }

            switch (JSON.Type)
            {

                case JTokenType.Boolean:
                    Text.Append((Boolean) JSON.Value! ? "true" : "false");
                    break;

                case JTokenType.Integer:
                case JTokenType.Float:
                    // Read from the digits: the conversion of a Decimal to a Double is not always the nearest one.
                    Text.Append(NumberToString(
                                    JSON.Value is Double number
                                        ? number
                                        : Double.Parse(Convert.ToString(JSON.Value, CultureInfo.InvariantCulture)!,
                                                       NumberStyles.Float,
                                                       CultureInfo.InvariantCulture)
                                ));
                    break;

                case JTokenType.String:
                    WriteString(Text, (String) JSON.Value!);
                    break;

                // The readers of this library leave timestamps alone, a caller may still have put one in.
                case JTokenType.Date:
                    WriteString(Text, ((IFormattable) JSON.Value!).ToString("o", CultureInfo.InvariantCulture));
                    break;

                case JTokenType.Bytes:
                    WriteString(Text, Convert.ToBase64String((Byte[]) JSON.Value!));
                    break;

                default:
                    throw new NotSupportedException($"A JSON value of type '{JSON.Type}' can not be represented as canonical JSON.");

            }

        }

        #endregion

        #region (private) WriteString(Text, Value)

        /// <summary>
        /// Write a string as JSON.stringify() does: only quotes, backslashes and the
        /// control characters below U+0020 are escaped. RFC 8785 knows no unpaired
        /// surrogate. It is written as its escape, never as U+FFFD, so that no two
        /// different texts are written alike.
        /// </summary>
        private static void WriteString(StringBuilder Text, String Value)
        {

            Text.Append('"');

            var rest = Value.AsSpan();

            while (rest.IndexOfAny(special) is var index && index >= 0)
            {

                Text.Append(rest[..index]);

                var character  = rest[index];
                var length     = 1;

                switch (character)
                {

                    case '"':   Text.Append("\\\"");  break;
                    case '\\':  Text.Append("\\\\");  break;
                    case '\b':  Text.Append("\\b");   break;
                    case '\t':  Text.Append("\\t");   break;
                    case '\n':  Text.Append("\\n");   break;
                    case '\f':  Text.Append("\\f");   break;
                    case '\r':  Text.Append("\\r");   break;

                    default:
                        if (Char.IsHighSurrogate(character) && index + 1 < rest.Length && Char.IsLowSurrogate(rest[index + 1]))
                        {
                            length = 2;
                            Text.Append(rest.Slice(index, length));
                        }
                        else
                            Text.Append("\\u").
                                 Append(hexDigits[ character >> 12       ]).
                                 Append(hexDigits[(character >>  8) & 0xF]).
                                 Append(hexDigits[(character >>  4) & 0xF]).
                                 Append(hexDigits[ character        & 0xF]);
                        break;

                }

                rest = rest[(index + length)..];

            }

            Text.Append(rest).Append('"');

        }

        #endregion

        #region (private) NumberToString(Number)

        /// <summary>
        /// The Number::toString of ECMAScript, which RFC 8785 requires: the shortest
        /// digits that give the same double, without an exponent from 1e-6 up to, but
        /// not including, 1e21.
        /// </summary>
        private static String NumberToString(Double Number)
        {

            if (!Double.IsFinite(Number))
                throw new NotSupportedException("A number that is not finite can not be represented as canonical JSON.");

            // Also the negative zero.
            if (Number == 0)
                return "0";

            // d.ddddE+xxx with the shortest digits
            var text      = Math.Abs(Number).ToString("R", CultureInfo.InvariantCulture);
            var e         = text.IndexOf('E');
            var exponent  = e < 0 ? 0 : Int32.Parse(text.AsSpan(e + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            var mantissa  = e < 0 ? text : text[..e];
            var point     = mantissa.IndexOf('.');
            var digits    = mantissa.Replace(".", "", StringComparison.Ordinal);

            // The value is 0.digits * 10^position, without zeros around the digits.
            var position  = (point < 0 ? mantissa.Length : point) + exponent;
            position     -= digits.Length - digits.TrimStart('0').Length;
            digits        = digits.Trim('0');

            var sign      = Number < 0 ? "-" : "";

            if (position is > 21 or <= -6)
                return String.Concat(
                           sign,
                           digits.Length == 1 ? digits : digits[..1] + "." + digits[1..],
                           position > 0 ? "e+" : "e-",
                           Math.Abs(position - 1).ToString(CultureInfo.InvariantCulture)
                       );

            return sign + (position <= 0              ? "0." + new String('0', -position) + digits
                         : position >= digits.Length  ? digits + new String('0', position - digits.Length)
                         :                              digits[..position] + "." + digits[position..]);

        }

        #endregion

    }

}
