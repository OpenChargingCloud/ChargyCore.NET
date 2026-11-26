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
    /// A transparency software an EV driver can use to verify a charge
    /// transparency record.
    /// </summary>
    /// <param name="Name">The name of the transparency software.</param>
    /// <param name="Version">An optional version.</param>
    /// <param name="Manufacturer">An optional manufacturer.</param>
    /// <param name="DownloadURLs">Optional URLs to download the software from.</param>
    public class TransparencySoftware(String                Name,
                                      String?               Version       = null,
                                      String?               Manufacturer  = null,
                                      IEnumerable<String>?  DownloadURLs  = null)
    {

        #region Properties

        /// <summary>
        /// The name of the transparency software.
        /// </summary>
        public String                 Name            { get; } = Name;

        /// <summary>
        /// An optional version.
        /// </summary>
        public String?                Version         { get; } = Version;

        /// <summary>
        /// An optional manufacturer.
        /// </summary>
        public String?                Manufacturer    { get; } = Manufacturer;

        /// <summary>
        /// Optional URLs to download the software from.
        /// </summary>
        public IReadOnlyList<String>  DownloadURLs    { get; } = DownloadURLs?.ToArray() ?? [];

        #endregion


        #region (static) TryParse(JSON, out TransparencySoftware)

        /// <summary>
        /// Try to parse the given JSON as a transparency software.
        /// </summary>
        /// <param name="JSON">A JSON representation of a transparency software.</param>
        /// <param name="TransparencySoftware">The parsed transparency software.</param>
        public static Boolean TryParse(JObject JSON, out TransparencySoftware? TransparencySoftware)
        {

            TransparencySoftware = null;

            var name = JSON["name"]?.Value<String>();

            if (name is null)
                return false;

            TransparencySoftware = new TransparencySoftware(
                                       name,
                                       JSON["version"]?.     Value<String>(),
                                       JSON["manufacturer"]?.Value<String>(),
                                       StringList.Parse(JSON["downloadURLs"])
                                   );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this transparency software.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(
                           new JProperty("name", Name)
                       );

            if (Version      is not null)
                json.Add(new JProperty("version",       Version));

            if (Manufacturer is not null)
                json.Add(new JProperty("manufacturer",  Manufacturer));

            if (DownloadURLs.Count > 0)
                json.Add(new JProperty("downloadURLs",  new JArray(DownloadURLs)));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this transparency software.
        /// </summary>
        public override String ToString()

            => $"{Name}{(Version is not null ? $" v{Version}" : "")}";

        #endregion


    }

}
