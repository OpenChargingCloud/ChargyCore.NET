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

using cloud.charging.open.chargy.Crypto;

#endregion

namespace cloud.charging.open.chargy.Formats.EDL40
{

    /// <summary>
    /// Reports what the EDL40 and ISA signatures concluded about a charging
    /// session.
    ///
    /// Nothing is verified here. An SML signature covers a whole document, and it
    /// was checked when the document was read — so every reading inside it already
    /// carries that one verdict, and re-deriving it would only create a second
    /// opportunity to get it wrong.
    ///
    /// Unlike the other formats this one does not insist on two readings: an ISA
    /// document carries a start and a stop reading in a single signed block, so
    /// one document can already be a complete charging session.
    /// </summary>
    /// <param name="I18N">The dictionary used to describe what went wrong.</param>
    /// <param name="MeterLookup">Unused: an EDL40 reading carries its verdict already.</param>
    public class EDL40Crypt01(I18NDictionary               I18N,
                              Func<String, EnergyMeter?>?  MeterLookup = null)

        : ACrypt("EDL40/ISA-EDL40", I18N, MeterLookup)

    {

        #region VerifyChargingSession(ChargingSession)

        /// <summary>
        /// Work out what the signatures say about a whole charging session.
        /// </summary>
        /// <param name="ChargingSession">A charging session.</param>
        public override SessionCryptoResult VerifyChargingSession(ChargingSession ChargingSession)
        {

            var sessionResult  = SessionVerificationResult.ValidSignature;
            var valueCount     = 0;

            foreach (var measurement in ChargingSession.Measurements)
            {

                foreach (var measurementValue in measurement.Values)
                {

                    valueCount++;

                    if (VerifyMeasurement(measurementValue).Status != VerificationResult.ValidSignature)
                        sessionResult = SessionVerificationResult.InvalidSignature;

                }

                // A measurement is valid when every one of its readings is, and a
                // measurement without readings is not valid by default.
                measurement.VerificationResult = new CryptoResult(
                                                     measurement.Values.Count > 0 &&
                                                     measurement.Values.All(value => value.Result?.Status == VerificationResult.ValidSignature)
                                                         ? VerificationResult.ValidSignature
                                                         : VerificationResult.InvalidSignature
                                                 );

            }

            // No readings at all is not an invalid signature — there is nothing to
            // have a signature over, and saying otherwise would blame the meter for
            // a malformed file.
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
        /// Report what the SML signature concluded about a single reading.
        /// </summary>
        /// <param name="MeasurementValue">A signed energy meter reading.</param>
        public override CryptoResult VerifyMeasurement(MeasurementValue MeasurementValue)
        {

            if (MeasurementValue is EDL40MeasurementValue edl40MeasurementValue)
            {

                var result = Remember(new CryptoResult(edl40MeasurementValue.Document.ValidationStatus), edl40MeasurementValue.Document);

                MeasurementValue.Result = result;

                return result;

            }

            // A reading of a record read as JSON: verified again from the original
            // signed data it carries, never from a status the record states.
            var reverified = VerifyAgainstSignedData(MeasurementValue);

            MeasurementValue.Result = reverified;

            return reverified;

        }

        #endregion

        #region (private) VerifyAgainstSignedData(MeasurementValue)

        /// <summary>
        /// Keep the key and the signed bytes of a valid reading for a later long-term replay.
        /// </summary>
        /// <param name="Result">The result of verifying the document.</param>
        /// <param name="Document">The verified EDL40 document.</param>
        private static CryptoResult Remember(CryptoResult Result, EDL40Document Document)
        {

            // Keep the key and the signed bytes of a valid reading for a later
            // long-term replay. Only this live result carries them.
            if (Result.Status == VerificationResult.ValidSignature)
                Audit.ReplayFacts.RememberSignature(Result, Document.Variant.ToString(), Audit.ReplayFacts.ECDSAProfile(Document.Curve.ToString()),
                                                    "04" + ChargyLib.CleanHex(Document.PublicKey), Convert.FromHexString(Document.SignedData),
                                                    new(Document.ServerId, null));

            return Result;

        }

        /// <summary>
        /// Verify a reading of a record read as JSON from the signed data it was
        /// read from, the same way the import does, and check that the reading
        /// shown is one the document signs (ChargyCore.TS 0.22.2). The document's
        /// former status, hash and signature fields are replaced by those found now.
        /// </summary>
        /// <param name="MeasurementValue">A reading read from JSON.</param>
        private static CryptoResult VerifyAgainstSignedData(MeasurementValue MeasurementValue)
        {

            var stored = MeasurementValue.FormatProperties?["edl40Document"] as JObject;

            if (stored is null                                                                                  ||
                stored["raw"]       is not JValue { Type: JTokenType.String } rawJSON                           ||
                stored["publicKey"] is not JValue { Type: JTokenType.String } publicKeyJSON                     ||
                rawJSON.      Value<String>() is not String raw       || raw.      Length == 0                  ||
                publicKeyJSON.Value<String>() is not String publicKey)
            {

                // Nothing was verified, whatever the record states about its document.
                if (stored is not null)
                    stored["validationStatus"] = VerificationResult.Unvalidated.AsText();

                return new CryptoResult(VerificationResult.Unvalidated);

            }

            AEDL40SignatureData  signatureData;
            EDL40Document        document;

            try
            {
                signatureData  = AEDL40SignatureData.Parse(raw);
                document       = EDL40Document.Verify(signatureData, publicKey, raw);
            }
            catch (Exception)
            {
                stored["validationStatus"] = VerificationResult.InvalidSignature.AsText();
                return new CryptoResult(VerificationResult.InvalidSignature);
            }

            MeasurementValue.SetFormatProperty("edl40Document", document.ToJSON());

            if (document.ValidationStatus != VerificationResult.ValidSignature)
                return new CryptoResult(document.ValidationStatus);

            var measurement      = MeasurementValue.Measurement;

            // A record read as JSON may lack the measurement's meter or key, or state another.
            var shown            = measurement?.Shown;
            var shownServer      = shown?["serverId"];
            var shownKey         = shown?["publicKey"];

            var sameMeasurement  = shown is not null                                                                      &&
                                   SignedReadings.TextOf   (shown["obis"]) == EDL40Format.OBIS                            &&
                                   SignedReadings.TextOf   (shown["unit"]) == "kWh"                                       &&
                                   SignedReadings.IsBoolean(shown["alreadyScaled"], true)                                 &&

                                   // The value is given in kWh; these state the signed scale.
                                  (SignedReadings.IsAbsent (shown["unitEncoded"]) ||
                                   SignedReadings.IsInteger(shown["unitEncoded"], 30))                                    &&
                                  (SignedReadings.IsAbsent (shown["scale"]) ||
                                   SignedReadings.IsInteger(shown["scale"], EDL40Format.Scale))                           &&
                                  !SignedReadings.StatesPhenomena(shown)                                                  &&

                                   SignedReadings.IsSignedMeter(shown, measurement!.ChargingSession?.Shown ?? [], document.ServerId) &&
                                  (shownServer is null ||
                                   SignedReadings.TextOf(shownServer) == document.ServerId)                               &&
                                  (shownKey    is null ||
                                   SignedReadings.TextOf(shownKey) is String shownKeyText &&
                                   SignedReadings.WithoutWhitespace(shownKeyText) == SignedReadings.WithoutWhitespace(document.PublicKey));

            var signedReading    = EDL40Format.ToMeasurementValues([ signatureData ], [ document ]).
                                       Any(signed => signed.Timestamp    == MeasurementValue.Timestamp   &&
                                                     signed.StatusMeter  == MeasurementValue.StatusMeter &&
                                                     signed.PaginationId == MeasurementValue.PaginationId &&
                                                     signed.Value        == MeasurementValue.Value);

            var result = new CryptoResult(
                             sameMeasurement && signedReading
                                 ? VerificationResult.ValidSignature
                                 : VerificationResult.InvalidMeasurement
                         );

            return Remember(result, document);

        }

        #endregion


    }

}
