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
    /// The firmware of a charging station or an energy meter, including the
    /// checksums that make it identifiable.
    ///
    /// Under the German Calibration Law the legally relevant firmware has to be
    /// identifiable, which is why the checksum matters as much as the version.
    /// </summary>
    /// <param name="Version">An optional firmware version.</param>
    /// <param name="ReleaseDate">An optional release date.</param>
    /// <param name="URL">An optional URL with more information about the firmware.</param>
    /// <param name="Checksum">An optional checksum of the firmware.</param>
    /// <param name="Description">An optional multi-language description.</param>
    /// <param name="Components">Optional individual firmware components.</param>
    /// <param name="Context">An optional JSON-LD context.</param>
    public class Firmware(String?                          Version      = null,
                          String?                          ReleaseDate  = null,
                          String?                          URL          = null,
                          String?                          Checksum     = null,
                          I18NString?                      Description  = null,
                          IEnumerable<FirmwareComponent>?  Components   = null,
                          IEnumerable<String>?             Context      = null)
    {

        #region Properties

        /// <summary>
        /// An optional firmware version.
        /// </summary>
        public String?                            Version          { get; } = Version;

        /// <summary>
        /// An optional release date.
        /// </summary>
        public String?                            ReleaseDate      { get; } = ReleaseDate;

        /// <summary>
        /// An optional URL with more information about the firmware.
        /// </summary>
        public String?                            URL              { get; } = URL;

        /// <summary>
        /// An optional checksum of the firmware.
        /// </summary>
        public String?                            Checksum         { get; } = Checksum;

        /// <summary>
        /// An optional multi-language description.
        /// </summary>
        public I18NString?                        Description      { get; } = Description;

        /// <summary>
        /// Optional individual firmware components.
        /// </summary>
        public IReadOnlyList<FirmwareComponent>   Components       { get; } = Components?.ToArray() ?? [];

        /// <summary>
        /// An optional JSON-LD context.
        /// </summary>
        public IReadOnlyList<String>              JSONLDContext    { get; } = Context?.   ToArray() ?? [];

        #endregion


        #region (static) TryParse(JSON, out Firmware)

        /// <summary>
        /// Try to parse the given JSON as firmware information.
        /// </summary>
        /// <param name="JSON">A JSON representation of firmware information.</param>
        /// <param name="Firmware">The parsed firmware information.</param>
        public static Boolean TryParse(JObject JSON, out Firmware? Firmware)
        {

            var components = new List<FirmwareComponent>();

            if (JSON["components"] is JArray componentArray)
                foreach (var componentJSON in componentArray.OfType<JObject>())
                    if (FirmwareComponent.TryParse(componentJSON, out var component))
                        components.Add(component!);

            Firmware = new Firmware(
                           JSON["version"]?.    Value<String>(),
                           JSON["releaseDate"]?.Value<String>(),
                           JSON["url"]?.        Value<String>(),
                           JSON["checksum"]?.   Value<String>(),
                           JSON["description"] is JObject descriptionJSON
                               ? I18NString.Parse(descriptionJSON)
                               : null,
                           components,
                           PublicKey.ParseContext(JSON["@context"])
                       );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this firmware information.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            if (JSONLDContext.Count == 1)
                json.Add(new JProperty("@context",     JSONLDContext[0]));

            else if (JSONLDContext.Count > 1)
                json.Add(new JProperty("@context",     new JArray(JSONLDContext)));

            if (Version     is not null)
                json.Add(new JProperty("version",      Version));

            if (ReleaseDate is not null)
                json.Add(new JProperty("releaseDate",  ReleaseDate));

            if (URL         is not null)
                json.Add(new JProperty("url",          URL));

            if (Checksum    is not null)
                json.Add(new JProperty("checksum",     Checksum));

            if (Description.IsNotNullOrEmpty())
                json.Add(new JProperty("description",  Description.ToJSON()));

            if (Components.Count > 0)
                json.Add(new JProperty("components",   new JArray(Components.Select(component => component.ToJSON()))));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this firmware information.
        /// </summary>
        public override String ToString()

            => Version ?? "<unknown firmware>";

        #endregion


    }

}
