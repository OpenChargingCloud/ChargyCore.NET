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
    /// A calibration certificate: the proof that an energy meter was verified and
    /// until when that verification is valid.
    /// </summary>
    /// <param name="CertificateId">The identification of the certificate.</param>
    /// <param name="NotBefore">The start of the validity period.</param>
    /// <param name="NotAfter">The end of the validity period.</param>
    /// <param name="FreeText">A free text description.</param>
    /// <param name="URL">An optional URL of the certificate.</param>
    public class Calibration(String   CertificateId,
                             String   NotBefore,
                             String   NotAfter,
                             String   FreeText,
                             String?  URL = null)
    {

        #region Properties

        /// <summary>
        /// The identification of the certificate.
        /// </summary>
        public String   CertificateId    { get; } = CertificateId;

        /// <summary>
        /// The start of the validity period.
        /// </summary>
        public String   NotBefore        { get; } = NotBefore;

        /// <summary>
        /// The end of the validity period.
        /// </summary>
        public String   NotAfter         { get; } = NotAfter;

        /// <summary>
        /// A free text description.
        /// </summary>
        public String   FreeText         { get; } = FreeText;

        /// <summary>
        /// An optional URL of the certificate.
        /// </summary>
        public String?  URL              { get; } = URL;

        #endregion


        #region (static) TryParse(JSON, out Calibration)

        /// <summary>
        /// Try to parse the given JSON as a calibration certificate.
        /// </summary>
        /// <param name="JSON">A JSON representation of a calibration certificate.</param>
        /// <param name="Calibration">The parsed calibration certificate.</param>
        public static Boolean TryParse(JObject JSON, out Calibration? Calibration)
        {

            Calibration = null;

            var certificateId = JSON["certificateId"]?.Value<String>();

            if (certificateId is null)
                return false;

            Calibration = new Calibration(
                              certificateId,
                              JSON["notBefore"]?.Value<String>() ?? "",
                              JSON["notAfter"]?. Value<String>() ?? "",
                              JSON["freeText"]?. Value<String>() ?? "",
                              JSON["url"]?.      Value<String>()
                          );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this calibration certificate.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(
                           new JProperty("certificateId", CertificateId)
                       );

            if (URL is not null)
                json.Add(new JProperty("url",        URL));

            json.Add(new JProperty("notBefore",      NotBefore));
            json.Add(new JProperty("notAfter",       NotAfter));
            json.Add(new JProperty("freeText",       FreeText));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this calibration certificate.
        /// </summary>
        public override String ToString()

            => CertificateId;

        #endregion


    }

}
