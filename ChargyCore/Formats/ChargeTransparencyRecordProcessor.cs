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
using cloud.charging.open.chargy.EV;
using cloud.charging.open.chargy.Formats.Alfen;
using cloud.charging.open.chargy.Formats.BSM;
using cloud.charging.open.chargy.Formats.ChargePoint;
using cloud.charging.open.chargy.Formats.EDL40;
using cloud.charging.open.chargy.Formats.EMH;
using cloud.charging.open.chargy.Formats.GDF;
using cloud.charging.open.chargy.Formats.Mennekes;
using cloud.charging.open.chargy.Formats.OCMF;
using cloud.charging.open.chargy.Formats.PCDF;

#endregion

namespace cloud.charging.open.chargy.Formats
{

    /// <summary>
    /// Turns a parsed charge transparency record into a verified one.
    ///
    /// A format parser produces a record that is structurally complete but
    /// cryptographically unexamined: it says a charging station delivered this
    /// much energy, and nothing yet says whether that claim holds. This walks the
    /// record, connects each measurement to the energy meter that supposedly
    /// produced it, and hands every charging session to the verification method
    /// its own "@context" names.
    ///
    /// The session names its own method, which sounds circular but is not: the
    /// method decides only *how* to check the signature, never *whether* it
    /// matches. A record that named the wrong method would simply fail.
    /// </summary>
    /// <param name="I18N">The dictionary used to describe what went wrong.</param>
    /// <param name="ValidationRules">
    /// The plausibility rules to apply. A signature says the meter really
    /// reported this; it does not say the meter was right.
    /// </param>
    /// <param name="EVPublicKeys">
    /// Caller-pinned trusted keys for the CTR-EV evidence; null to fall back to
    /// the keys the record lists, which can never prove an issuer.
    /// </param>
    public class ChargeTransparencyRecordProcessor(I18NDictionary                     I18N,
                                                   ValidationRules?                   ValidationRules   = null,
                                                   IReadOnlyList<DocumentPublicKey>?  EVPublicKeys      = null)
    {

        #region Properties

        /// <summary>
        /// The dictionary used to describe what went wrong.
        /// </summary>
        public I18NDictionary   I18N               { get; } = I18N;

        /// <summary>
        /// The plausibility rules to apply.
        /// </summary>
        public ValidationRules  ValidationRules    { get; } = ValidationRules ?? ValidationRules.Default;

        /// <summary>
        /// Caller-pinned trusted keys for the CTR-EV evidence; null to fall back
        /// to the keys the record lists.
        /// </summary>
        public IReadOnlyList<DocumentPublicKey>? EVPublicKeys { get; } = EVPublicKeys;

        #endregion


        #region Process(Record)

        /// <summary>
        /// Resolve the references within a charge transparency record and verify
        /// every charging session in it.
        /// </summary>
        /// <param name="Record">A charge transparency record.</param>
        public ChargeTransparencyRecord Process(ChargeTransparencyRecord Record)
        {

            var energyMeters = EnergyMeterIndex.Of(Record);

            // A record that gives one meter two different sets of public keys
            // contradicts itself about the one thing a verification rests on.
            // Neither claim is taken: the meter is not found at all, and the
            // record says why.
            foreach (var meterId in energyMeters.ConflictingMeterIds)
                Record.AddError(
                    new Error(
                        I18N.GetMultilanguageText($"Conflicting public keys for energy meter '{meterId}' within the same charge transparency record!")
                    )
                );

            EnergyMeter? LookupMeter(String meterId)
                => energyMeters.Get(meterId);

            foreach (var chargingSession in Record.ChargingSessions)
            {

                #region Connect each measurement and reading back to its session

                foreach (var measurement in chargingSession.Measurements)
                {

                    measurement.ChargingSession = chargingSession;

                    MeasurementValue? previousValue = null;

                    foreach (var measurementValue in measurement.Values)
                    {

                        measurementValue.Measurement    = measurement;

                        // Some formats chain each reading to the one before it, so
                        // that removing a reading from the middle is detectable.
                        measurementValue.PreviousValue  = previousValue;
                        previousValue                   = measurementValue;

                    }

                }

                #endregion

                var verificationResult = Verify(chargingSession, LookupMeter);

                #region A valid signature still has to be a plausible reading

                // The cryptography can only say that the meter really reported
                // this. Whether a single charging session plausibly delivered
                // 2.1 MWh is a different question, and one an EV driver is
                // entitled to have raised on their behalf.
                if (verificationResult.Status == SessionVerificationResult.ValidSignature &&
                    IsImplausible(chargingSession))
                {

                    var warning = new Warning(
                                      I18N.GetMultilanguageText("InplausibleTotalEnergyMeasurementWarning"),
                                      ValidationRules.TotalEnergy?.Level ?? SeverityLevel.Low
                                  );

                    // Said once per record, however many sessions it applies to.
                    if (!Record.Warnings.Any(existing => JToken.DeepEquals(existing.ToJSON(), warning.ToJSON())))
                        Record.AddWarning(warning);

                    verificationResult.Status = SessionVerificationResult.InplausibleMeasurement;

                }

                #endregion

                chargingSession.VerificationResult = verificationResult;

                #region The CTR-EV evidence of the session, if any

                // Verified on the session and the record exactly as they were
                // read, so the EV signatures see the original EV fields. A
                // session that was not read from JSON carries no CTR-EV evidence.
                chargingSession.EVVerificationResult = chargingSession.SourceJSON is JObject sessionJSON
                                                           ? EVMeasurementVerification.VerifySessionEVData(
                                                                 sessionJSON,
                                                                 Record.SourceJSON ?? Record.ToJSON(),
                                                                 EVPublicKeys
                                                             )
                                                           : null;

                #endregion

            }

            Record.Status = Record.ChargingSessions.Count > 0 &&
                            Record.ChargingSessions.All(session => session.VerificationResult?.Status == SessionVerificationResult.ValidSignature)
                                ? SessionVerificationResult.ValidSignature
                                : Record.Status;

            return Record;

        }

        #endregion


        #region (private) IsImplausible      (ChargingSession)

        /// <summary>
        /// Whether the energy a charging session claims to have delivered is
        /// implausible.
        ///
        /// Only the total energy is judged, and only as the difference between
        /// the first and the last reading: that difference is what the EV driver
        /// is billed for, and it is the only number a plausibility rule can be
        /// stated about without knowing the meter's history. A negative
        /// difference is always implausible: a meter that ran backwards during a
        /// charging session did not deliver energy.
        ///
        /// The energy is either an "ENERGY_TOTAL" measurement, or — for the
        /// meters that sign several quantities at once, like BSM — the phenomenon
        /// that is the measurement's own value. Both are scaled by their power of
        /// ten before they are compared: a reading of 2100 at scale 3 is 2.1 MWh,
        /// not 2.1 kWh, and the rule is stated about energy, not about digits.
        /// </summary>
        /// <param name="ChargingSession">A charging session.</param>
        private Boolean IsImplausible(ChargingSession ChargingSession)
        {

            foreach (var measurement in ChargingSession.Measurements)
            {

                if (measurement.Values.Count < 2)
                    continue;

                var firstValue = measurement.Values[0];
                var lastValue  = measurement.Values[^1];

                Decimal? energyKWh = null;

                if (measurement.Name == "ENERGY_TOTAL")
                {

                    // The flag is what says the values are scaled already; the two
                    // contexts stay as a fallback for records built elsewhere.
                    var normalized = measurement.AlreadyScaled == true ||
                                     ChargingSession.JSONLDContext.Contains(EDL40Format.SessionContext) ||
                                     ChargingSession.JSONLDContext.Contains(PCDFFormat.SessionContext);

                    energyKWh = EnergyInKWh(
                                    lastValue.Value - firstValue.Value,
                                    measurement.Unit,
                                    normalized ? 0 : measurement.Scale,
                                    measurement.UnitEncoded
                                );

                }

                else if (measurement.Phenomena.FirstOrDefault(phenomenon => phenomenon.Value == "value" ||
                                                                             phenomenon.Name  == "Real Energy Imported") is Phenomenon energy)
                {

                    var defaultScale = energy.Scale ?? 0;

                    // A BSM snapshot carries the scale of its own reading.
                    var firstKWh = EnergyInKWh(firstValue.Value,
                                               energy.Unit,
                                               firstValue is BSMMeasurementValue firstSnapshot ? firstSnapshot.RCRScale : defaultScale,
                                               energy.UnitEncoded);

                    var lastKWh  = EnergyInKWh(lastValue.Value,
                                               energy.Unit,
                                               lastValue  is BSMMeasurementValue lastSnapshot  ? lastSnapshot.RCRScale  : defaultScale,
                                               energy.UnitEncoded);

                    if (firstKWh.HasValue && lastKWh.HasValue)
                        energyKWh = lastKWh.Value - firstKWh.Value;

                }

                if (energyKWh.HasValue &&
                   (energyKWh.Value < 0 || ValidationRules.TotalEnergy?.IsViolatedBy(energyKWh.Value) == true))
                {
                    return true;
                }

            }

            return false;

        }

        #endregion

        #region (private, static) EnergyInKWh(Value, Unit, Scale, UnitEncoded)

        /// <summary>
        /// An amount of energy in kWh, or null when its unit is unknown or the
        /// amount cannot be represented.
        ///
        /// A rule stated in kWh must never be compared against a number whose
        /// unit is unknown: that is how a perfectly ordinary charging session
        /// gets flagged as impossible, or an impossible one waved through. Where
        /// the unit's name says nothing, the DLMS/COSEM code 30 (watt hours)
        /// still does.
        /// </summary>
        /// <param name="Value">The amount, before scaling.</param>
        /// <param name="Unit">Its unit: "Wh", "kWh", "MWh" or "mWh".</param>
        /// <param name="Scale">The power of ten the amount is scaled by.</param>
        /// <param name="UnitEncoded">The DLMS/COSEM unit code, when known.</param>
        private static Decimal? EnergyInKWh(Decimal  Value,
                                            String?  Unit,
                                            Int32    Scale,
                                            UInt16?  UnitEncoded)
        {

            var exponent = EnergyValidationRule.ExponentToKWh(Unit);

            if (exponent is null)
            {

                if (UnitEncoded != 30)
                    return null;

                exponent = -3;

            }

            return EnergyValidationRule.ScaleByPowerOfTen(Value, exponent.Value + Scale);

        }

        #endregion

        #region (private) Verify             (ChargingSession, LookupMeter)

        /// <summary>
        /// Verify one charging session with the method its "@context" names.
        /// </summary>
        /// <param name="ChargingSession">A charging session.</param>
        /// <param name="LookupMeter">How to find the energy meter that carries the public key.</param>
        private SessionCryptoResult Verify(ChargingSession              ChargingSession,
                                           Func<String, EnergyMeter?>   LookupMeter)
        {

            ACrypt? method = null;

            foreach (var context in ChargingSession.JSONLDContext)
                switch (context)
                {

                    case AlfenFormat.SessionContext:
                        method = new AlfenCrypt01(I18N, LookupMeter);
                        break;

                    case OCMFFormat.SessionContext:
                        method = new OCMFCrypt01(I18N, LookupMeter);
                        break;

                    case EDL40Format.SessionContext:
                        method = new EDL40Crypt01(I18N, LookupMeter);
                        break;

                    case BSMFormat.SessionContext:
                        method = new BSMCrypt01(I18N, LookupMeter);
                        break;

                    case EMHCrypt01.SessionContext:
                        method = new EMHCrypt01(I18N, LookupMeter);
                        break;

                    case GDFCrypt01.SessionContext:
                        method = new GDFCrypt01(I18N, LookupMeter);
                        break;

                    case MennekesFormat.SessionContext:
                        method = new MennekesCrypt01(I18N, LookupMeter);
                        break;

                    case ChargePointFormat.SessionContext:
                        method = new ChargePointCrypt01(I18N, LookupMeter);
                        break;

                    case PCDFFormat.SessionContext:
                        method = new PCDFCrypt01(I18N, LookupMeter);
                        break;

                }

            if (method is null)
                return new SessionCryptoResult(
                           SessionVerificationResult.UnknownSessionFormat,
                           I18N.GetMultilanguageText("UnknownOrInvalidChargingSessionFormat")
                       );

            try
            {
                return method.VerifyChargingSession(ChargingSession);
            }
            catch (Exception exception)
            {
                return new SessionCryptoResult(
                           SessionVerificationResult.InvalidSignature,
                           I18N.GetMultilanguageText("Verification_UnexpectedError"),
                           Exception: exception
                       );
            }

        }

        #endregion


    }

}
