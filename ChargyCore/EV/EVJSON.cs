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

using System.Globalization;
using System.Text.RegularExpressions;

using Newtonsoft.Json.Linq;

#endregion

namespace cloud.charging.open.chargy.EV
{

    /// <summary>
    /// How the CTR-EV verification reads its JSON.
    ///
    /// A JCS signature covers the receipt as it was written, so every receipt is
    /// verified as the JSON object it was read as, the way upstream does: a field
    /// is a string only when it is one, "present" means present, even when null,
    /// and a timestamp is read the way JavaScript's Date.parse() reads it,
    /// to the millisecond.
    /// </summary>
    internal static partial class EVJSON
    {

        [GeneratedRegex(@"^([+-]\d{6}|\d{4})-(\d{2})-(\d{2})(?:[T ](\d{2}):(\d{2})(?::(\d{2})(?:[.,](\d+))?)?)?\s*(Z|z|[+-]\d{2}:?\d{2})?$")]
        private static partial Regex ISO8601();

        #region Str / Bool / Obj / Arr / Objects

        /// <summary>
        /// The text of a JSON string, or null for anything else.
        /// </summary>
        public static String? Str(JToken? JSON)

            => JSON?.Type == JTokenType.String
                   ? JSON.Value<String>()
                   : null;

        /// <summary>
        /// Whether the token is the JSON literal true.
        /// </summary>
        public static Boolean IsTrue(JToken? JSON)

            => JSON?.Type == JTokenType.Boolean && JSON.Value<Boolean>();

        /// <summary>
        /// The boolean value of a JSON boolean, or null for anything else.
        /// </summary>
        public static Boolean? Bool(JToken? JSON)

            => JSON?.Type == JTokenType.Boolean
                   ? JSON.Value<Boolean>()
                   : null;

        /// <summary>
        /// The JSON object, or null for anything else.
        /// </summary>
        public static JObject? Obj(JToken? JSON)

            => JSON as JObject;

        /// <summary>
        /// The JSON array, or null for anything else.
        /// </summary>
        public static JArray? Arr(JToken? JSON)

            => JSON as JArray;

        /// <summary>
        /// Every object of a JSON array, in order; nothing for anything else.
        /// </summary>
        public static IEnumerable<JObject> Objects(JToken? JSON)

            => JSON is JArray array
                   ? array.OfType<JObject>()
                   : [];

        /// <summary>
        /// Whether the value is a number, the way JavaScript's typeof sees it.
        /// </summary>
        public static Boolean IsNumber(JToken? JSON)

            => JSON?.Type is JTokenType.Integer or JTokenType.Float;

        /// <summary>
        /// A JSON number as JavaScript reads it. Newtonsoft.Json keeps an integer
        /// beyond 64 bits as a BigInteger, which it does not convert.
        /// </summary>
        /// <param name="JSON">A JSON number.</param>
        public static Double Number(JToken JSON)

            => JSON is JValue { Value: System.Numerics.BigInteger number }
                   ? (Double) number
                   : JSON.Value<Double>();

        /// <summary>
        /// Whether a property is present (JavaScript: !== undefined), even when null.
        /// </summary>
        public static Boolean Has(JObject? JSON, String Name)

            => JSON?.Property(Name) is not null;

        /// <summary>
        /// Whether a property is missing or null (JavaScript: == null).
        /// </summary>
        public static Boolean IsNullish(JToken? JSON)

            => JSON is null || JSON.Type is JTokenType.Null or JTokenType.Undefined;

        /// <summary>
        /// Whether the value is truthy the way JavaScript sees it.
        /// </summary>
        public static Boolean IsTruthy(JToken? JSON)

            => JSON?.Type switch {
                   null or JTokenType.Null or JTokenType.Undefined  => false,
                   JTokenType.Boolean                               => JSON.Value<Boolean>(),
                   JTokenType.Integer                               => JSON.ToString() != "0",
                   JTokenType.Float                                 => JSON.Value<Double>() is not 0 and not Double.NaN,
                   JTokenType.String                                => (JSON.Value<String>() ?? "").Length > 0,
                   _                                                => true
               };

        /// <summary>
        /// The integer value of a JSON number that is a safe JavaScript integer, or null.
        /// </summary>
        public static Int64? SafeInteger(JToken? JSON)
        {

            if (JSON?.Type == JTokenType.Integer)
            {
                var value = ((JValue) JSON).Value switch {
                                System.Numerics.BigInteger bigInteger  => bigInteger,
                                UInt64                     uint64      => new System.Numerics.BigInteger(uint64),
                                var other                              => new System.Numerics.BigInteger(Convert.ToInt64(other))
                            };
                return System.Numerics.BigInteger.Abs(value) <= 9007199254740991 ? (Int64) value : null;
            }

            if (JSON?.Type == JTokenType.Float)
            {
                var value = JSON.Value<Double>();
                return Double.IsFinite(value) && Math.Floor(value) == value && Math.Abs(value) <= 9007199254740991 ? (Int64) value : null;
            }

            return null;

        }

        /// <summary>
        /// Whether two JSON values are equal the way JavaScript's === sees
        /// them: strings, numbers, booleans and null by value, objects by
        /// reference.
        /// </summary>
        public static Boolean StrictEquals(JToken? Left, JToken? Right)
        {

            if (Left is null || Right is null)
                return Left is null && Right is null;

            if (IsNumber(Left) && IsNumber(Right))
                return Number(Left) == Number(Right);

            if (Left.Type != Right.Type)
                return false;

            return Left.Type switch {
                       JTokenType.String   => Left.Value<String>() == Right.Value<String>(),
                       JTokenType.Boolean  => Left.Value<Boolean>() == Right.Value<Boolean>(),
                       JTokenType.Null     => true,
                       _                   => ReferenceEquals(Left, Right)
                   };

        }

