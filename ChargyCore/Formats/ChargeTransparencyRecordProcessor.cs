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

using cloud.charging.open.chargy.Audit;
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
    /// <param name="DCCTrust">
    /// What to trust about the calibration certificates of the energy meters. Null
    /// verifies them without trusting any laboratory; <see cref="DCCTrustPolicy.Disabled"/>
    /// ignores them.
    /// </param>
    public class ChargeTransparencyRecordProcessor(I18NDictionary                     I18N,
                                                   ValidationRules?                   ValidationRules   = null,
                                                   IReadOnlyList<DocumentPublicKey>?  EVPublicKeys      = null,
                                                   DCCTrustPolicy?                    DCCTrust          = null)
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

        /// <summary>
        /// What to trust about the calibration certificates of the energy meters.
        /// </summary>
        public DCCTrustPolicy   DCCTrust           { get; } = DCCTrust ?? DCCTrustPolicy.Empty;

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

                // Only what follows decides about the session.
                var verifiedBy = chargingSession.VerifiedBy;
                verifiedBy.Clear();
                verifiedBy.Add(VerifierSource.RecordProcessor);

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

                #region Entries of the record that are no readings

                // They were skipped when the record was read, so nothing verified them,
                // but they still stand between the readings of the JSON that is shown.
                if (verificationResult.Status == SessionVerificationResult.ValidSignature &&
                    chargingSession.HasUnreadableMeasurements)
                {

                    verificationResult.Status = SessionVerificationResult.InvalidMeasurement;

                    verificationResult.AddError(
                        new Error(
                            I18N.GetMultilanguageText("Verification_SignatureMismatch"),
                            SeverityLevel.High,
                            "Verification_SignatureMismatch"
                        )
                    );

                }

                #endregion

                #region Valid signatures on curves that are too short today

                // On the session, not the record: the result of the check is the same,
                // and the counters of a verification report cover the warnings of the record.
                if (SessionDimensions.OutdatedSignatureAlgorithms(chargingSession) is { Count: > 0 } outdated)
                    verificationResult.AddWarning(
                        new Warning(
                            I18N.GetMultilanguageText("Verification_OutdatedCryptography"),
                            SeverityLevel.Medium,
                            "Verification_OutdatedCryptography",
                            String.Join(", ", outdated)
                        )
                    );

                #endregion

                #region An ISA-EDL40 transaction without its signed end

                if (SessionDimensions.UnfinishedISATransaction(chargingSession) is { } lastDocument)
                    verificationResult.AddWarning(
                        new Warning(
                            I18N.GetMultilanguageText("Verification_TransactionNotCompleted"),
                            SeverityLevel.Medium,
                            "Verification_TransactionNotCompleted",
                            lastDocument
                        )
                    );

                #endregion

                var signatureStatus = verificationResult.Status;
                var energy = AssessEnergy(chargingSession);

                #region A valid signature still has to be a plausible reading

                // The cryptography can only say that the meter really reported
                // this. Whether a single charging session plausibly delivered
                // 2.1 MWh is a different question, and one an EV driver is
                // entitled to have raised on their behalf.
                if (verificationResult.Status == SessionVerificationResult.ValidSignature &&
                    energy.Any(item => item.Decision.Result == "implausible"))
                {

                    var warning = new Warning(
                                      I18N.GetMultilanguageText("InplausibleTotalEnergyMeasurementWarning"),
                                      ValidationRules.TotalEnergy?.Level ?? SeverityLevel.Low
                                  );

                    // Said once per record, however many sessions it applies to. One that the
                    // file states is an earlier finding and no reason to withhold this one,
                    // and ChargyCore.TS counts both.
                    if (!Record.Warnings.Any(existing => !existing.IsStated && JToken.DeepEquals(existing.ToJSON(), warning.ToJSON())))
                        Record.AddWarning(warning);

                    verificationResult.Status = SessionVerificationResult.InplausibleMeasurement;

                }

                #endregion

                chargingSession.VerificationResult = verificationResult;

                #region The calibration certificates and the CTR-EV evidence of the session, if any

                // Verified on the session and the record exactly as they were
                // read, so the EV signatures see the original EV fields. A
                // session that was not read from JSON carries no CTR-EV evidence, but
                // its energy meter may still have a certificate that was supplied with it.
                var evidenceJSON = chargingSession.SourceJSON as JObject ??
                                   (DCCTrust.Certificates is { Count: > 0 } ? chargingSession.ToJSON() : null);
                var documentJSON = evidenceJSON is null ? null : Record.SourceJSON ?? Record.ToJSON();

                if (evidenceJSON is not null)
                {
                    verifiedBy.Add(VerifierSource.EVMeasurements);
                    if (!DCCTrust.IsDisabled)
                        verifiedBy.UnionWith(VerifierSource.CalibrationCertificates);
                }

                chargingSession.EVVerificationResult = evidenceJSON is not null
                                                           ? EVMeasurementVerification.VerifySessionEVData(
                                                                 evidenceJSON,
                                                                 documentJSON!,
                                                                 EVPublicKeys,
                                                                 DCC: DCCTrust.IsDisabled
                                                                          ? null
                                                                          : DCCVerification.VerifySession(evidenceJSON, documentJSON!, DCCTrust, ValidationRules.EnergyBalance)
                                                             )
                                                           : null;

                verifiedBy.Add(VerifierSource.SessionDimensions);
                chargingSession.Dimensions = SessionDimensions.Evaluate(chargingSession, signatureStatus, energyMeters.ConflictingMeterIds, energy);

                #endregion

            }

            Record.Status = Record.ChargingSessions.Count > 0 &&
                            Record.ChargingSessions.All(session => session.VerificationResult?.Status == SessionVerificationResult.ValidSignature)
                                ? SessionVerificationResult.ValidSignature
                                : Record.Status;

            return Record;

        }

        #endregion


        private IReadOnlyList<RegisterAssessment> AssessEnergy(ChargingSession session)
        {
            var rule = ValidationRules.TotalEnergy;
            var threshold = rule is null ? null : EnergyQuantities.StationEnergyJoules(
                ExactDecimal.From(rule.Threshold), rule.Unit, 0);
            var context = new JObject { ["@context"] = session.JSONLDContext.FirstOrDefault() };
            var results = new List<RegisterAssessment>();
            for (var index = 0; index < session.Measurements.Count; index++)
            {
                session.VerifiedBy.Add(VerifierSource.EnergyQuantities);
                var measurement = session.Measurements[index].SourceJSON
                                  ?? session.Measurements[index].ToJSON();
                if (EnergyQuantities.StationEnergyDirection(measurement) is not { } direction)
                    continue;

                var delta = EnergyQuantities.StationDeltaEnergy(context, measurement);
                var decision = direction == "charge" && delta.Joules is { } joules
                    ? EnergyQuantities.AssessImportLimit(joules, rule?.Operator.AsText(), threshold)
                    : new EnergyDecision("not-evaluated", delta.Issue ?? "ENERGY_EXPORT", null);
                results.Add(new(index, direction, delta, decision));
            }
            return results;
        }

        #region (private) Verify             (ChargingSession, LookupMeter)

        /// <summary>
        /// Verify one charging session with the method its "@context" names.
        /// </summary>
        /// <param name="ChargingSession">A charging session.</param>
        /// <param name="LookupMeter">How to find the energy meter that carries the public key.</param>
        private SessionCryptoResult Verify(ChargingSession              ChargingSession,
                                           Func<String, EnergyMeter?>   LookupMeter)
        {

            ACrypt?                method  = null;
            IReadOnlyList<String>  sources = [];

            foreach (var context in ChargingSession.JSONLDContext)
                switch (context)
                {

                    case AlfenFormat.SessionContext:
                        method = new AlfenCrypt01(I18N, LookupMeter);
                        sources = [ VerifierSource.Alfen ];
                        break;

                    case OCMFFormat.SessionContext:
                        method = new OCMFCrypt01(I18N, LookupMeter);
                        sources = VerifierSource.OCMFSession;
                        break;

                    case EDL40Format.SessionContext:
                        method = new EDL40Crypt01(I18N, LookupMeter);
                        sources = [ VerifierSource.EDL40 ];
                        break;

                    case BSMFormat.SessionContext:
                        method = new BSMCrypt01(I18N, LookupMeter);
                        sources = [ VerifierSource.BSM ];
                        break;

                    case EMHCrypt01.EDLXMLSessionContext:
                    case EMHCrypt01.SessionContext:
                        method = new EMHCrypt01(I18N, LookupMeter);
                        sources = [ VerifierSource.EMH ];
                        break;

                    case GDFCrypt01.SessionContext:
                        method = new GDFCrypt01(I18N, LookupMeter);
                        sources = [ VerifierSource.GDF ];
                        break;

                    case MennekesFormat.SessionContext:
                        method = new MennekesCrypt01(I18N, LookupMeter);
                        sources = [ VerifierSource.Mennekes ];
                        break;

                    case ChargePointFormat.SessionContext:
                        method = new ChargePointCrypt01(I18N, LookupMeter);
                        sources = [ VerifierSource.ChargePoint ];
                        break;

                    case PCDFFormat.SessionContext:
                        method = new PCDFCrypt01(I18N, LookupMeter);
                        sources = [ VerifierSource.PCDF ];
                        break;

                }

            if (method is null)
                return new SessionCryptoResult(
                           SessionVerificationResult.UnknownSessionFormat,
                           I18N.GetMultilanguageText("UnknownOrInvalidChargingSessionFormat")
                       );

            ChargingSession.VerifiedBy.UnionWith(sources);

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
