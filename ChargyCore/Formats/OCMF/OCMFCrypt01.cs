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

using System.Globalization;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using org.GraphDefined.Vanaheimr.Illias;

using cloud.charging.open.chargy.Crypto;

#endregion

namespace cloud.charging.open.chargy.Formats.OCMF
{

    /// <summary>
    /// Reports what the OCMF signatures concluded about a charging session.
    ///
    /// Unlike the binary formats, nothing is verified here. An OCMF signature
    /// covers a whole document rather than a single reading, so it was already
    /// checked when the document was read — and every reading inside it inherits
    /// that one verdict. This walks the readings and works out what the session
    /// as a whole can be said to be.
    /// </summary>
    /// <param name="I18N">The dictionary used to describe what went wrong.</param>
    /// <param name="MeterLookup">Unused: an OCMF reading carries its verdict already.</param>
    public class OCMFCrypt01(I18NDictionary               I18N,
                             Func<String, EnergyMeter?>?  MeterLookup = null)

        : ACrypt("OCMF", I18N, MeterLookup)

    {

        #region VerifyChargingSession(ChargingSession)

        /// <summary>
        /// Work out what the signatures say about a whole charging session.
        ///
        /// A session needs at least two readings: one reading proves a meter
        /// stood at some value at some moment, which says nothing about how much
        /// energy was delivered. A single reading of a further register is accepted
        /// when its signed document also states the begin and the end of the
        /// transaction (<see cref="OCMFSeries.Supplementary"/>). And the session is only as good as its worst
        /// reading — the first reading that is not a valid signature decides,
        /// because a session where half the evidence holds is not half-verified.
        /// The same holds across measurements: the first one that fails decides
        /// for the whole session, and a later good one cannot hide it.
        /// </summary>
        /// <param name="ChargingSession">A charging session.</param>
        public override SessionCryptoResult VerifyChargingSession(ChargingSession ChargingSession)
        {

            SessionVerificationResult? sessionResult = null;

            var supplementary = OCMFSeries.Supplementary(ChargingSession.Measurements);

            foreach (var measurement in ChargingSession.Measurements)
            {

                if (measurement.Values.Count <= 1 && !supplementary.Contains(measurement))
                {
                    sessionResult = CombineSessionStatus(sessionResult, SessionVerificationResult.AtLeastTwoMeasurementsRequired);
                    continue;
                }

                foreach (var measurementValue in measurement.Values)
                    VerifyMeasurement(measurementValue);

                var measurementStatus = SessionVerificationResult.Unvalidated;

                foreach (var measurementValue in measurement.Values)
                {

                    measurementStatus = measurementValue.Result?.Status switch {

                                        VerificationResult.EnergyMeterNotFound       => SessionVerificationResult.EnergyMeterNotFound,
                                        VerificationResult.UnknownSignatureFormat    => SessionVerificationResult.UnknownSignatureFormat,
                                        VerificationResult.PublicKeyNotFound         => SessionVerificationResult.PublicKeyNotFound,
                                        VerificationResult.UnknownPublicKeyFormat    => SessionVerificationResult.UnknownPublicKeyFormat,
                                        VerificationResult.InvalidPublicKey          => SessionVerificationResult.InvalidPublicKey,
                                        VerificationResult.InvalidSignature          => SessionVerificationResult.InvalidSignature,
                                        // A signature that verifies, but not for the reading shown.
                                        VerificationResult.InvalidMeasurement        => SessionVerificationResult.InvalidMeasurement,
                                        VerificationResult.ValidSignature            => SessionVerificationResult.ValidSignature,

                                        _                                            => measurementStatus

                                    };

                    if (measurementStatus != SessionVerificationResult.ValidSignature)
                        break;

                }

                // The document read again decides, not the copy a CTR JSON file states.
                if (measurementStatus == SessionVerificationResult.ValidSignature &&
                    measurement.Values.Count == 1 &&
                    !OCMFSeries.Supplementary(ChargingSession.Measurements).Contains(measurement))
                {
                    measurementStatus = SessionVerificationResult.AtLeastTwoMeasurementsRequired;
                }

                sessionResult = CombineSessionStatus(sessionResult, measurementStatus);

            }

            return new SessionCryptoResult(
                       sessionResult ?? SessionVerificationResult.Unvalidated,
                       Certainty: 0.5
                   );

        }

        #endregion

        #region VerifyMeasurement    (MeasurementValue)

        /// <summary>
        /// The verdict on a single OCMF reading.
        ///
        /// A reading the OCMF parser read in this run carries the result of the
        /// signature check it made on the way. A reading of a record read as JSON
        /// never does — the results a file states are not read — and is verified
        /// again from the original OCMF document it carries, as ChargyCore.TS
        /// 0.22.2 does. Without one nothing was verified, and no result is shown.
        /// </summary>
        /// <param name="MeasurementValue">A signed energy meter reading.</param>
        public override CryptoResult VerifyMeasurement(MeasurementValue MeasurementValue)
        {

            if (MeasurementValue.Result is not null)
                return MeasurementValue.Result;

            var result = VerifyAgainstOriginalDocument(MeasurementValue);

            if (result.Status != VerificationResult.Unvalidated)
                MeasurementValue.Result = result;

            return result;

        }

        #endregion

        #region (private) VerifyAgainstOriginalDocument(MeasurementValue)

        /// <summary>
        /// One OCMF document can sign several readings; it is read again once.
        /// </summary>
        private readonly Dictionary<String, Object> rereadDocuments = new (StringComparer.Ordinal);

        /// <summary>
        /// Verify a reading of a record read as JSON from the original OCMF
        /// document it carries, the same way the import does, and check that the
        /// reading shown is one that document signs. The document's former status,
        /// key and signature fields are replaced by those of the document read again.
        /// </summary>
        /// <param name="MeasurementValue">A reading read from JSON.</param>
        private CryptoResult VerifyAgainstOriginalDocument(MeasurementValue MeasurementValue)
        {

            if (MeasurementValue.FormatProperties?["ocmfDocument"] is not JObject stored    ||
                Text(stored, "raw")       is not String raw       || raw.Length == 0        ||
                (Text(stored, "publicKey") ?? (stored["publicKey"] is JObject key ? Text(key, "value") : null)) is not String publicKey)
            {
                return new CryptoResult(VerificationResult.Unvalidated);
            }

            var publicKeyEncoding  = Text(stored, "publicKeyEncoding");
            var cacheKey           = new JArray(raw, publicKey, publicKeyEncoding ?? "").ToString(Formatting.None);

            if (!rereadDocuments.TryGetValue(cacheKey, out var reread))
            {
                reread = new OCMFFormat(I18N).TryParse([ raw ], publicKey, publicKeyEncoding, null);
                rereadDocuments.Add(cacheKey, reread);
            }

            if (reread is not ChargeTransparencyRecord record)
                return new CryptoResult(VerificationResult.InvalidSignature);

            var measurement  = MeasurementValue.Measurement;
            var shown        = MeasurementValue.ToJSON();
            var candidates   = record.ChargingSessions.SelectMany(session => session.Measurements).ToArray();

            foreach (var signedMeasurement in candidates)
            {

                if (measurement              is null                   ||
                    measurement.OBIS         != signedMeasurement.OBIS ||
                    measurement.Unit         != signedMeasurement.Unit ||
                    measurement.CurrentType  != signedMeasurement.CurrentType)
                    continue;

                foreach (var signed in signedMeasurement.Values.OfType<OCMFMeasurementValue>())
                {
                    if (SameSignedReading(shown, signed.ToJSON()))
                    {
                        // Show the document as it was read and verified now.
                        MeasurementValue.ReverifiedOCMF = signed;
                        MeasurementValue.SetFormatProperty("ocmfDocument", signed.Document.ToJSON());
                        return new CryptoResult(signed.Result?.Status ?? VerificationResult.Unvalidated);
                    }
                }

            }

            var documentStatus = candidates.SelectMany(signedMeasurement => signedMeasurement.Values).
                                            OfType<OCMFMeasurementValue>().
                                            FirstOrDefault(signed => signed.Document.Raw == raw)?.Result?.Status;

            // A document that verifies, but does not sign the reading shown.
            return new CryptoResult(
                       documentStatus is null or VerificationResult.ValidSignature
                           ? VerificationResult.InvalidMeasurement
                           : documentStatus.Value
                   );

        }

        #endregion

        #region (private, static) SameSignedReading(Shown, Signed)

        // CTR JSON uses the historical TypeScript labels, including "syncronized".
        private static bool SameClock(JObject shown, JObject signed)
            => Same(shown,signed,"timeSync") ||
               (Text(signed,"timeSync"),Text(shown,"timeSync")) is
                   ("S","syncronized") or ("I","informative") or ("U","unknown") or ("R","relative");

        /// <summary>
        /// Whether a reading shown is the reading an OCMF document signs: every
        /// field taken from the signed payload must be the same.
        /// </summary>
        /// <param name="Shown">The JSON representation of the reading shown.</param>
        /// <param name="Signed">The JSON representation of a reading the document signs.</param>
        private static Boolean SameSignedReading(JObject Shown, JObject Signed)

            => Same       (Shown, Signed, "timestamp")       &&
               SameClock  (Shown, Signed)        &&
               Same       (Shown, Signed, "transaction")     &&
               Same       (Shown, Signed, "transactionType") &&
               SameNumber (Shown, Signed, "pagination")      &&
               SameNumber (Shown, Signed, "errorIndex")      &&
               Same       (Shown, Signed, "errorFlags")      &&
               Same       (Shown, Signed, "status")          &&
               SameNumber (Shown, Signed, "value")           &&
               SameNumber (Shown, Signed, "cumulatedLoss");

        private static Boolean Same(JObject Left, JObject Right, String Name)
        {

            var left   = Left [Name];
            var right  = Right[Name];

            if (IsAbsent(left) || IsAbsent(right))
                return IsAbsent(left) && IsAbsent(right);

            return JToken.DeepEquals(left, right);

        }

        private static Boolean SameNumber(JObject Left, JObject Right, String Name)
        {

            var left   = Left [Name];
            var right  = Right[Name];

            if (IsAbsent(left) || IsAbsent(right))
                return IsAbsent(left) && IsAbsent(right);

            return NumberOf(left!)  is Decimal leftValue &&
                   NumberOf(right!) is Decimal rightValue &&
                   leftValue == rightValue;

        }

        private static Boolean IsAbsent(JToken? JSON)

            => JSON is null || JSON.Type == JTokenType.Null;

        private static Decimal? NumberOf(JToken JSON)

            => JSON.Type switch {
                   JTokenType.Integer or JTokenType.Float
                       => JSON.AsDecimal(),
                   JTokenType.String when Decimal.TryParse(JSON.Value<String>(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                       => value,
                   _   => null
               };

        private static String? Text(JObject JSON, String Name)

            => JSON[Name] is JValue { Type: JTokenType.String } value
                   ? value.Value<String>()
                   : null;

        #endregion


    }

}
