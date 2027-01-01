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

using System.Security.Cryptography;

using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.Crypto;

#endregion

namespace cloud.charging.open.chargy.Formats.Mennekes
{

    /// <summary>
    /// Checks the signatures of a Mennekes EDL40 charging station.
    ///
    /// The verification rebuilds the 320 bytes the meter signed and checks them
    /// against the meter's public key on secp192r1, over the first 24 bytes of the
    /// SHA-256 hash — the curve's order is 192 bits wide and cannot cover more.
    ///
    /// A valid signature is not the end of it here. A Mennekes charging process
    /// makes claims a signature cannot settle: that both readings came from the
    /// same uninterrupted process, that the meter counted forward, that the
    /// reading did not fall. Those are checked separately, and a process that
    /// fails them is reported as an implausible measurement rather than as a bad
    /// signature — because the signatures are genuine, and saying otherwise would
    /// accuse the meter of something it did not do.
    /// </summary>
    /// <param name="I18N">The dictionary used to describe what went wrong.</param>
    /// <param name="MeterLookup">How to find the energy meter that carries the public key.</param>
    public class MennekesCrypt01(I18NDictionary               I18N,
                                 Func<String, EnergyMeter?>?  MeterLookup = null)

        : ACrypt("Mennekes EDL40", I18N, MeterLookup)

