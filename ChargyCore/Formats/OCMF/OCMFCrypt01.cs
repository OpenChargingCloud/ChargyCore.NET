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

using System.Globalization;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using Org.BouncyCastle.Asn1.X509;
using Org.BouncyCastle.Asn1.X9;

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

                    // A reading without a result was not verified. It must not take over
                    // the result of the reading before.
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

                                        _                                            => SessionVerificationResult.Unvalidated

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

            var stored = MeasurementValue.FormatProperties?["ocmfDocument"] as JObject;

            if (stored is null                                                        ||
                Text(stored, "raw") is not String raw || raw.Length == 0              ||
                IsAbsent(stored["publicKey"]))
            {

                // Nothing was verified, whatever the record states about its document.
                if (stored is not null)
                    stored["validationStatus"] = VerificationResult.Unvalidated.AsText();

                return new CryptoResult(VerificationResult.Unvalidated);

            }

            var publicKeyEncoding  = Text(stored, "publicKeyEncoding");
            var publicKey          = Text(stored, "publicKey");

            // ChargyCore.TS writes the key together with its coordinates, and those
            // are what it verifies the signature with. The text beside them is what is
            // shown, so it must be the same key.
            if (stored["publicKey"] is JObject key)
            {

                var x           = Text(key, "x");
                var y           = Text(key, "y");
                var coordinates = x + y;

                if (coordinates.Length > 0 &&
                   (String.IsNullOrEmpty(x) || String.IsNullOrEmpty(y) || !IsPublicKeyOf(key["value"], coordinates)))
                {
                    stored["validationStatus"] = VerificationResult.InvalidPublicKey.AsText();
                    var invalidKey = new CryptoResult(VerificationResult.InvalidPublicKey);
                    AddVerificationError(invalidKey, "Verification_PublicKeyDecodingFailed");
                    return invalidKey;
                }

                publicKey = Text(key, "value");

                if (String.IsNullOrEmpty(publicKey) && coordinates.Length > 0)
                    (publicKey, publicKeyEncoding) = (SubjectPublicKeyInfoOf(Text(key, "algorithm"), coordinates), "hex");

            }

            // A key that is neither a text nor coordinates verifies nothing.
            if (publicKey is null)
            {
                stored["validationStatus"] = VerificationResult.InvalidSignature.AsText();
                return new CryptoResult(VerificationResult.InvalidSignature);
            }

            var cacheKey           = new JArray(raw, publicKey, publicKeyEncoding ?? "").ToString(Formatting.None);

            if (!rereadDocuments.TryGetValue(cacheKey, out var reread))
            {
                reread = new OCMFFormat(I18N).TryParse([ raw ], publicKey, publicKeyEncoding, null);
                rereadDocuments.Add(cacheKey, reread);
            }

            if (reread is not ChargeTransparencyRecord record)
            {
                stored["validationStatus"] = VerificationResult.InvalidSignature.AsText();
                return new CryptoResult(VerificationResult.InvalidSignature);
            }

            var measurement  = MeasurementValue.Measurement?.Shown;
            var shown        = MeasurementValue.Shown;
            var candidates   = record.ChargingSessions.SelectMany(session => session.Measurements).ToArray();

            // The value is given in the signed unit.
            var scaled       = measurement is not null &&
                               (!IsAbsent(measurement["scale"]) && !SignedReadings.IsInteger(measurement["scale"], 0) ||
                                SignedReadings.StatesPhenomena(measurement));

            foreach (var signedMeasurement in candidates)
            {

                if (measurement is null                                                        ||
                    !IsText(measurement["obis"],           signedMeasurement.OBIS)             ||
                    !IsText(measurement["unit"],           signedMeasurement.Unit)             ||
                    !IsText(measurement["currentType"],    signedMeasurement.CurrentType)      ||
                    !IsText(measurement["energyMeterId"],  signedMeasurement.EnergyMeterId)    ||
                    !SignedReadings.IsSignedMeter(measurement,
                                                  MeasurementValue.Measurement!.ChargingSession?.Shown ?? [],
                                                  signedMeasurement.EnergyMeterId)             ||
                    scaled)
                {
                    continue;
                }

                foreach (var signed in signedMeasurement.Values.OfType<OCMFMeasurementValue>())
                {
                    if (SameSignedReading(shown, signed.ToJSON()))
                    {
                        // Show the document as it was read and verified now.
                        MeasurementValue.ReverifiedOCMF = signed;
                        MeasurementValue.SetFormatProperty("ocmfDocument", signed.Document.ToJSON());

                        var result = new CryptoResult(signed.Result?.Status ?? VerificationResult.Unvalidated);

                        foreach (var error in signed.Result?.Errors ?? [])
                            result.AddError(error);

                        return result;

                    }
                }

            }

            var verified       = candidates.SelectMany(signedMeasurement => signedMeasurement.Values).
                                            OfType<OCMFMeasurementValue>().
                                            FirstOrDefault(signed => signed.Document.Raw == raw);
            var documentStatus = verified?.Result?.Status;

            // Its payload is shown as well, so it must be the one read and verified now.
            if (verified is not null)
                MeasurementValue.SetFormatProperty("ocmfDocument", verified.Document.ToJSON());
            else
                stored["validationStatus"] = VerificationResult.Unvalidated.AsText();

            if (documentStatus is not null and not VerificationResult.ValidSignature)
                return new CryptoResult(documentStatus.Value);

            // A document that verifies, but does not sign the reading shown.
            var sameRegister   = candidates.Where(signed => IsText(measurement?["obis"], signed.OBIS)).ToArray();

            return NotTheSignedReading(
                       !scaled &&
                       (sameRegister.Length == 0 ||
                        sameRegister.Any(signed => IsText(measurement?["unit"], signed.Unit)))
                   );

        }

        #endregion

        #region (private, static) SubjectPublicKeyInfoOf(CurveName, Coordinates)

        /// <summary>
        /// The form an OCMF public key is verified in, from the coordinates alone,
        /// or null when they are none.
        /// </summary>
        /// <param name="CurveName">The name of the elliptic curve.</param>
        /// <param name="Coordinates">The coordinates x and y, hexadecimal.</param>
        private static String? SubjectPublicKeyInfoOf(String?  CurveName,
                                                      String   Coordinates)
        {

            if (CurveName is null                                       ||
                ECNamedCurveTable.GetOid(CurveName) is not { } curveOID ||
                Coordinates.Length % 2 != 0                             ||
                !Coordinates.All(Char.IsAsciiHexDigit))
            {
                return null;
            }

            return Convert.ToHexStringLower(
                       new SubjectPublicKeyInfo(
                           new AlgorithmIdentifier(X9ObjectIdentifiers.IdECPublicKey, curveOID),
                           Convert.FromHexString("04" + Coordinates)
                       ).GetDerEncoded()
                   );

        }

        #endregion

        #region (private, static) IsPublicKeyOf(PublicKey, Coordinates)

        /// <summary>
        /// Whether an encoded key — a SubjectPublicKeyInfo or a raw point — ends with
        /// the coordinates beside it. A record may state the coordinates alone.
        /// </summary>
        /// <param name="PublicKey">The key shown.</param>
        /// <param name="Coordinates">Its coordinates x and y, hexadecimal.</param>
        private static Boolean IsPublicKeyOf(JToken? PublicKey, String Coordinates)
        {

            if (IsAbsent(PublicKey))
                return true;

            if (PublicKey is not JValue { Type: JTokenType.String })
                return false;

            var text = SignedReadings.WithoutWhitespace(PublicKey.Value<String>()!);

            if (text.Length == 0)
                return true;

            var decoders = new Func<String, String>[] {
                               hex    => hex.All(Char.IsAsciiHexDigit) ? hex : "",
                               base32 => Convert.ToHexString(base32.FromBASE32()),
                               base64 => Convert.ToHexString(Convert.FromBase64String(base64))
                           };

            return decoders.Any(decode => {
                       try
                       {
                           return decode(text).EndsWith(Coordinates, StringComparison.OrdinalIgnoreCase);
                       }
                       catch (Exception)
                       {
                           return false;
                       }
                   });

        }

        #endregion

        #region (private, static) SameSignedReading(Shown, Signed)

        // Earlier versions of this library wrote the letter of the OCMF document.
        private static Boolean SameClock(JObject Shown, JObject Signed)

            => Same(Shown, Signed, "timeSync") ||
               Text(Shown, "timeSync") is "U" or "I" or "S" or "R" &&
               OCMFMeasurementValue.TimeSyncText(Text(Shown, "timeSync")!) == Text(Signed, "timeSync");

        /// <summary>
        /// Whether a reading shown is the reading an OCMF document signs: every
        /// field taken from the signed payload must be the same.
        /// </summary>
        /// <param name="Shown">The JSON representation of the reading shown.</param>
        /// <param name="Signed">The JSON representation of a reading the document signs.</param>
        internal static Boolean SameSignedReading(JObject Shown, JObject Signed)

            => Same       (Shown, Signed, "timestamp")       &&
               SameClock  (Shown, Signed)        &&
               Same       (Shown, Signed, "transaction")     &&
               Same       (Shown, Signed, "transactionType") &&
               SameNumber (Shown, Signed, "pagination")      &&
               SameNumber (Shown, Signed, "errorIndex")      &&
               Same       (Shown, Signed, "errorFlags")      &&
               Same       (Shown, Signed, "status")          &&
               // Only this library writes the status a second time, so it may be absent.
              (IsAbsent(Shown["statusMeter"]) ||
               Same       (Shown, Signed, "statusMeter"))    &&
               SameNumber (Shown, Signed, "value")           &&
               SameNumber (Shown, Signed, "cumulatedLoss");

        internal static Boolean Same(JObject Left, JObject Right, String Name)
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

        private static Boolean IsText(JToken? JSON, String? Expected)

            => IsAbsent(JSON)
                   ? Expected is null
                   : SignedReadings.TextOf(JSON) is String text && text == Expected;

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
