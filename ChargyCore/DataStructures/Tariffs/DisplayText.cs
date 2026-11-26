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

#endregion

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// A piece of text in one particular language, as used by the alternative
    /// tariff texts of OCPI.
    /// </summary>
    /// <param name="Language">The language of the text.</param>
    /// <param name="Text">The text.</param>
    public class DisplayText(String  Language,
                             String  Text)
    {

        #region Properties

        /// <summary>
        /// The language of the text.
        /// </summary>
        public String  Language    { get; } = Language;

        /// <summary>
        /// The text.
        /// </summary>
        public String  Text        { get; } = Text;

        #endregion


        #region (static) TryParse(JSON, out DisplayText)

        /// <summary>
        /// Try to parse the given JSON as a display text.
        /// </summary>
        /// <param name="JSON">A JSON representation of a display text.</param>
        /// <param name="DisplayText">The parsed display text.</param>
        public static Boolean TryParse(JObject JSON, out DisplayText? DisplayText)
        {

            DisplayText = null;

            var language = JSON["language"]?.Value<String>();
            var text     = JSON["text"]?.    Value<String>();

            if (language is null || text is null)
                return false;

            DisplayText = new DisplayText(language, text);

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this display text.
        /// </summary>
        public JObject ToJSON()

            => new (
                   new JProperty("language",  Language),
                   new JProperty("text",      Text)
               );

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this display text.
        /// </summary>
        public override String ToString()

            => $"[{Language}] {Text}";

        #endregion


    }

}
