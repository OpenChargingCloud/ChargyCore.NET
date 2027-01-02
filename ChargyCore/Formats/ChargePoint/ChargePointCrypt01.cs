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
using System.Security.Cryptography;
using System.Text;

using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.Crypto;

#endregion

namespace cloud.charging.open.chargy.Formats.ChargePoint
{

    /// <summary>
    /// Checks the signature of a ChargePoint charging session.
    ///
    /// ChargePoint signs the session document as a whole rather than each reading,
    /// so there is exactly one signature to check and it covers the file's exact
    /// bytes — whitespace included. Which is why the document travels through the
    /// record verbatim: re-serialising the parsed JSON would produce different
    /// bytes and a signature that fails for a reason having nothing to do with the
    /// charging station.
    ///
    /// Older charging station firmwares sign on the Koblitz curve secp224k1, newer
    /// ones on secp256r1, and the record does not say which — so the key decides,
    /// and each available key is tried in turn.
    /// </summary>
    /// <param name="I18N">The dictionary used to describe what went wrong.</param>
    /// <param name="MeterLookup">Unused: ChargePoint signs the document, not the meter readings.</param>
    public class ChargePointCrypt01(I18NDictionary               I18N,
                                    Func<String, EnergyMeter?>?  MeterLookup = null)

        : ACrypt("ECC secp224k1/secp256r1", I18N, MeterLookup)

