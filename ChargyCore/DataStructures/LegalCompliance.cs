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
    /// Everything that documents that a device may legally be used for billing:
    /// its conformity assessments and its calibrations.
    /// </summary>
    /// <param name="FreeText">A free text description.</param>
    /// <param name="Conformity">Optional conformity certificates.</param>
    /// <param name="Calibration">Optional calibration certificates.</param>
    /// <param name="URL">An optional URL with more information.</param>
    public class LegalCompliance(String                     FreeText,
                                 IEnumerable<Conformity>?   Conformity   = null,
                                 IEnumerable<Calibration>?  Calibration  = null,
                                 String?                    URL          = null)
    {

        #region Properties

        /// <summary>
        /// A free text description.
        /// </summary>
        public String                       FreeText       { get; } = FreeText;

        /// <summary>
        /// Optional conformity certificates.
        /// </summary>
        public IReadOnlyList<Conformity>    Conformity     { get; } = Conformity?. ToArray() ?? [];

        /// <summary>
        /// Optional calibration certificates.
        /// </summary>
        public IReadOnlyList<Calibration>   Calibration    { get; } = Calibration?.ToArray() ?? [];

        /// <summary>
        /// An optional URL with more information.
        /// </summary>
        public String?                      URL            { get; } = URL;

        #endregion


        #region (static) TryParse(JSON, out LegalCompliance)

        /// <summary>
        /// Try to parse the given JSON as legal compliance information.
        /// </summary>
        /// <param name="JSON">A JSON representation of legal compliance information.</param>
        /// <param name="LegalCompliance">The parsed legal compliance information.</param>
        public static Boolean TryParse(JObject JSON, out LegalCompliance? LegalCompliance)
        {

            var conformity  = new List<Conformity>();
            var calibration = new List<Calibration>();

            if (JSON["conformity"]  is JArray conformityArray)
                foreach (var conformityJSON in conformityArray.OfType<JObject>())
                    if (chargy.Conformity. TryParse(conformityJSON,  out var singleConformity))
                        conformity. Add(singleConformity!);

            if (JSON["calibration"] is JArray calibrationArray)
                foreach (var calibrationJSON in calibrationArray.OfType<JObject>())
                    if (chargy.Calibration.TryParse(calibrationJSON, out var singleCalibration))
                        calibration.Add(singleCalibration!);

            LegalCompliance = new LegalCompliance(
                                  JSON["freeText"]?.Value<String>() ?? "",
                                  conformity,
                                  calibration,
                                  JSON["url"]?.     Value<String>()
                              );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this legal compliance information.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            if (Conformity. Count > 0)
                json.Add(new JProperty("conformity",   new JArray(Conformity. Select(conformity  => conformity. ToJSON()))));

            if (Calibration.Count > 0)
                json.Add(new JProperty("calibration",  new JArray(Calibration.Select(calibration => calibration.ToJSON()))));

            if (URL is not null)
                json.Add(new JProperty("url",          URL));

            json.Add(new JProperty("freeText",         FreeText));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this legal compliance information.
        /// </summary>
        public override String ToString()

            => $"{Conformity.Count} conformity, {Calibration.Count} calibration certificate(s)";

        #endregion


    }

}
