/*
 * Copyright (c) 2018-2027 GraphDefined GmbH <achim.friedland@graphdefined.com>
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

using cloud.charging.open.chargy.Crypto;

#endregion

namespace cloud.charging.open.chargy.Formats.PCDF
{

    /// <summary>
    /// Reports what the PCDF signature concluded about a charging session.
    ///
    /// Nothing is verified here. A PCDF signature covers the whole document, and it
    /// was checked when the document was read — so the single reading inside it
    /// already carries that verdict.
    ///
    /// Unlike the meter formats this one does not insist on two readings. A PCDF
    /// document reports the energy delivered during the session directly rather
    /// than as the difference between two meter states, so one reading is the whole
    /// answer.
    /// </summary>
    /// <param name="I18N">The dictionary used to describe what went wrong.</param>
    /// <param name="MeterLookup">Unused: a PCDF reading carries its verdict already.</param>
    public class PCDFCrypt01(I18NDictionary               I18N,
                             Func<String, EnergyMeter?>?  MeterLookup = null)

        : ACrypt("PCDF", I18N, MeterLookup)

    {

        #region VerifyChargingSession(ChargingSession)

        /// <summary>
        /// Work out what the signature says about a whole charging session.
        /// </summary>
        /// <param name="ChargingSession">A charging session.</param>
        public override SessionCryptoResult VerifyChargingSession(ChargingSession ChargingSession)
        {

            var sessionResult  = SessionVerificationResult.ValidSignature;
            var valueCount     = 0;

            foreach (var measurement in ChargingSession.Measurements)
                foreach (var measurementValue in measurement.Values)
                {

                    valueCount++;

                    var status = VerifyMeasurement(measurementValue).Status;

                    // The first reading that fails decides, and says how it failed.
                    if (status        != VerificationResult.ValidSignature &&
                        sessionResult == SessionVerificationResult.ValidSignature)
                        sessionResult = status switch {
                                            VerificationResult.InvalidMeasurement  => SessionVerificationResult.InvalidMeasurement,
                                            VerificationResult.Unvalidated         => SessionVerificationResult.Unvalidated,
                                            _                                      => SessionVerificationResult.InvalidSignature
                                        };

                }

            // No readings at all is a malformed document, not a failed signature.
            if (valueCount == 0)
                sessionResult = SessionVerificationResult.InvalidSessionFormat;

            return new SessionCryptoResult(
                       sessionResult,
                       Certainty: 0.9
                   );

        }

        #endregion

        #region VerifyMeasurement    (MeasurementValue)

        /// <summary>
        /// Report what the PCDF signature concluded about the reading.
        /// </summary>
        /// <param name="MeasurementValue">A signed energy meter reading.</param>
        public override CryptoResult VerifyMeasurement(MeasurementValue MeasurementValue)
        {

            var result = MeasurementValue is PCDFMeasurementValue pcdfMeasurementValue
                             ? Remember(new CryptoResult(pcdfMeasurementValue.Document.ValidationStatus), pcdfMeasurementValue.Document)
                             : VerifyAgainstOriginalDocument(MeasurementValue);

            MeasurementValue.Result = result;

            return result;

        }

        #endregion

        #region (private) Remember(Result, Document)

        /// <summary>
        /// Keep the key and the signed bytes of a valid reading for a later
        /// long-term replay. Only this live result carries them.
        /// </summary>
        private static CryptoResult Remember(CryptoResult Result, PCDFDocument Document)
        {

            if (Result.Status == VerificationResult.ValidSignature)
                Audit.ReplayFacts.RememberSignature(Result, "PCDF", "ECDSA-secp256r1-SHA256", Document.PublicKeyHEX,
                                                    System.Text.Encoding.UTF8.GetBytes(Document.SignedPayload), new(Document.HardwareSerial, null));

            return Result;

        }

        #endregion

        #region (private) VerifyAgainstOriginalDocument(MeasurementValue)

        /// <summary>
        /// Verify a reading of a record read as JSON from the original document it
        /// carries, the same way the import does, and check that the reading shown
        /// is the one that document signs (ChargyCore.TS 0.22.2). Nothing the record
        /// states about a verification is taken over: the document's former status,
        /// hash and parsed fields are replaced by those found now.
        /// </summary>
        /// <param name="MeasurementValue">A reading read from JSON.</param>
        private CryptoResult VerifyAgainstOriginalDocument(MeasurementValue MeasurementValue)
        {

            if (MeasurementValue.FormatProperties?["pcdfDocument"] is not JObject stored)
                return new CryptoResult(VerificationResult.InvalidMeasurement);

            if (stored["raw"] is not JValue { Type: JTokenType.String } rawJSON ||
                rawJSON.Value<String>() is not String raw ||
                raw.Length == 0)
            {
                // Nothing was verified, whatever the record states about its document.
                stored["validationStatus"] = VerificationResult.Unvalidated.AsText();
                return new CryptoResult(VerificationResult.Unvalidated);
            }

            PCDFDocument document;

            try
            {
                document = PCDFDocument.Read(raw);
            }
            catch (Exception exception) when (exception is PCDFParseException or PCDFValidationException or FormatException)
            {
                stored["validationStatus"] = VerificationResult.InvalidSignature.AsText();
                return new CryptoResult(VerificationResult.InvalidSignature);
            }

            MeasurementValue.SetFormatProperty("pcdfDocument", document.ToJSON());

            var measurement  = MeasurementValue.Measurement;
            var meterKeys    = measurement is not null
                                   ? GetEnergyMeter(measurement.EnergyMeterId)?.PublicKeys ?? []
                                   : [];

            var shown        = measurement?.Shown;

            var sameReading  = shown is not null                                                     &&
                               SignedReadings.TextOf   (shown["obis"]) == PCDFDocument.Prefix        &&
                               SignedReadings.TextOf   (shown["unit"]) == document.ReadingUnit       &&
                               SignedReadings.IsBoolean(shown["alreadyScaled"], true)                &&
                              (SignedReadings.IsAbsent (shown["scale"]) ||
                               SignedReadings.IsInteger(shown["scale"], PCDFDocument.Scale))         &&
                              !SignedReadings.StatesPhenomena(shown)                                 &&
                               SignedReadings.IsSignedMeter(shown, measurement!.ChargingSession?.Shown ?? [], document.HardwareSerial) &&
                               MeasurementValue.Timestamp  == document.StopTime                      &&
                               MeasurementValue.StatusMeter == (document.StopPresent ? "G" : "E")    &&
                               MeasurementValue.Value      == document.ReadingValue                  &&
                               meterKeys.All(key => IsKey(key.Value, document.PublicKeyHEX));

            var result = new CryptoResult(
                             document.ValidationStatus == VerificationResult.ValidSignature && !sameReading
                                 ? VerificationResult.InvalidMeasurement
                                 : document.ValidationStatus
                         );

            return Remember(result, document);

            static Boolean IsKey(String PublicKeyHEX, String DocumentKeyHEX)
            {
                try
                {
                    return PCDFDocument.NormalizePublicKeyHEX(PublicKeyHEX) == DocumentKeyHEX;
                }
                catch
                {
                    return false;
                }
            }

        }

        #endregion


    }

}