        #endregion

        #region AddDefined(JSON, Name, Value)

        /// <summary>
        /// Add a copy of the given value unless it is missing, the way
        /// JSON.stringify() leaves out a property whose value is undefined.
        /// </summary>
        public static void AddDefined(JObject JSON, String Name, JToken? Value)
        {
            if (Value is not null)
                JSON.Add(Name, Value.DeepClone());
        }

        #endregion

        #region JSString(JSON)

        /// <summary>
        /// What JavaScript's String() makes of a JSON value: a string stays as it
        /// is, a number is written the way JavaScript writes numbers, a missing
        /// value becomes "undefined".
        /// </summary>
        public static String JSString(JToken? JSON)

            => JSON?.Type switch {
                   null                 => "undefined",
                   JTokenType.String    => JSON.Value<String>() ?? "",
                   JTokenType.Integer   => JSON.ToString(Newtonsoft.Json.Formatting.None),
                   JTokenType.Float     => ExactDecimal.From(JSON.Value<Double>()).ToString(),
                   JTokenType.Boolean   => JSON.Value<Boolean>() ? "true" : "false",
                   JTokenType.Null      => "null",
                   JTokenType.Array     => String.Join(",", ((JArray) JSON).Select(item => item.Type is JTokenType.Null ? "" : JSString(item))),
                   JTokenType.Object    => "[object Object]",
                   _                    => JSON.ToString()
               };

        #endregion

        #region ParseTimestampMs(Timestamp)

        /// <summary>
        /// The milliseconds since the Unix epoch of a timestamp, read the way
        /// JavaScript's Date.parse() reads an ISO 8601 text: a date alone is UTC,
        /// a date and time without an offset is local time, digits below the
        /// millisecond are dropped. Null where Date.parse() returns NaN.
        /// </summary>
        /// <param name="Timestamp">A timestamp.</param>
        public static Int64? ParseTimestampMs(String? Timestamp)
        {

            if (Timestamp is null || Timestamp.Trim().Length == 0)
                return null;

            var match = ISO8601().Match(Timestamp.Trim());

            if (match.Success)
            {

                try
                {

                    var year       = Int32.Parse(match.Groups[1].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
                    var month      = Int32.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
                    var day        = Int32.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
                    var hasTime    = match.Groups[4].Success;
                    var hour       = hasTime ? Int32.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture) : 0;
                    var minute     = hasTime ? Int32.Parse(match.Groups[5].Value, CultureInfo.InvariantCulture) : 0;
                    var second     = match.Groups[6].Success ? Int32.Parse(match.Groups[6].Value, CultureInfo.InvariantCulture) : 0;
                    var fraction   = match.Groups[7].Success ? match.Groups[7].Value : "";
                    var millis     = fraction.Length == 0 ? 0 : Int32.Parse((fraction + "00")[..3], CultureInfo.InvariantCulture);

                    if (hour == 24 && minute == 0 && second == 0 && millis == 0)
                        hour = 24;

                    else if (hour > 23 || minute > 59 || second > 59)
                        return null;

                    if (month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(Math.Clamp(year, 1, 9999), month))
                        return null;

                    var local      = new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Unspecified).
                                         AddHours(hour).AddMinutes(minute).AddSeconds(second).AddMilliseconds(millis);

                    TimeSpan offset;

                    if (match.Groups[8].Success)
                    {

                        var zone = match.Groups[8].Value;

                        if (zone is "Z" or "z")
                            offset = TimeSpan.Zero;

                        else
                        {
                            var digits = zone.Replace(":", "");
                            var hours  = Int32.Parse(digits.Substring(1, 2), CultureInfo.InvariantCulture);
                            var mins   = Int32.Parse(digits.Substring(3, 2), CultureInfo.InvariantCulture);
                            if (hours > 23 || mins > 59)
                                return null;
                            offset     = new TimeSpan(hours, mins, 0);
                            if (zone[0] == '-')
                                offset = -offset;
                        }

                    }
                    else if (!hasTime)
                        offset = TimeSpan.Zero;

                    else
                        offset = TimeZoneInfo.Local.GetUtcOffset(local);

                    return new DateTimeOffset(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), offset).ToUnixTimeMilliseconds();

                }
                catch
                {
                    return null;
                }

            }

            return DateTimeOffset.TryParse(Timestamp,
                                           CultureInfo.InvariantCulture,
                                           DateTimeStyles.AllowWhiteSpaces,
                                           out var parsed)
                       ? parsed.ToUnixTimeMilliseconds()
                       : null;

        }

        #endregion

        #region ToISOString(Milliseconds)

        /// <summary>
        /// What JavaScript's Date.prototype.toISOString() writes for the given
        /// milliseconds since the Unix epoch, e.g. "2026-12-03T10:30:00.000Z";
        /// null outside the years 0001 to 9999.
        /// </summary>
        /// <param name="Milliseconds">Milliseconds since the Unix epoch.</param>
        public static String? ToISOString(Int64 Milliseconds)

            => Milliseconds is >= -62135596800000 and <= 253402300799999
                   ? DateTimeOffset.FromUnixTimeMilliseconds(Milliseconds).UtcDateTime.
                         ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture)
                   : null;

        #endregion

    }

}
