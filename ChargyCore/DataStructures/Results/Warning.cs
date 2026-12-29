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

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// A warning about a charge transparency record that does not invalidate it,
    /// e.g. an implausibly large amount of energy for a single charging session.
    /// </summary>
    /// <param name="Message">A multi-language description of the warning.</param>
    /// <param name="Level">How severe the warning is.</param>
    /// <param name="Code">A stable, language-neutral identifier the GUI can branch on, as an <see cref="Error"/> has.</param>
    /// <param name="Details">Optional raw technical detail, e.g. the name of an algorithm. Not localized.</param>
    public class Warning(I18NString     Message,
                         SeverityLevel  Level    = SeverityLevel.Low,
                         String?        Code     = null,
                         String?        Details  = null)
    {

        #region Properties

        /// <summary>
        /// A multi-language description of the warning.
        /// </summary>
        public I18NString     Message    { get; } = Message;

        /// <summary>
        /// How severe the warning is.
        /// </summary>
        public SeverityLevel  Level      { get; } = Level;

        /// <summary>
        /// A stable, language-neutral identifier the GUI can branch on.
        /// </summary>
        public String?        Code       { get; } = Code;

        /// <summary>
        /// Optional raw technical detail, e.g. the name of an algorithm.
        /// </summary>
        public String?        Details    { get; } = Details;

        /// <summary>
        /// Whether a file stated this warning, i.e. it is none that this import found.
        /// </summary>
        internal Boolean      IsStated   { get; private init; }

        #endregion


        #region (static) ReadAll(JSON)

        /// <summary>
        /// The warnings a charge transparency record states, e.g. one that an application
        /// verified and wrote out. None is dropped for its form: an entry that is no
        /// warning object keeps its text as the message.
        /// </summary>
        /// <param name="JSON">A JSON array of warnings.</param>
        internal static IEnumerable<Warning> ReadAll(JToken? JSON)
        {

            if (JSON is not JArray entries)
                yield break;

            foreach (var entry in entries)
                yield return entry is JObject json
                                 ? new Warning(
                                       LenientJSON.ToI18NString(json["message"]),
                                       SeverityLevelExtensions.TryParse(LenientJSON.Text(json["level"]) ?? "") ?? SeverityLevel.Low,
                                       LenientJSON.Text(json["code"]),
                                       LenientJSON.Text(json["details"])
                                   ) { IsStated = true }
                                 : new Warning(LenientJSON.ToI18NString(entry), SeverityLevel.Low) { IsStated = true };

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this warning.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(
                           new JProperty("level",    Level.AsText()),
                           new JProperty("message",  Message.ToJSON())
                       );

            if (Code    is not null)
                json.Add(new JProperty("code",     Code));

            if (Details is not null)
                json.Add(new JProperty("details",  Details));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this warning.
        /// </summary>
        public override String ToString()

            => $"{Level.AsText()}: {Message.FirstText()}{(Details is not null ? $" ({Details})" : "")}";

        #endregion


    }

}
