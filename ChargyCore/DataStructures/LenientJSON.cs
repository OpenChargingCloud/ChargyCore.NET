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

using System.Numerics;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using org.GraphDefined.Vanaheimr.Illias;

#endregion

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// Typed values of the JSON of a reading that states something else.
    ///
    /// A charge transparency record is not refused as a whole because a unit is an
    /// object or a scale does not fit its type: the reading is verified with what
    /// a signed field of the meter would take of such a value, and the verifiers
    /// compare the JSON as it was written once the signature holds.
    /// </summary>
    internal static class LenientJSON
    {

        #region Text   (JSON)

        /// <summary>
        /// The value as text, or null when there is none. An object or an array
        /// becomes its JSON, which is no identification, unit or code of anything.
        /// </summary>
        /// <param name="JSON">A JSON value.</param>
        public static String? Text(JToken? JSON)

            => JSON switch {
                   null           => null,
                   JValue { Value: BigInteger number }
                                  => number.ToString(System.Globalization.CultureInfo.InvariantCulture),
                   JValue value   => value.Value<String>(),
                   _              => JSON.ToString(Formatting.None)
               };

        #endregion

        #region ToI18NString(JSON)

        /// <summary>
        /// A multi-language text. Older records have plain texts instead, which are English.
        /// </summary>
        /// <param name="JSON">A JSON value.</param>
        public static I18NString ToI18NString(JToken? JSON)

            => JSON is JObject texts
                   ? I18NString.Parse(texts) ?? I18NString.Empty
                   : I18NString.Create(Text(JSON) ?? "");

        #endregion

        #region Integer(JSON)

        /// <summary>
        /// The value as an integer, without its fraction, or null when it is no number.
        /// </summary>
        /// <param name="JSON">A JSON value.</param>
        public static BigInteger? Integer(JToken? JSON)

            => JSON is JValue number
                   ? number.Value switch {
                         // Newtonsoft.Json converts no BigInteger to a smaller type.
                         BigInteger value                              => value,
                         Double     value when Double.IsFinite(value)  => new BigInteger(value),
                         Decimal    value                              => new BigInteger(value),
                         String     value when BigInteger.TryParse(value,
                                                                   System.Globalization.NumberStyles.Integer,
                                                                   System.Globalization.CultureInfo.InvariantCulture,
                                                                   out var parsed)
                                                                       => parsed,
                         SByte or Byte or Int16 or UInt16 or
                         Int32 or UInt32 or Int64                      => new BigInteger(number.Value<Int64>()),
                         UInt64     value                              => value,
                         _                                             => null
                     }
                   : null;

        #endregion

        #region ToInt32/ToUInt16/ToInt64(JSON)

        /// <summary>
        /// The lowest 32 bits of the value, or null when it is no number.
        /// </summary>
        /// <param name="JSON">A JSON value.</param>
        public static Int32? ToInt32(JToken? JSON)

            => Integer(JSON) is BigInteger number
                   ? unchecked((Int32) (UInt32) (number & UInt32.MaxValue))
                   : null;

        /// <summary>
        /// The lowest 16 bits of the value, or null when it is no number.
        /// </summary>
        /// <param name="JSON">A JSON value.</param>
        public static UInt16? ToUInt16(JToken? JSON)

            => Integer(JSON) is BigInteger number
                   ? (UInt16) (number & UInt16.MaxValue)
                   : null;

        /// <summary>
        /// The lowest 64 bits of the value, or null when it is no number.
        /// </summary>
        /// <param name="JSON">A JSON value.</param>
        public static Int64? ToInt64(JToken? JSON)

            => Integer(JSON) is BigInteger number
                   ? unchecked((Int64) (UInt64) (number & UInt64.MaxValue))
                   : null;

        #endregion

        #region ToDisplayPrefix(JSON)

        /// <summary>
        /// The display prefix, which is numeric on the wire, or null when the value is none.
        /// </summary>
        /// <param name="JSON">A JSON value.</param>
        public static DisplayPrefix? ToDisplayPrefix(JToken? JSON)

            => JSON?.Type == JTokenType.Integer            &&
               ToInt32(JSON) is Int32 number               &&
               Integer(JSON) == number                     &&
               Enum.IsDefined((DisplayPrefix) number)
                   ? (DisplayPrefix) number
                   : null;

        #endregion

    }

}
