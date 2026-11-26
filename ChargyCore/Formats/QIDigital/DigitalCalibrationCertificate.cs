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

namespace cloud.charging.open.chargy.Formats.QIDigital
{

    /// <summary>
    /// A Digital Calibration Certificate: an accredited laboratory's statement
    /// that a measuring instrument measures what it claims to.
    ///
    /// This is what stands behind an energy meter's signature. The signature proves
    /// the reading came from that meter; the certificate is why the meter's readings
    /// mean anything in the first place — and having it as data rather than as a PDF
    /// is what lets software follow the chain rather than a person.
    /// </summary>
    /// <param name="Id">The identification of the certificate.</param>
    /// <param name="AdministrativeData">Everything administrative about the calibration.</param>
    /// <param name="MeasurementResults">What was measured.</param>
    /// <param name="SchemaVersion">The version of the DCC schema.</param>
    /// <param name="Context">An optional JSON-LD context.</param>
    /// <param name="Comments">Optional comments.</param>
    /// <param name="Document">An optional binary copy of the certificate.</param>
    /// <param name="Signatures">Optional digital signatures over the certificate.</param>
    public class DigitalCalibrationCertificate(String                            Id,
                                               AdministrativeData?               AdministrativeData  = null,
                                               IEnumerable<MeasurementResult>?   MeasurementResults  = null,
                                               String?                           SchemaVersion       = null,
                                               IEnumerable<String>?              Context             = null,
                                               IEnumerable<String>?              Comments            = null,
                                               ByteData?                         Document            = null,
                                               IEnumerable<SignatureRS>?         Signatures          = null) : IDCCElement
    {

        #region Properties

        /// <summary>
        /// The identification of the certificate.
        /// </summary>
        public String                             Id                    { get; } = Id;

        /// <summary>
        /// An optional JSON-LD context.
        /// </summary>
        public IReadOnlyList<String>              JSONLDContext         { get; } = Context?.           ToArray() ?? [];

        /// <summary>
        /// Everything administrative about the calibration.
        /// </summary>
        public AdministrativeData?                AdministrativeData    { get; } = AdministrativeData;

        /// <summary>
        /// What was measured.
        /// </summary>
        public IReadOnlyList<MeasurementResult>   MeasurementResults    { get; } = MeasurementResults?.ToArray() ?? [];

        /// <summary>
        /// The version of the DCC schema.
        /// </summary>
        public String?                            SchemaVersion         { get; } = SchemaVersion;

        /// <summary>
        /// Optional comments.
        /// </summary>
        public IReadOnlyList<String>              Comments              { get; } = Comments?.          ToArray() ?? [];

        /// <summary>
        /// An optional binary copy of the certificate.
        /// </summary>
        public ByteData?                          Document              { get; } = Document;

        /// <summary>
        /// Optional digital signatures over the certificate.
        /// </summary>
        public IReadOnlyList<SignatureRS>         Signatures            { get; } = Signatures?.        ToArray() ?? [];

        #endregion

        #region (static) TryParse(JSON, out Certificate)

        /// <summary>
        /// Try to parse the given JSON as a Digital Calibration Certificate.
        /// </summary>
        /// <param name="JSON">A JSON representation of a certificate.</param>
        /// <param name="Certificate">The parsed certificate.</param>
        public static Boolean TryParse(JObject JSON, out DigitalCalibrationCertificate? Certificate)
        {

            Certificate = null;

            var id = DCC.Text(JSON, "@id");

            if (id is null || id.Length == 0)
                return false;

            Certificate = new DigitalCalibrationCertificate(
                              id,
                              DCC.Object(JSON, "administrativeData") is JObject administrativeData
                                  ? QIDigital.AdministrativeData.Parse(administrativeData)
                                  : null,
                              DCC.Array (JSON, "measurementResults", MeasurementResult.Parse),
                              DCC.Text  (JSON, "schemaVersion"),
                              PublicKey.ParseContext(JSON["@context"]),
                              DCC.Texts (JSON, "comments"),
                              DCC.Object(JSON, "document") is JObject document
                                  ? ByteData.Parse(document)
                                  : null,
                              QIDigitalSignatures.Parse(JSON)
                          );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this certificate.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(new JProperty("@id", Id));

            if (JSONLDContext.Count == 1)
                json.Add(new JProperty("@context", JSONLDContext[0]));

            else if (JSONLDContext.Count > 1)
                json.Add(new JProperty("@context", new JArray(JSONLDContext)));

            DCC.AddIfSet(json, "administrativeData",  AdministrativeData);
            DCC.AddIfSet(json, "measurementResults",  MeasurementResults);
            DCC.AddIfSet(json, "schemaVersion",       SchemaVersion);
            DCC.AddIfSet(json, "comments",            Comments);
            DCC.AddIfSet(json, "document",            Document);

            QIDigitalSignatures.AddTo(json, Signatures);

            return json;

        }

        #endregion

        /// <summary>
        /// Return a text representation of this certificate.
        /// </summary>
        public override String ToString()
            => Id;

    }

}