    {

        #region VerifyChargingSession(ChargingSession)

        /// <summary>
        /// Verify the signature over a whole ChargePoint charging session.
        /// </summary>
        /// <param name="ChargingSession">A charging session.</param>
        public override SessionCryptoResult VerifyChargingSession(ChargingSession ChargingSession)
        {

            if (ChargingSession.CTR is null)
                return new SessionCryptoResult(
                           SessionVerificationResult.InvalidSignature,
                           I18N.GetMultilanguageText("InvalidSignature")
                       );

            try
            {

                var sessionResult  = SessionVerificationResult.UnknownSessionFormat;

                var plainText      = ChargingSession.Original is not null
                                         ? Encoding.UTF8.GetBytes(SignedText(ChargingSession.Original))
                                         : [];

                #region The signature arrives DER encoded, and has to become r and s

                var signature = AsSignatureRS(ChargingSession.Signature);

                if (signature is not null)
                    ChargingSession.Signature = signature;

                #endregion

                #region Which keys could have signed this?

                var publicKeyId  = ChargingSession.EVSEId?.Replace(":", "").Replace("-", "_");

                var separateKeys = ChargingSession.CTR.SeparateKeys;
                var embedded     = ChargingSession.CTR.PublicKeys.Where(publicKey => !separateKeys.Contains(publicKey, ReferenceEqualityComparer.Instance)).ToArray();
                var matches      = embedded.Where(publicKey => IsKeyOf(publicKey, publicKeyId)).ToArray();

                // Two different keys for one EVSE contradict each other. Which of them
                // fits the signature must not decide which claim is believed.
                if (matches.Select(publicKey => publicKey.Value.ToLowerInvariant()).Distinct().Count() > 1)
                    return new SessionCryptoResult(SessionVerificationResult.InvalidPublicKey).
                               AddError(new Error(
                                            I18N.GetMultilanguageText("Conflicting ChargePoint keys"),
                                            SeverityLevel.High,
                                            "AMBIGUOUS_EXTERNAL_KEY"
                                        ));

                // Separate key files are tried, and the signature decides. Those for
                // this EVSE come first. A key that states another EVSE is not used.
                var separate     = separateKeys.
                                       Where            (publicKey => sessionCurves.Contains(publicKey.Algorithm?.Name ?? "") &&
                                                                     (IsKeyOf(publicKey, publicKeyId) ||
                                                                     (ChargingSession.CTR.TryAllSeparateKeys && StatedEVSE(publicKey) is null))).
                                       OrderByDescending(publicKey => IsKeyOf(publicKey, publicKeyId)).
                                       ToArray();

                // When no key claims this EVSE, every key of the record is tried. A key
                // that verifies the document proves it belongs to it, whatever it says
                // about itself.
                PublicKey[] candidates = [
                                             .. matches.Length > 0 || separate.Any(publicKey => IsKeyOf(publicKey, publicKeyId))
                                                    ? matches
                                                    : embedded,
                                             .. separate
                                         ];

                if (candidates.Length == 0)
                    return new SessionCryptoResult(
                               SessionVerificationResult.PublicKeyNotFound,
                               I18N.GetMultilanguageText("Public key notFound")
                           );

                // A broken key must not prevent the next one from being tried.
                var readable     = candidates.Where(IsReadable).ToArray();
                var publicKeys   = readable.Length > 0 ? readable : candidates;

                #endregion

                #region Check the signature over the document

                if (plainText.Length > 0 && signature is not null)
                    sessionResult = VerifyDocument(ChargingSession, plainText, signature, publicKeys);

                // With separate key files nobody can tell a missing key from changed data.
                var noKeyFits = separate.Length > 0 && readable.Length > 0 &&
                                sessionResult == SessionVerificationResult.InvalidSignature;

                #endregion

                #region The readings themselves carry no signatures, and are labelled by their place

                foreach (var measurement in ChargingSession.Measurements)
                {

                    if (measurement.Values.Count <= 1)
                    {

                        // A broken document signature is the stronger verdict and
                        // must not be replaced by the merely formal complaint that
                        // a measurement lacks its second reading.
                        if (sessionResult == SessionVerificationResult.ValidSignature ||
                            sessionResult == SessionVerificationResult.UnknownSessionFormat)
                        {
                            sessionResult = SessionVerificationResult.AtLeastTwoMeasurementsRequired;
                        }

                        continue;

                    }

                    foreach (var measurementValue in measurement.Values)
                        VerifyMeasurement(measurementValue);

                    foreach (var measurementValue in measurement.Values)
                        if (measurementValue.Result?.Status != VerificationResult.ValidSignature &&
                            measurementValue.Result?.Status != VerificationResult.NoOperation)
                        {
                            return WithReason(new SessionCryptoResult(
                                                  SessionVerificationResult.InvalidSignature,
                                                  I18N.GetMultilanguageText("InvalidSignature")
                                              ));
                        }

                    LabelValuesByPosition(measurement);

                }

                #endregion

                #region Compare the readings with the signed text

                // The signature covers the original text of the session only. The
                // readings beside it are what is shown, so they must be the ones this
                // text states.
                if (sessionResult == SessionVerificationResult.ValidSignature &&
                    !MarkUnsignedReadings(ChargingSession, plainText))
                {

                    // Nothing of this session may be replayed as verified.
                    Audit.ReplayFacts.Material.Remove(ChargingSession);

                    var mismatch = new SessionCryptoResult(SessionVerificationResult.InvalidMeasurement);
                    AddVerificationError(mismatch, "Verification_SignatureMismatch");
                    return mismatch;

                }

                #endregion

                return WithReason(new SessionCryptoResult(
                                      sessionResult,
                                      Certainty: 0.5
                                  ));

                SessionCryptoResult WithReason(SessionCryptoResult Result)
                {

                    if (noKeyFits)
                        AddVerificationError(Result, "Verification_NoSuppliedKeyFits", publicKeys.Length.ToString(CultureInfo.InvariantCulture));

                    return Result;

                }

            }
            catch (Exception exception)
            {
                return new SessionCryptoResult(
                           SessionVerificationResult.InvalidSignature,
                           I18N.GetMultilanguageText("InvalidSignature"),
                           Exception: exception
                       );
            }

        }

        #endregion

        #region VerifyMeasurement    (MeasurementValue)

        /// <summary>
        /// Report that a single reading was not verified.
        ///
        /// ChargePoint does not sign individual readings, and saying "valid" about
        /// one would claim evidence that does not exist. The session's signature is
        /// what vouches for them, collectively.
        /// </summary>
        /// <param name="MeasurementValue">An energy meter reading.</param>
        public override CryptoResult VerifyMeasurement(MeasurementValue MeasurementValue)
        {

            var result = new CryptoResult(VerificationResult.NoOperation);

            MeasurementValue.Result = result;

            return result;

        }

        #endregion


        #region (private, static) IsKeyOf(PublicKey, EVSEName), StatedEVSE(PublicKey), IsReadable(PublicKey)

        /// <summary>
        /// The curves a charging station signs with.
        /// </summary>
        private static readonly HashSet<String> sessionCurves = [ "secp224k1", "secp256r1", "secp384r1", "secp521r1" ];

        /// <summary>
        /// Whether a public key is the one of the given EVSE: by the EVSE its subject
        /// names, or by the identification of the key when the subject names none.
        /// </summary>
        /// <param name="PublicKey">A public key.</param>
        /// <param name="EVSEName">The EVSE identification as the key files write it.</param>
        private static Boolean IsKeyOf(PublicKey PublicKey, String? EVSEName)

            => EVSEName is not null &&
               (StatedEVSE(PublicKey) is { Type: not JTokenType.Null } stated
                    ? SignedReadings.TextOf(stated) == EVSEName
                    : PublicKey.Id                  == EVSEName);

        /// <summary>
        /// The EVSE the subject of a public key names, if any.
        /// </summary>
        /// <param name="PublicKey">A public key.</param>
        private static JToken? StatedEVSE(PublicKey PublicKey)

            => (PublicKey.Subject as JObject)?.Property("EVSEId")?.Value;

        /// <summary>
        /// Whether a public key can be read, which says nothing about a signature yet.
        /// On secp224k1 only the form is checked. Other points fit no signature.
        /// </summary>
        /// <param name="PublicKey">A public key.</param>
        private static Boolean IsReadable(PublicKey PublicKey)

            => sessionCurves.Contains(PublicKey.Algorithm?.Name ?? "")        &&
               ECCurveVerifier.TryGet(PublicKey.Algorithm?.Name) is { } curve &&
               (curve.ParsePublicKey(PublicKey.Value) is not null ||
               (curve.CurveName == "secp224k1" && curve.IsUncompressed(PublicKey.Value)));

        #endregion

        #region (static) SignedText(Original), WithoutByteOrderMark(Text)

        /// <summary>
        /// The text a station signed, which a record keeps as base64.
        ///
        /// The signature covers the UTF-8 bytes of the text, and these are what is
        /// stored. ChargyCore.TS up to 0.27.0 stored the text as Latin-1, which is
        /// no valid UTF-8 as soon as the two differ. Only one of them is ever used.
        /// </summary>
        /// <param name="Original">The signed text, base64 encoded.</param>
        /// <exception cref="FormatException">When the text is not correct base64.</exception>
        internal static String SignedText(String Original)
        {

            var base64    = String.Concat(Original.Split(' ', '\t', '\r', '\n', '\f'));
            var digits    = base64.TrimEnd('=');
            var bytes     = Convert.FromBase64String(digits.PadRight((digits.Length + 3) / 4 * 4, '='));
            var complete  = Convert.ToBase64String(bytes);

            // A damaged text must not count as the original one.
            if (base64 != complete && base64 != complete.TrimEnd('='))
                throw new FormatException("The signed text is not correctly encoded!");

            try
            {
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                return Encoding.Latin1.GetString(bytes);
            }

        }

        /// <summary>
        /// A byte order mark is part of what was signed, but not of the JSON.
        /// </summary>
        /// <param name="Text">A signed text.</param>
        internal static String WithoutByteOrderMark(String Text)

            => Text.StartsWith('\uFEFF')
                   ? Text[1..]
                   : Text;

        #endregion

        #region (private) MarkUnsignedReadings(ChargingSession, PlainText)

        /// <summary>
        /// Compare all readings of a session with those of its signed text and mark
        /// the others as an invalid measurement.
        /// </summary>
        /// <param name="ChargingSession">The charging session being verified.</param>
        /// <param name="PlainText">The exact bytes that were signed.</param>
        /// <returns>Whether the signed text states every reading.</returns>
        private Boolean MarkUnsignedReadings(ChargingSession  ChargingSession,
                                             Byte[]           PlainText)
        {

            Measurement? signed = null;

            try
            {
                signed = (new ChargePointFormat(I18N).TryParseJSON(ChargyLib.ParseJSON(WithoutByteOrderMark(Encoding.UTF8.GetString(PlainText)))) as ChargeTransparencyRecord)?.
                             ChargingSessions.FirstOrDefault()?.
                             Measurements.    FirstOrDefault();
            }
            catch (Exception)
            {
                // A signed text that is no ChargePoint session states no reading.
            }

            static Boolean IsSameInstant(String Shown, String Signed)
                => Shown == Signed ||
                   SignedReadings.InstantOf(Shown) is DateTimeOffset shown &&
                   shown == SignedReadings.InstantOf(Signed);

            var allSigned = true;

            foreach (var measurement in ChargingSession.Measurements)
            {

                var shown       = measurement.Shown;

                var sameSeries  = signed is not null                                                                    &&
                                  SignedReadings.TextOf       (shown["obis"])  == signed.OBIS                           &&
                                  SignedReadings.TextOf       (shown["unit"])  == signed.Unit                           &&
                                  SignedReadings.IsInteger    (shown["scale"],    signed.Scale)                         &&
                                  SignedReadings.IsSignedMeter(shown, ChargingSession.Shown, signed.EnergyMeterId)      &&
                                 !SignedReadings.ReplacesSignedUnit(shown)                                              &&
                                  measurement.Values.Count == signed.Values.Count;

                for (var index = 0; index < measurement.Values.Count; index++)
                {

                    var measurementValue = measurement.Values[index];

                    if (sameSeries &&
                        measurementValue.Value == signed!.Values[index].Value &&
                        IsSameInstant(measurementValue.Timestamp, signed.Values[index].Timestamp))
                    {
                        continue;
                    }

                    var result = new CryptoResult(VerificationResult.InvalidMeasurement);
                    AddVerificationError(result, "Verification_SignatureMismatch");

                    measurementValue.Result  = result;
                    allSigned                = false;

                }

            }

            return allSigned;

        }

        #endregion

        #region (private) VerifyDocument(ChargingSession, PlainText, Signature, PublicKeys)

        /// <summary>
        /// Try each candidate public key against the signed document.
        /// </summary>
        /// <param name="ChargingSession">The charging session being verified.</param>
        /// <param name="PlainText">The exact bytes that were signed.</param>
        /// <param name="Signature">The signature, as its two integers.</param>
        /// <param name="PublicKeys">The keys that could have signed it.</param>
        private static SessionVerificationResult VerifyDocument(ChargingSession  ChargingSession,
                                                                Byte[]           PlainText,
                                                                SignatureRS      Signature,
                                                                PublicKey[]      PublicKeys)
        {

            var sessionResult = SessionVerificationResult.UnknownSessionFormat;

            String? sha256Value = null;
            String? sha384Value = null;
            String? sha512Value = null;

            foreach (var publicKey in PublicKeys)
            {

                var curve = ECCurveVerifier.TryGet(publicKey.Algorithm?.Name);

                if (curve is null)
                    continue;

                #region The hash follows the curve, and is computed at most once per kind

                var hash = curve.CurveName switch {

                               // secp224k1 has a 225 bit order, so the 256 bit hash
                               // is truncated to its leftmost 225 bits — which the
                               // ECDSA implementation does on its own.
                               "secp224k1"  => sha256Value ??= Convert.ToHexStringLower(SHA256.HashData(PlainText)),
                               "secp256r1"  => sha256Value ??= Convert.ToHexStringLower(SHA256.HashData(PlainText)),
                               "secp384r1"  => sha384Value ??= Convert.ToHexStringLower(SHA384.HashData(PlainText)),
                               "secp521r1"  => sha512Value ??= Convert.ToHexStringLower(SHA512.HashData(PlainText)),

                               _            => null

                           };

                if (hash is null)
                    continue;

                #endregion

                var verificationKey = curve.ParsePublicKey(publicKey.Value);

                // No other key could be read either, so nothing was compared.
                if (!IsReadable(publicKey))
                    throw new FormatException("Public key is not a valid point on the selected curve.");

                if (verificationKey is null)
                {
                    sessionResult = SessionVerificationResult.InvalidSignature;
                    continue;
                }

                sessionResult = verificationKey.Verify(hash, Signature.R, Signature.S)
                                    ? SessionVerificationResult.ValidSignature
                                    : SessionVerificationResult.InvalidSignature;

                if (sessionResult == SessionVerificationResult.ValidSignature)
                {

                    ChargingSession.PublicKey  = publicKey;
                    ChargingSession.HashValue  = hash;

                    Audit.ReplayFacts.RememberSignature(ChargingSession, "ChargePoint", Audit.ReplayFacts.ECDSAProfile(publicKey.Algorithm?.Name ?? ""),
                                                        publicKey.Value, PlainText);

                    // Stop at the first key that works. When no key named this EVSE
                    // and all of them were tried as a fallback, carrying on would
                    // let a later, unrelated key overwrite a result that already
                    // holds.
                    break;

                }

            }

            return sessionResult;

        }

        #endregion

        #region (private, static) LabelValuesByPosition(Measurement)

        /// <summary>
        /// Say of each reading whether it opened, closed or sat inside the charging
        /// session.
        ///
        /// The readings are unsigned, so what an EV driver can be told about them is
        /// their place in the session rather than their authenticity — and a start
        /// value is the thing they were billed from.
        /// </summary>
        /// <param name="Measurement">A measurement with at least two readings.</param>
        private static void LabelValuesByPosition(Measurement Measurement)
        {

            for (var index = 0; index < Measurement.Values.Count; index++)
            {

                var result = Measurement.Values[index].Result;

                if (result is null)
                    continue;

                var position = index == 0                            ? Position.Start
                             : index == Measurement.Values.Count - 1 ? Position.Stop
                             :                                        Position.Intermediate;

                result.Status = (position, result.Status) switch {

                                    (Position.Start,        VerificationResult.ValidSignature)    => VerificationResult.ValidStartValue,
                                    (Position.Start,        VerificationResult.NoOperation)       => VerificationResult.StartValue,
                                    (Position.Start,        VerificationResult.InvalidSignature)  => VerificationResult.InvalidStartValue,

                                    (Position.Stop,         VerificationResult.ValidSignature)    => VerificationResult.ValidStopValue,
                                    (Position.Stop,         VerificationResult.NoOperation)       => VerificationResult.StopValue,
                                    (Position.Stop,         VerificationResult.InvalidSignature)  => VerificationResult.InvalidStopValue,

                                    (Position.Intermediate, VerificationResult.ValidSignature)    => VerificationResult.ValidIntermediateValue,
                                    (Position.Intermediate, VerificationResult.NoOperation)       => VerificationResult.IntermediateValue,
                                    // Note: an invalid intermediate value is reported
                                    // as an invalid *stop* value, which is what the
                                    // reference implementation does.
                                    (Position.Intermediate, VerificationResult.InvalidSignature)  => VerificationResult.InvalidStopValue,

                                    _                                                            => result.Status

                                };

            }

        }

        /// <summary>
        /// Where a reading sits within a charging session.
        /// </summary>
        private enum Position
        {
            Start,
            Intermediate,
            Stop
        }

        #endregion

        #region (private, static) AsSignatureRS(Signature)

        /// <summary>
        /// The session's signature as its two integers.
        ///
        /// ChargePoint files it DER encoded, but a record that has already been
        /// through Chargy carries it taken apart — so both are accepted.
        /// </summary>
        /// <param name="Signature">The signature of a charging session.</param>
        private static SignatureRS? AsSignatureRS(Signature? Signature)
        {

            if (Signature is SignatureRS signatureRS)
                return signatureRS;

            if (Signature?.Value is null || Signature.Value.Length == 0)
                return null;

            try
            {

                var decoded = ECCurveVerifier.TryDecodeDERSignature(
                                  Convert.FromHexString(ChargyLib.CleanHex(Signature.Value))
                              );

                return decoded is not null
                           ? new SignatureRS(decoded.Value.R, decoded.Value.S, Value: Signature.Value)
                           : null;

            }
            catch (Exception)
            {
                return null;
            }

        }

        #endregion


    }

}