    {

        #region Data

        /// <summary>
        /// How many bytes of the hash secp192r1 signs.
        /// </summary>
        public const Int32 HashTruncation = 24;

        #endregion


        #region VerifyChargingSession(ChargingSession)

        /// <summary>
        /// Verify every measurement of a Mennekes charging session.
        /// </summary>
        /// <param name="ChargingSession">A charging session.</param>
        public override SessionCryptoResult VerifyChargingSession(ChargingSession ChargingSession)
        {

            SessionVerificationResult? sessionResult = null;

            foreach (var measurement in ChargingSession.Measurements)
            {

                if (measurement.Values.Count < 2)
                {
                    sessionResult = CombineSessionStatus(sessionResult, SessionVerificationResult.AtLeastTwoMeasurementsRequired);
                    continue;
                }

                var measurementStatus = SessionVerificationResult.ValidSignature;

                foreach (var measurementValue in measurement.Values)
                    if (VerifyMeasurement(measurementValue).Status != VerificationResult.ValidSignature)
                        measurementStatus = SessionVerificationResult.InvalidSignature;

                // The session is only as good as its worst measurement.
                if (measurementStatus != SessionVerificationResult.ValidSignature)
                {
                    sessionResult = CombineSessionStatus(sessionResult, measurementStatus);
                    continue;
                }

                #region The signatures hold — now do the readings describe one charging process?

                var conformityErrors = CheckLawConformity(measurement).ToArray();

                if (conformityErrors.Length > 0)
                {

                    var measurementResult = new CryptoResult(VerificationResult.InvalidMeasurement);

                    foreach (var error in conformityErrors)
                        measurementResult.AddError(error);

                    measurement.VerificationResult  = measurementResult;

                    // Not "implausible": that value is for a reading whose size
                    // is hard to believe. This is a reading that verifies and
                    // simply does not belong to the process it was filed under.
                    measurementStatus               = SessionVerificationResult.InvalidMeasurement;

                }

                else
                    measurement.VerificationResult = new CryptoResult(VerificationResult.ValidSignature);

                #endregion

                sessionResult = CombineSessionStatus(sessionResult, measurementStatus);

            }

            return new SessionCryptoResult(
                       sessionResult ?? SessionVerificationResult.UnknownSessionFormat,
                       Certainty: 0.5
                   );

        }

        #endregion

        #region VerifyMeasurement    (MeasurementValue)

        /// <summary>
        /// Verify a single signed Mennekes reading.
        /// </summary>
        /// <param name="MeasurementValue">A signed energy meter reading.</param>
        public override CryptoResult VerifyMeasurement(MeasurementValue MeasurementValue)
        {

            var result = new CryptoResult(VerificationResult.InvalidSignature);

            #region A reading only means something inside the charging process it came from

            var measurement = MeasurementValue.Measurement;

            if (measurement?.ChargingSession is null)
                return new CryptoResult(VerificationResult.InvalidMeasurement);

            MeasurementValue.Result = result;

            #endregion

            #region The meter and its public key

            var energyMeter = GetEnergyMeter(measurement.EnergyMeterId);

            if (energyMeter is null)
            {
                result.Status = VerificationResult.EnergyMeterNotFound;
                return result;
            }

            if (energyMeter.PublicKeys.Count == 0)
            {
                result.Status = VerificationResult.PublicKeyNotFound;
                return result;
            }

            var publicKey = ChargyLib.CleanHex(energyMeter.PublicKeys[0].Value);

            // 96 hexadecimal digits is a pair of secp192r1 coordinates. Anything
            // else is not a key this format can have been signed with, and saying
            // so is more useful than letting the curve reject it later.
            if (publicKey.Length != 96)
            {
                AddVerificationError(result, "Verification_PublicKeyDecodingFailed");
                result.Status = VerificationResult.InvalidPublicKey;
                return result;
            }

            #endregion

            try
            {

                #region Reassemble the exact bytes the meter signed, and hash them

                // Always from the fields shown, whether the reading was imported in
                // this run or read again as CTR JSON. The signed scale is the one of
                // the measurement: it is what the reading is shown with.
                var signedData = SignedDataOf(measurement, MeasurementValue);

                var hash       = Convert.ToHexStringLower(
                                     SHA256.HashData(signedData).AsSpan(0, HashTruncation)
                                 );

                #endregion

                var verificationKey = Curve192r1.ParsePublicKey(publicKey);

                if (verificationKey is null)
                {
                    AddVerificationError(result, "Verification_PublicKeyNotOnCurve");
                    result.Status = VerificationResult.InvalidPublicKey;
                    return result;
                }

                if (MeasurementValue.Signatures.Count == 0 ||
                    MeasurementValue.Signatures[0] is not SignatureRS signature)
                {
                    AddVerificationError(result, "Verification_SignatureMissing");
                    return result;
                }

                if (verificationKey.Verify(hash, signature.R, signature.S))
                {

                    // The signature covers bytes. The reading shown must be the one these
                    // bytes state, also in a record read again as CTR JSON.
                    if (!ShowsSignedDescriptor(measurement.Shown))
                    {
                        AddVerificationError(result, "Verification_UnitDescriptorMismatch");
                        result.Status = VerificationResult.InvalidMeasurement;
                        return result;
                    }

                    if (!ShowsSignedFields(MeasurementValue, measurement.Shown, measurement.ChargingSession.Shown))
                    {
                        AddVerificationError(result, "Verification_SignatureMismatch");
                        result.Status = VerificationResult.InvalidMeasurement;
                        return result;
                    }

                    Audit.ReplayFacts.RememberSignature(result, "Mennekes", "ECDSA-secp192r1-SHA256", "04" + publicKey, signedData,
                                                        new(SignedReadings.TextOf(measurement.Shown["serverId"]) ?? "", null));
                    result.Status = VerificationResult.ValidSignature;
                    return result;
                }

                AddVerificationError(result, "Verification_SignatureMismatch");
                result.Status = VerificationResult.InvalidSignature;
                return result;

            }
            catch (Exception exception)
            {
                AddVerificationError(result, "Verification_UnexpectedError", exception);
                result.Status = VerificationResult.InvalidSignature;
                return result;
            }

        }

        #endregion


        #region (private, static) SignedDataOf(Measurement, MeasurementValue)

        /// <summary>
        /// The 320 bytes the meter signed for a reading, rebuilt from what a record
        /// states about it. A number is taken as its signed field takes it; whether
        /// anything was cut off is checked once the signature holds.
        /// </summary>
        /// <param name="Measurement">The measurement of the reading.</param>
        /// <param name="MeasurementValue">A signed energy meter reading.</param>
        /// <exception cref="MennekesValidationException">When a field is missing or cannot be read.</exception>
        private static Byte[] SignedDataOf(Measurement       Measurement,
                                           MeasurementValue  MeasurementValue)
        {

            static String Text(JObject JSON, String Name)
                => SignedReadings.TextOf(JSON[Name])
                       ?? throw new MennekesValidationException($"Missing Mennekes text: {Name}");

            static Int64 Number(JObject JSON, String Name)
                => LenientJSON.ToInt64(JSON[Name])
                       ?? throw new MennekesValidationException($"Missing Mennekes number: {Name}");

            var measurement  = Measurement.     Shown;
            var reading      = MeasurementValue.Shown;

            if (!Decimal.IsInteger(MeasurementValue.Value) ||
                MeasurementValue.Value is < Int64.MinValue or > Int64.MaxValue)
            {
                throw new MennekesValidationException("Invalid Mennekes meter value!");
            }

            var signedReading = new MennekesMeasurement {
                                    TimestampCustomerIdent  = SignedReadings.IsAbsent(reading["timestampCustomerIdent"])
                                                                  ? null
                                                                  : Text(reading, "timestampCustomerIdent"),
                                    Timestamp               = MeasurementValue.Timestamp,
                                    Signature               = Text  (reading, "originalSignature"),
                                    EventCounter            = Number(reading, "eventCounter"),
                                    MeterStatus             = Number(reading, "meterStatusNumber"),
                                    Value                   = (Int64) MeasurementValue.Value,
                                    Scaler                  = Measurement.Scale,
                                    Pagination              = Number(reading, "paginationId"),
                                    SecondIndex             = MeasurementValue.SecondsIndex ?? 0
                                };

            return new MennekesChargingProcess {
                       MeterId                 = ChargyLib.CleanHex(Text(measurement, "serverId")),
                       PublicKey               = SignedReadings.TextOf(measurement["publicKey"]) ?? "",
                       CustomerIdent           = Text(measurement, "customerIdent"),
                       TimestampCustomerIdent  = signedReading.TimestampCustomerIdent ?? Text(measurement, "timestampCustomerIdent"),
                       MeasurementStart        = signedReading,
                       MeasurementEnd          = signedReading
                   }.BuildSignedData(signedReading);

        }

        #endregion

        #region (private, static) ShowsSignedDescriptor(Measurement)

        /// <summary>
        /// Whether unit, scale and OBIS code shown are the signed ones. The format
        /// fixes the OBIS code and the unit, so the record states them without any
        /// effect on the signed bytes.
        /// </summary>
        /// <param name="Measurement">The measurement shown.</param>
        private static Boolean ShowsSignedDescriptor(JObject Measurement)

            => SignedReadings.TextOf(Measurement["obis"]) == MennekesChargingProcess.OBIS  &&

              (SignedReadings.IsAbsent  (Measurement["unit"]) ||
               SignedReadings.TextOf    (Measurement["unit"]) == "Wh")                     &&

              (SignedReadings.IsAbsent  (Measurement["unitEncoded"]) ||
               SignedReadings.IsInteger (Measurement["unitEncoded"], 30))                  &&

               SignedReadings.FitsSigned(Measurement["scale"], 8)                          &&
              !SignedReadings.ReplacesSignedUnit(Measurement);

        #endregion

        #region (private, static) ShowsSignedFields(MeasurementValue, Measurement, Session)

        /// <summary>
        /// The largest integer a JSON number holds in every implementation.
        /// </summary>
        private const Int64 maxSafeInteger = 9007199254740991;

        /// <summary>
        /// Whether the signed fields hold the reading shown unchanged and completely.
        /// </summary>
        /// <param name="MeasurementValue">A reading whose signature holds.</param>
        /// <param name="Measurement">The measurement shown.</param>
        /// <param name="Session">The charging session shown.</param>
        private static Boolean ShowsSignedFields(MeasurementValue  MeasurementValue,
                                                 JObject           Measurement,
                                                 JObject           Session)
        {

            var reading   = MeasurementValue.Shown;
            var serverId  = SignedReadings.TextOf(Measurement["serverId"]) ?? "";

            // The two bytes a 50 byte signature carries for the event counter.
            var logBytes  = ChargyLib.CleanHex(SignedReadings.TextOf(reading["originalSignature"]) ?? "")[96..];

            static Boolean IsAbsentOrSame(JToken? Shown, JToken? Signed)
                => SignedReadings.IsAbsent(Shown) ||
                   LenientJSON.Text(Shown) == LenientJSON.Text(Signed);

            return SignedReadings.IsSignedMeter(Measurement, Session, serverId)                          &&
                   SignedReadings.FitsHex      (SignedReadings.WithoutWhitespace(serverId), 10)          &&
                   SignedReadings.FitsTime32   (reading["timestamp"])                                    &&
                   SignedReadings.FitsTime32   (SignedReadings.IsAbsent(reading["timestampCustomerIdent"])
                                                    ? Measurement["timestampCustomerIdent"]
                                                    : reading    ["timestampCustomerIdent"])             &&
                  (SignedReadings.IsAbsent     (reading["secondsIndex"]) ||
                   SignedReadings.FitsUnsigned (reading["secondsIndex"], 32))                            &&
                   SignedReadings.FitsUnsigned (reading["paginationId"], 32)                             &&
                   SignedReadings.FitsUnsigned (reading["eventCounter"], 16)                             &&
                  (logBytes.Length == 0 ||
                   SignedReadings.IsInteger    (reading["eventCounter"], Convert.ToInt64(logBytes, 16))) &&
                   MeasurementValue.Value is >= 0 and <= maxSafeInteger                                  &&

                   // Stations state a meter status of up to 32 bits, but only its lowest
                   // byte is signed. The other bits cannot be checked, not even in the
                   // original file.
                   IsAbsentOrSame(reading["statusMeter"],  reading["meterStatusNumber"])                 &&
                   IsAbsentOrSame(reading["logBookIndex"], reading["eventCounter"]);

        }

        #endregion

        #region (private) CheckLawConformity(Measurement)

        /// <summary>
        /// Whether the two readings really describe one uninterrupted charging
        /// process.
        ///
        /// Each of these is something a valid signature cannot rule out. The meter
        /// signs each reading on its own, so two perfectly genuine readings from
        /// two different charging processes would both verify — and billing an EV
        /// driver for the difference between them would be wrong. The counters are
        /// what ties them together.
        /// </summary>
        /// <param name="Measurement">A measurement with at least two readings.</param>
        private IEnumerable<Error> CheckLawConformity(Measurement Measurement)
        {

            var errors = new List<Error>();

            var start = Measurement.Values[0];
            var end   = Measurement.Values[^1];

            // The meter counts events; a different count means something happened
            // between the two readings that this process does not account for.
            if (LenientJSON.Integer(start.Shown["eventCounter"]) != LenientJSON.Integer(end.Shown["eventCounter"]))
                errors.Add(new Error(I18N.GetMultilanguageText("Event counter mismatch.")));

            if (SignedReadings.LowUInt32(start.PaginationId) >= SignedReadings.LowUInt32(end.PaginationId))
                errors.Add(new Error(I18N.GetMultilanguageText("Pagination must increase from start to end.")));

            if (start.Value > end.Value)
                errors.Add(new Error(I18N.GetMultilanguageText("Meter value must not decrease.")));

            return errors;

        }

        #endregion


    }

}
