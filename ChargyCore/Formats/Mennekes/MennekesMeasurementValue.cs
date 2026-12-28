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

namespace cloud.charging.open.chargy.Formats.Mennekes
{

    /// <summary>
    /// One signed reading of a Mennekes EDL40 charging station.
    /// </summary>
    /// <param name="Timestamp">When the value was measured, as an ISO 8601 string.</param>
    /// <param name="Value">The measured value.</param>
    /// <param name="Reading">The reading as the XML document spelled it.</param>
    public class MennekesMeasurementValue(String               Timestamp,
                                          Decimal              Value,
                                          MennekesMeasurement  Reading)

        : MeasurementValue(Timestamp,
                           Value,
                           [ Reading.SignatureRS ],
                           StatusMeter:   Reading.MeterStatus.ToString(),
                           SecondsIndex:  Reading.SecondIndex,
                           PaginationId:  Reading.Pagination.  ToString(),
                           LogBookIndex:  Reading.EventCounter.ToString())

    {

        #region Properties

        /// <summary>
        /// The reading as the XML document spelled it.
        ///
        /// Kept whole rather than spread across the base class, because the signed
        /// block is rebuilt from it: a field that had been converted on the way in
        /// and back out on the way to the buffer is a field that can differ.
        /// </summary>
        public MennekesMeasurement  Reading    { get; } = Reading;

        #endregion

        #region (protected, override) AddFormatProperties(JSON)

        /// <summary>
        /// The signed fields of this reading, under the names ChargyCore.TS gives
        /// them, so that a record written out can be verified again.
        /// </summary>
        /// <param name="JSON">The JSON representation of this reading.</param>
        protected override void AddFormatProperties(JObject JSON)
        {

            JSON.Add(new JProperty("eventCounter",                Reading.EventCounter));
            JSON.Add(new JProperty("meterStatusNumber",           Reading.MeterStatus));
            JSON.Add(new JProperty("originalSignature",           Reading.Signature));

            if (Reading.TimestampCustomerIdent is not null)
                JSON.Add(new JProperty("timestampCustomerIdent",  Reading.TimestampCustomerIdent));

            base.AddFormatProperties(JSON);

        }

        #endregion

    }

}
