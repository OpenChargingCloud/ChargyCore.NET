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

namespace cloud.charging.open.chargy.Formats.PCDF
{

    /// <summary>
    /// A measurement produced by a Porsche DC meter.
    /// </summary>
    /// <param name="Timestamp">When the value was measured, as an ISO 8601 string.</param>
    /// <param name="Value">The measured value.</param>
    /// <param name="Document">The document this reading was read out of.</param>
    /// <param name="StatusMeter">The status of the meter, "G" when the closing reading is there.</param>
    public class PCDFMeasurementValue(String        Timestamp,
                                      Decimal       Value,
                                      PCDFDocument  Document,
                                      String?       StatusMeter = null)

        : MeasurementValue(Timestamp,
                           Value,
                           [ Document.Signature ],
                           StatusMeter: StatusMeter)

    {

        /// <summary>
        /// The document this reading was read out of.
        /// </summary>
        public PCDFDocument Document { get; } = Document;


        #region (protected, override) AddFormatProperties(JSON)

        /// <summary>
        /// The document this reading was read out of, under the name ChargyCore.TS
        /// gives it, so that a record written out can be verified again from the
        /// original document.
        /// </summary>
        /// <param name="JSON">The JSON representation of this reading.</param>
        protected override void AddFormatProperties(JObject JSON)
        {

            JSON.Add(new JProperty("pcdfDocument", Document.ToJSON()));

            base.AddFormatProperties(JSON);

        }

        #endregion

    }

}
