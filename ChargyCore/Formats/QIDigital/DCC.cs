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

using Newtonsoft.Json.Linq;

using org.GraphDefined.Vanaheimr.Illias;

#endregion

namespace cloud.charging.open.chargy.Formats.QIDigital
{

    /// <summary>
    /// The building blocks of a Digital Calibration Certificate.
    ///
    /// These are a transliteration of the PTB's DCC schema
    /// (https://gitlab.com/ptb/dcc/xsd-dcc), by way of the TypeScript declarations
    /// in ChargyCore.TS. The point of having them in a charge transparency library
    /// is the link they make: a charging station's meter is only trustworthy
    /// because some accredited laboratory calibrated it, and a DCC is that
    /// laboratory's statement, in a form software can check rather than a PDF
    /// somebody has to believe.
    ///
    /// Nothing in ChargyCore.TS reads or writes these — they are declarations for
    /// consumers of the library, and they are equally unexercised here. Anywhere
    /// the schema itself says "type not specified", the value is kept as raw JSON
    /// rather than guessed at.
    /// </summary>
    public static class DCC
    {

        #region (internal, static) JSON helpers

        /// <summary>
        /// A string property, or null when it is absent or not a string.
        /// </summary>
        internal static String? Text(JObject?  JSON,
                                     String    Key)

            => JSON?[Key]?.Type == JTokenType.String
                   ? JSON[Key]!.Value<String>()
                   : null;

        /// <summary>
        /// A boolean property, or null when it is absent or not a boolean.
        /// </summary>
        internal static Boolean? Flag(JObject?  JSON,
                                      String    Key)

            => JSON?[Key]?.Type == JTokenType.Boolean
                   ? JSON[Key]!.Value<Boolean>()
                   : null;

        /// <summary>
        /// A numeric property, or null when it is absent or not a number.
        /// </summary>
        internal static Decimal? Number(JObject?  JSON,
                                        String    Key)

            => JSON?[Key]?.Type == JTokenType.Integer ||
               JSON?[Key]?.Type == JTokenType.Float
                   ? JSON[Key]!.AsDecimal()
                   : null;

        /// <summary>
        /// An array of strings, or an empty list when it is absent.
        /// </summary>
        internal static IEnumerable<String> Texts(JObject?  JSON,
                                                  String    Key)

            => JSON?[Key] is JArray array
                   ? array.Where (element => element.Type == JTokenType.String).
                           Select(element => element.Value<String>()!)
                   : [];

        /// <summary>
        /// An array of objects, mapped, or an empty list when it is absent.
        /// </summary>
        internal static IEnumerable<T> Array<T>(JObject?           JSON,
                                                String             Key,
                                                Func<JObject, T>   Parse)

            => JSON?[Key] is JArray array
                   ? array.OfType<JObject>().Select(Parse)
                   : [];

        /// <summary>
        /// An object property, or null when it is absent or not an object.
        /// </summary>
        internal static JObject? Object(JObject?  JSON,
                                        String    Key)

            => JSON?[Key] as JObject;

        /// <summary>
        /// A multi-language text, which the DCC writes as a language-keyed object.
        /// </summary>
        internal static I18NString? I18N(JObject?  JSON,
                                         String    Key)
        {

            if (JSON?[Key] is not JObject text)
                return null;

            var result = I18NString.Empty;

            foreach (var property in text.Properties())
                if (property.Value.Type == JTokenType.String)
                    result = result.Set(
                                 LanguagesExtensions.TryParse(property.Name) ?? Languages.en,
                                 property.Value.Value<String>()!
                             );

            return result.IsNotNullOrEmpty()
                       ? result
                       : null;

        }

        /// <summary>
        /// A timestamp, kept as the text the certificate wrote.
        /// </summary>
        internal static String? Timestamp(JObject?  JSON,
                                          String    Key)

            => Text(JSON, Key);

        /// <summary>
        /// Add a property when it has a value.
        /// </summary>
        internal static void AddIfSet(JObject  JSON,
                                      String   Key,
                                      Object?  Value)
        {

            switch (Value)
            {

                case null:
                    return;

                case String text when text.Length == 0:
                    return;

                case I18NString i18n:
                    if (i18n.IsNotNullOrEmpty())
                        JSON.Add(new JProperty(Key, new JObject(
                            i18n.Select(text => new JProperty(text.Language.ToString(), text.Text))
                        )));
                    return;

                case System.Collections.IEnumerable list and not String:
                    var array = new JArray(list.Cast<Object>().Select(ToToken));
                    if (array.Count > 0)
                        JSON.Add(new JProperty(Key, array));
                    return;

                default:
                    JSON.Add(new JProperty(Key, ToToken(Value)));
                    return;

            }

        }

        /// <summary>
        /// One value as JSON, whatever kind of thing it is.
        /// </summary>
        private static JToken ToToken(Object Value)

            => Value switch {
                   JToken token         => token,
                   IDCCElement element  => element.ToJSON(),
                   _                    => JToken.FromObject(Value)
               };

        #endregion

    }

}
