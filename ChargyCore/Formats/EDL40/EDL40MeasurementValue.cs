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

namespace cloud.charging.open.chargy.Formats.EDL40
{

    /// <summary>
    /// One reading of an EDL40 or ISA energy meter, together with the document it
    /// was read out of.
    ///
    /// An ISA document carries two readings — a start and a stop — so two of these
    /// can share one document, and they then share its verdict: the signature
    /// covers the pair, and neither half of it can be true on its own.
    /// </summary>
    /// <param name="Timestamp">When the value was measured, as an ISO 8601 string.</param>
    /// <param name="Value">The measured value, in kWh.</param>
    /// <param name="Document">The document this reading was read out of.</param>
    /// <param name="Signatures">The signatures over this measurement value.</param>
    /// <param name="StatusMeter">The status word of the energy meter.</param>
    /// <param name="PaginationId">The pagination counter of the energy meter.</param>
    public class EDL40MeasurementValue(String                   Timestamp,
                                       Decimal                  Value,
                                       EDL40Document            Document,
                                       IEnumerable<Signature>?  Signatures    = null,
                                       String?                  StatusMeter   = null,
                                       String?                  PaginationId  = null)

        : MeasurementValue(Timestamp,
                           Value,
                           Signatures,
                           StatusMeter:   StatusMeter,
                           PaginationId:  PaginationId)

    {

        #region Properties

        /// <summary>
        /// The document this reading was read out of.
        /// </summary>
        public EDL40Document Document { get; } = Document;

        #endregion


        #region (override) ToJSON()

        /// <summary>
        /// Return a JSON representation of this reading. Its pagination counter is a
        /// number, as ChargyCore.TS writes and compares it.
        /// </summary>
        public override JObject ToJSON()
        {

            var json = base.ToJSON();

            if (UInt32.TryParse(PaginationId, out var paginationId))
                json["paginationId"] = paginationId;

            return json;

        }

        #endregion

        #region (protected, override) AddFormatProperties(JSON)

        /// <summary>
        /// The document this reading was read out of, under the name ChargyCore.TS
        /// gives it, so that a record written out can be verified again from the
        /// original signed data.
        /// </summary>
        /// <param name="JSON">The JSON representation of this reading.</param>
        protected override void AddFormatProperties(JObject JSON)
        {

            JSON.Add(new JProperty("edl40Document", Document.ToJSON()));

            base.AddFormatProperties(JSON);

        }

        #endregion

    }

}
