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

using cloud.charging.open.chargy.Formats.EDL40;
using cloud.charging.open.chargy.Formats.OCMF;
using cloud.charging.open.chargy.Formats.PCDF;

#endregion

namespace cloud.charging.open.chargy.EV
{

    /// <summary>
    /// The JSON view of a charging session the CTR-EV verification works on.
    /// </summary>
    public static class EVSessionView
    {

        #region FromChargingSession(ChargingSession)

        /// <summary>
        /// The JSON view of a charging session for the CTR-EV verification: a
        /// copy of the JSON it was read from, or, for a session a data format
        /// produced, its JSON representation whose readings also carry their
        /// original documents (ocmfDocument { raw, rawPayload, payload },
        /// edl40Document { raw, signedData, serverId, pagination },
        /// pcdfDocument { raw, signedPayload }), the OCMF transaction and
        /// pagination, as upstream keeps them on its readings.
        /// </summary>
        /// <param name="ChargingSession">A charging session.</param>
        public static JObject FromChargingSession(ChargingSession ChargingSession)
        {

            if (ChargingSession.SourceJSON is JObject source)
                return (JObject) source.DeepClone();

            var json = ChargingSession.ToJSON();

            if (ChargingSession.Measurements.Count > 0)
                json["measurements"] = new JArray(ChargingSession.Measurements.Select(measurement => {

                    var measurementJSON = measurement.ToJSON();

                    if (measurementJSON["values"] is JArray values)
                        for (var index = 0; index < values.Count && index < measurement.Values.Count; index++)
                            if (values[index] is JObject valueJSON)
                                AddOriginal(valueJSON, measurement.Values[index]);

                    return measurementJSON;

                }));

            return json;

        }

        #endregion

        #region (private) AddOriginal(JSON, Value)

        private static void AddOriginal(JObject JSON, MeasurementValue Value)
        {

            switch (Value)
            {

                case OCMFMeasurementValue ocmf:
                    JSON["ocmfDocument"] = new JObject(
                                               new JProperty("raw",         ocmf.Document.Raw),
                                               new JProperty("rawPayload",  ocmf.Document.RawPayload),
                                               new JProperty("payload",     ocmf.Document.Payload.DeepClone())
                                           );
                    if (ocmf.Transaction is not null)
                        JSON["transaction"] = ocmf.Transaction;
                    JSON["pagination"] = ocmf.Pagination;
                    break;

                case EDL40MeasurementValue edl40:
                    JSON["edl40Document"] = new JObject(
                                                new JProperty("raw",         edl40.Document.Raw),
                                                new JProperty("signedData",  edl40.Document.SignedData),
                                                new JProperty("serverId",    edl40.Document.ServerId),
                                                new JProperty("pagination",  edl40.Document.Pagination)
                                            );
                    break;

                case PCDFMeasurementValue pcdf:
                    JSON["pcdfDocument"] = new JObject(
                                               new JProperty("raw",            pcdf.Document.Raw),
                                               new JProperty("signedPayload",  pcdf.Document.SignedPayload)
                                           );
                    break;

            }

        }

        #endregion

    }

}
