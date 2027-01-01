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

using cloud.charging.open.chargy.Crypto;

#endregion

using Newtonsoft.Json.Linq;

namespace cloud.charging.open.chargy.Formats.EMH
{

    /// <summary>
    /// Checks the signatures of an EMH energy meter.
    ///
    /// The meter signs a 320 byte block it assembles from its own values, and the
    /// charge transparency record carries the values rather than the block — so
    /// verifying a reading means rebuilding those 320 bytes field by field and
    /// arriving at the same bytes the meter had. Only the first 24 bytes of the
    /// SHA-256 hash are signed, because secp192r1 has a 192 bit order.
    ///
    /// Every offset below is therefore load-bearing. A field written one byte off,
    /// a timestamp read as UTC where the meter meant its own local time, a meter
    /// reading rounded on the way in: any of those produces "invalid signature" on
    /// a charging session where nothing whatsoever was wrong.
    /// </summary>
    /// <param name="I18N">The dictionary used to describe what went wrong.</param>
    /// <param name="MeterLookup">How to find the energy meter that carries the public key.</param>
    public class EMHCrypt01(I18NDictionary               I18N,
                            Func<String, EnergyMeter?>?  MeterLookup = null)

        : ACrypt("ECC secp192r1", I18N, MeterLookup)

    {

        #region Data

        /// <summary>
        /// The JSON-LD context of an EMH charging session.
        /// </summary>
        public const String SessionContext   = "https://open.charging.cloud/contexts/SessionSignatureFormats/EMHCrypt01+json";

        /// <summary>
        /// The session context of an EDL XML container (ChargyCore.TS d83e637). Its
        /// authorization field is the complete binary 128 byte field of the signed
        /// message, not a text identifier.
        /// </summary>
        public const String EDLXMLSessionContext = "https://open.charging.cloud/contexts/SessionSignatureFormats/EDL-XML+json";

        private static readonly System.Text.RegularExpressions.Regex edlAuthorization =
            new ("\\A[0-9a-fA-F]{256}\\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        /// <summary>
        /// The length of the block an EMH energy meter signs.
        /// </summary>
        public const Int32 SignedDataLength = 320;

        /// <summary>
        /// How many bytes of the hash secp192r1 signs.
        /// </summary>
        public const Int32 HashTruncation   = 24;

        #endregion


        #region VerifyChargingSession(ChargingSession)

        /// <summary>
        /// Verify every measurement of an EMH charging session.
        ///
        /// A charging session needs at least a start and a stop reading: a single
        /// reading proves that a meter stood at some value at some moment, which
        /// says nothing at all about how much energy was delivered.
        /// </summary>
        /// <param name="ChargingSession">A charging session.</param>
        public override SessionCryptoResult VerifyChargingSession(ChargingSession ChargingSession)
        {

            SessionVerificationResult? sessionResult = null;

            foreach (var measurement in ChargingSession.Measurements)
            {

                if (measurement.Values.Count <= 1)
                {
                    sessionResult = CombineSessionStatus(sessionResult, SessionVerificationResult.AtLeastTwoMeasurementsRequired);
                    continue;
                }

                foreach (var measurementValue in measurement.Values)
                    VerifyMeasurement(measurementValue);

                // A measurement is only as good as its worst reading, and the
                // session only as good as its worst measurement.
                sessionResult = CombineSessionStatus(
                                    sessionResult,
                                    measurement.Values.All(value => value.Result?.Status == VerificationResult.ValidSignature)
                                        ? SessionVerificationResult.ValidSignature
                                        : SessionVerificationResult.InvalidSignature
                                );

            }

            return new SessionCryptoResult(
                       sessionResult ?? SessionVerificationResult.UnknownSessionFormat,
                       Certainty: 1
                   );

        }

        #endregion

        #region VerifyMeasurement    (MeasurementValue)

        /// <summary>
        /// Verify a single signed EMH meter reading.
        /// </summary>
        /// <param name="MeasurementValue">A signed energy meter reading.</param>
        public override CryptoResult VerifyMeasurement(MeasurementValue MeasurementValue)
        {

            var result = new EMHCryptoResult(VerificationResult.InvalidSignature);

            #region A reading that does not belong to a charging session cannot be verified

            var measurement      = MeasurementValue.Measurement;
            var chargingSession  = measurement?.ChargingSession;

            if (measurement is null || chargingSession is null)
                return new CryptoResult(VerificationResult.InvalidMeasurement);

            MeasurementValue.Result = result;

            #endregion

            #region The signed unit code and scale are those of the measurement

            // Sign exactly the descriptor that applications display. A per-reading
            // chargeIT descriptor ("emhUnit") of a record read back from JSON is only
            // a consistency check (ChargyCore.TS cd39980).
            if (!EV.EnergyQuantities.EmhUnitMatchesMeasurement(
                     MeasurementValue.FormatProperties?["emhUnit"],
                     measurement.UnitEncoded.HasValue ? new JValue(measurement.UnitEncoded.Value) : null,
                     new JValue(measurement.Scale)))
            {
                var mismatch = new CryptoResult(VerificationResult.InvalidMeasurement);
                AddVerificationError(mismatch, "Verification_UnitDescriptorMismatch");
                MeasurementValue.Result = mismatch;
                return mismatch;
            }

            #endregion

            #region Reassemble the exact bytes the meter signed

            Span<Byte> buffer = stackalloc Byte[SignedDataLength];

            // ChargyCore.TS writes the status word of these meters as "infoStatus".
            var statusMeter = MeasurementValue.FormatProperties?.ContainsKey("infoStatus") == true
                                  ? LenientJSON.Text(MeasurementValue.FormatProperties["infoStatus"])
                                  : MeasurementValue.StatusMeter;

            // A reading the buffer cannot hold — a fraction, a negative value or
            // one beyond 64 bits — or a timestamp that is none was never signed by
            // a meter, so it is an invalid measurement rather than an invalid
            // signature.
            try
            {

                result.EnergyMeterId                = ChargyLib.SetHex        (buffer, measurement.EnergyMeterId,                                    0);
                result.Timestamp                    = ChargyLib.SetTimestamp32(buffer, MeasurementValue.Timestamp,                                   10);
                result.InfoStatus                   = ChargyLib.SetHex        (buffer, statusMeter ?? "",                                            14, false);
                result.SecondsIndex                 = ChargyLib.SetUInt32     (buffer, (UInt32) (MeasurementValue.SecondsIndex ?? 0),                15, true);
                result.PaginationId                 = ChargyLib.SetHex        (buffer, MeasurementValue.PaginationId ?? "",                          19, true);
                // The OBIS code is part of what the meter signed, so a measurement
                // that does not name what it measured leaves these bytes empty and
                // fails its own signature — which is the honest outcome.
                result.OBIS                         = ChargyLib.SetHex        (buffer, ChargyLib.OBIS2Hex(measurement.OBIS ?? ""),                  23, false);
                result.UnitEncoded                  = ChargyLib.SetInt8       (buffer, measurement.UnitEncoded ?? 0,                                 29);
                result.Scale                        = ChargyLib.SetInt8       (buffer, measurement.Scale,                                            30);
                result.Value                        = ChargyLib.SetUInt64D    (buffer, MeasurementValue.Value,                                       31, true);
                result.LogBookIndex                 = ChargyLib.SetHex        (buffer, MeasurementValue.LogBookIndex ?? "",                          39, false);
                var authorization        = chargingSession.AuthorizationStart?.Id ?? "";
                var binaryAuthorization  = chargingSession.JSONLDContext is [ EDLXMLSessionContext ];
                if (binaryAuthorization && !edlAuthorization.IsMatch(authorization))
                    throw new FormatException("Expected the complete EDL authorization field");

                result.AuthorizationStart           = binaryAuthorization
                                                          ? ChargyLib.SetHex (buffer, authorization, 41)
                                                          : ChargyLib.SetText(buffer, authorization, 41);
                result.AuthorizationStartTimestamp  = ChargyLib.SetTimestamp32(buffer, chargingSession.AuthorizationStart?.Timestamp
                                                                                           ?? MeasurementValue.Timestamp,                          169);

            }
            catch (Exception exception)
            {
                var invalidResult = new CryptoResult(VerificationResult.InvalidMeasurement);
                AddVerificationError(invalidResult, "Verification_UnexpectedError", exception);
                MeasurementValue.Result = invalidResult;
                return invalidResult;
            }

            #endregion

            #region The signature, the meter and its public key

            if (MeasurementValue.Signatures.Count == 0 ||
                MeasurementValue.Signatures[0] is not SignatureRS signature)
            {
                AddVerificationError(result, "Verification_SignatureMissing");
                return result;
            }

            result.Signature = signature;

            // Only the first 24 bytes of the hash are signed: secp192r1 cannot
            // sign more than its own order is wide.
            result.SHA256Value = Convert.ToHexStringLower(
                                     SHA256.HashData(buffer).AsSpan(0, HashTruncation)
                                 );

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

            var publicKey = energyMeter.PublicKeys[0];

            result.EnergyMeter      = energyMeter;
            result.PublicKey        = publicKey.Value.ToLowerInvariant();
            result.PublicKeyFormat  = publicKey.Format;

            #endregion

            #region Decode the meter's public key, and make sure it is a point on the curve

            ECVerificationKey? verificationKey;

            try
            {
                verificationKey = Curve192r1.ParsePublicKey(result.PublicKey);
            }
            catch (Exception exception)
            {
                AddVerificationError(result, "Verification_PublicKeyDecodingFailed", exception);
                result.Status = VerificationResult.InvalidPublicKey;
                return result;
            }

            if (verificationKey is null)
            {
                // A key that does not decode at all and a key that decodes into a
                // point somewhere off the curve are different failures, and an EV
                // driver reading a bug report deserves to be told which one.
                AddVerificationError(
                    result,
                    LooksLikeAPoint(result.PublicKey)
                        ? "Verification_PublicKeyNotOnCurve"
                        : "Verification_PublicKeyDecodingFailed"
                );

                result.Status = VerificationResult.InvalidPublicKey;
                return result;

            }

            #endregion

            #region Check the signature over the hashed plain text

            try
            {

                if (verificationKey.Verify(result.SHA256Value, signature.R, signature.S))
                {

                    // The signature covers bytes. The reading shown must be the one these
                    // bytes state, also in a record read again as CTR JSON.
                    var shown = measurement.Shown;

                    // The unit code of this format is a number, as in its descriptor.
                    if (SignedReadings.TextOf(shown["unitEncoded"]) is not null ||
                        !SignedReadings.ShowsSignedUnit(shown) ||
                        !SignedReadings.IsUnitOfCode((MeasurementValue.Shown["emhUnit"] as JObject)?["unit"],
                                                     SignedReadings.IntegerOf(shown["unitEncoded"]) ?? 0))
                    {
                        AddVerificationError(result, "Verification_UnitDescriptorMismatch");
                        result.Status = VerificationResult.InvalidMeasurement;
                        return result;
                    }

                    if (!ShowsSignedFields(MeasurementValue.Shown, shown, chargingSession))
                    {
                        AddVerificationError(result, "Verification_SignatureMismatch");
                        result.Status = VerificationResult.InvalidMeasurement;
                        return result;
                    }

                    Audit.ReplayFacts.RememberSignature(result, "EMHCrypt01", "ECDSA-secp192r1-SHA256", result.PublicKey ?? "", buffer.ToArray());
                    result.Status = VerificationResult.ValidSignature;
                    return result;
                }

                // Structurally valid, but the signature does not match the signed
                // data — which carries no exception detail, because nothing failed.
                AddVerificationError(result, "Verification_SignatureMismatch");
                result.Status = VerificationResult.InvalidSignature;
                return result;

            }
            catch (Exception exception)
            {
                AddVerificationError(result, "Verification_SignatureMalformed", exception);
                result.Status = VerificationResult.InvalidSignature;
                return result;
            }

            #endregion

        }

        #endregion


        #region (private, static) ShowsSignedFields(Reading, Measurement, ChargingSession)

        /// <summary>
        /// Whether the signed fields hold the reading shown unchanged and completely.
        /// </summary>
        /// <param name="Reading">The reading shown, whose signature holds.</param>
        /// <param name="Measurement">The measurement shown.</param>
        /// <param name="ChargingSession">The charging session of the reading.</param>
        private static Boolean ShowsSignedFields(JObject          Reading,
                                                 JObject          Measurement,
                                                 ChargingSession  ChargingSession)
        {

            var authorization = ChargingSession.Shown["authorizationStart"] as JObject;

            // This library writes the status word as "statusMeter" and ChargyCore.TS
            // as "infoStatus". A record that states both must not contradict itself.
            var statusMeter   = Reading["infoStatus"] ?? Reading["statusMeter"];

            return SignedReadings.IsSignedMeter(Measurement,
                                                ChargingSession.Shown,
                                                SignedReadings.TextOf(Measurement["energyMeterId"]) ?? "") &&

                   SignedReadings.FitsHex     (Measurement["energyMeterId"],  10) &&
                   SignedReadings.FitsTime32  (Reading    ["timestamp"])          &&
                   SignedReadings.FitsHex     (statusMeter,                    1) &&
                  (SignedReadings.IsAbsent    (Reading    ["statusMeter"])        ||
                   JToken.DeepEquals          (Reading    ["statusMeter"], statusMeter)) &&
                   SignedReadings.FitsUnsigned(Reading    ["secondsIndex"],   32) &&
                   SignedReadings.FitsHex     (Reading    ["paginationId"],    4) &&
                   SignedReadings.IsWholeOBIS (Measurement["obis"])               &&
                   SignedReadings.FitsHex     (Reading    ["logBookIndex"],    2) &&
                  (ChargingSession.JSONLDContext is [ EDLXMLSessionContext ]      ||
                   SignedReadings.IsAbsent    (authorization?["@id"])             ||
                   SignedReadings.FitsText    (authorization?["@id"],        128)) &&
                  (authorization?["timestamp"] is null                            ||
                   SignedReadings.FitsTime32  (authorization["timestamp"]));

        }

        #endregion

        #region (static) LooksLikeAPoint(PublicKeyHEX)

        /// <summary>
        /// Whether a public key at least has the shape of an uncompressed point
        /// on secp192r1.
        /// </summary>
        /// <param name="PublicKeyHEX">A public key, hexadecimal.</param>
        private static Boolean LooksLikeAPoint(String? PublicKeyHEX)
        {

            var hex = ChargyLib.CleanHex(PublicKeyHEX ?? "");

            return hex.Length == 96 ||
                   hex.Length == 98 && hex.StartsWith("04", StringComparison.OrdinalIgnoreCase);

        }

        #endregion

        #region (static) DecodeStatus  (StatusValue)

        /// <summary>
        /// Say in words what the status word of an EMH energy meter reports.
        ///
        /// The status is hexadecimal, and it has to be read as such: parsing "40"
        /// as decimal yields 0b101000 and never sets bit 64 — so a meter reporting
        /// a detected magnetic field would silently be reported as reporting
        /// nothing.
        ///
        /// The texts stay in German because they are the meter's own vocabulary
        /// from the German Calibration Law conformity documents, not messages this
        /// library authors. Translating them here would put words into the
        /// meter's mouth.
        /// </summary>
        /// <param name="StatusValue">The status word of the meter, hexadecimal.</param>
        public static IEnumerable<String> DecodeStatus(String StatusValue)
        {

            var statusFlags = new List<String>();

            if (!Int64.TryParse(StatusValue?.Trim(),
                                System.Globalization.NumberStyles.HexNumber,
                                System.Globalization.CultureInfo.InvariantCulture,
                                out var status))
            {
                statusFlags.Add("Invalid status!");
                return statusFlags;
            }

            if ((status &  1) ==  1)
                statusFlags.Add("Fehler erkannt");

            if ((status &  2) ==  2)
                statusFlags.Add("Synchrone Messwertübermittlung");

            // Bit 3 is reserved!

            statusFlags.Add((status & 8) == 8
                                ? "System-Uhr ist synchron"
                                : "System-Uhr ist nicht synchron");

            if ((status & 16) == 16)
                statusFlags.Add("Rücklaufsperre aktiv");

            if ((status & 32) == 32)
                statusFlags.Add("Energierichtung -A");

            if ((status & 64) == 64)
                statusFlags.Add("Magnetfeld erkannt");

            return statusFlags;

        }

        #endregion


    }

}
