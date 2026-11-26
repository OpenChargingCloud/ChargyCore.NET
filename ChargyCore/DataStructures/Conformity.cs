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
    /// A conformity assessment certificate: the proof that a charging station or
    /// an energy meter type was approved for use under the German Calibration Law.
    /// </summary>
    /// <param name="CertificateId">The identification of the certificate.</param>
    /// <param name="NotBefore">The start of the validity period.</param>
    /// <param name="NotAfter">The end of the validity period.</param>
    /// <param name="FreeText">A free text description.</param>
    /// <param name="URL">An optional URL of the certificate.</param>
    /// <param name="OfficialSoftware">The transparency software that is officially part of the charging station.</param>
    /// <param name="CompatibleSoftware">
    /// Other transparency software that can verify these records but is not
    /// officially part of the charging station.
    /// </param>
    public class Conformity(String                              CertificateId,
                            String                              NotBefore,
                            String                              NotAfter,
                            String                              FreeText,
                            String?                             URL                 = null,
                            IEnumerable<TransparencySoftware>?  OfficialSoftware    = null,
                            IEnumerable<TransparencySoftware>?  CompatibleSoftware  = null)
    {

        #region Properties

        /// <summary>
        /// The identification of the certificate.
        /// </summary>
        public String                                CertificateId         { get; } = CertificateId;

        /// <summary>
        /// The start of the validity period.
        /// </summary>
        public String                                NotBefore             { get; } = NotBefore;

        /// <summary>
        /// The end of the validity period.
        /// </summary>
        public String                                NotAfter              { get; } = NotAfter;

        /// <summary>
        /// A free text description.
        /// </summary>
        public String                                FreeText              { get; } = FreeText;

        /// <summary>
        /// An optional URL of the certificate.
        /// </summary>
        public String?                               URL                   { get; } = URL;

        /// <summary>
        /// The transparency software that is officially part of the charging station.
        /// </summary>
        public IReadOnlyList<TransparencySoftware>   OfficialSoftware      { get; } = OfficialSoftware?.  ToArray() ?? [];

        /// <summary>
        /// Other transparency software that can verify these records.
        /// </summary>
        public IReadOnlyList<TransparencySoftware>   CompatibleSoftware    { get; } = CompatibleSoftware?.ToArray() ?? [];

        #endregion


        #region (static) TryParse(JSON, out Conformity)

        /// <summary>
        /// Try to parse the given JSON as a conformity certificate.
        /// </summary>
        /// <param name="JSON">A JSON representation of a conformity certificate.</param>
        /// <param name="Conformity">The parsed conformity certificate.</param>
        public static Boolean TryParse(JObject JSON, out Conformity? Conformity)
        {

            Conformity = null;

            var certificateId = JSON["certificateId"]?.Value<String>();

            if (certificateId is null)
                return false;

            Conformity = new Conformity(
                             certificateId,
                             JSON["notBefore"]?.Value<String>() ?? "",
                             JSON["notAfter"]?. Value<String>() ?? "",
                             JSON["freeText"]?. Value<String>() ?? "",
                             JSON["url"]?.      Value<String>(),
                             TransparencySoftwareList.Parse(JSON["officialSoftware"]),
                             TransparencySoftwareList.Parse(JSON["compatibleSoftware"])
                         );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this conformity certificate.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(
                           new JProperty("certificateId", CertificateId)
                       );

            if (URL is not null)
                json.Add(new JProperty("url",                 URL));

            json.Add(new JProperty("notBefore",               NotBefore));
            json.Add(new JProperty("notAfter",                NotAfter));

            if (OfficialSoftware.  Count > 0)
                json.Add(new JProperty("officialSoftware",    new JArray(OfficialSoftware.  Select(software => software.ToJSON()))));

            if (CompatibleSoftware.Count > 0)
                json.Add(new JProperty("compatibleSoftware",  new JArray(CompatibleSoftware.Select(software => software.ToJSON()))));

            json.Add(new JProperty("freeText",                FreeText));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this conformity certificate.
        /// </summary>
        public override String ToString()

            => CertificateId;

        #endregion


    }

}
