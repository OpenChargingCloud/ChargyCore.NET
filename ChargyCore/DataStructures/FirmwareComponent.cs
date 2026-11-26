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

using org.GraphDefined.Vanaheimr.Aegir;
using org.GraphDefined.Vanaheimr.Illias;

#endregion

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// One individually versioned part of a firmware.
    /// </summary>
    /// <param name="Id">The identification of the firmware component.</param>
    /// <param name="Version">An optional version.</param>
    /// <param name="Checksum">An optional checksum.</param>
    /// <param name="ReleaseDate">An optional release date.</param>
    /// <param name="URL">An optional URL with more information.</param>
    /// <param name="Description">An optional multi-language description.</param>
    /// <param name="Context">An optional JSON-LD context.</param>
    public class FirmwareComponent(String?               Id           = null,
                                   String?               Version      = null,
                                   String?               Checksum     = null,
                                   String?               ReleaseDate  = null,
                                   String?               URL          = null,
                                   I18NString?           Description  = null,
                                   IEnumerable<String>?  Context      = null)
    {

        #region Properties

        /// <summary>
        /// The identification of the firmware component.
        /// </summary>
        public String?                Id               { get; } = Id;

        /// <summary>
        /// An optional version.
        /// </summary>
        public String?                Version          { get; } = Version;

        /// <summary>
        /// An optional checksum.
        /// </summary>
        public String?                Checksum         { get; } = Checksum;

        /// <summary>
        /// An optional release date.
        /// </summary>
        public String?                ReleaseDate      { get; } = ReleaseDate;

        /// <summary>
        /// An optional URL with more information.
        /// </summary>
        public String?                URL              { get; } = URL;

        /// <summary>
        /// An optional multi-language description.
        /// </summary>
        public I18NString?            Description      { get; } = Description;

        /// <summary>
        /// An optional JSON-LD context.
        /// </summary>
        public IReadOnlyList<String>  JSONLDContext    { get; } = Context?.ToArray() ?? [];

        #endregion


        #region (static) TryParse(JSON, out FirmwareComponent)

        /// <summary>
        /// Try to parse the given JSON as a firmware component.
        /// </summary>
        /// <param name="JSON">A JSON representation of a firmware component.</param>
        /// <param name="FirmwareComponent">The parsed firmware component.</param>
        public static Boolean TryParse(JObject JSON, out FirmwareComponent? FirmwareComponent)
        {

            FirmwareComponent = new FirmwareComponent(
                                    JSON["@id"]?.        Value<String>(),
                                    JSON["version"]?.    Value<String>(),
                                    JSON["checksum"]?.   Value<String>(),
                                    JSON["releaseDate"]?.Value<String>(),
                                    JSON["url"]?.        Value<String>(),
                                    JSON["description"] is JObject descriptionJSON
                                        ? I18NString.Parse(descriptionJSON)
                                        : null,
                                    PublicKey.ParseContext(JSON["@context"])
                                );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this firmware component.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            if (Id is not null)
                json.Add(new JProperty("@id",          Id));

            if (JSONLDContext.Count == 1)
                json.Add(new JProperty("@context",     JSONLDContext[0]));

            else if (JSONLDContext.Count > 1)
                json.Add(new JProperty("@context",     new JArray(JSONLDContext)));

            if (Description.IsNotNullOrEmpty())
                json.Add(new JProperty("description",  Description.ToJSON()));

            if (Version     is not null)
                json.Add(new JProperty("version",      Version));

            if (ReleaseDate is not null)
                json.Add(new JProperty("releaseDate",  ReleaseDate));

            if (Checksum    is not null)
                json.Add(new JProperty("checksum",     Checksum));

            if (URL         is not null)
                json.Add(new JProperty("url",          URL));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this firmware component.
        /// </summary>
        public override String ToString()

            => $"{Id ?? "<unknown component>"}{(Version is not null ? $" v{Version}" : "")}";

        #endregion


    }

}
