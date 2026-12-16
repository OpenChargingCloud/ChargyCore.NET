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

using System.Text.RegularExpressions;

using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.Crypto;

#endregion

namespace cloud.charging.open.chargy.EV
{

    /// <summary>
    /// The CTR-EV JCS signature policy, version 1.
    ///
    /// The mathematics of a signature is the same as for any other document
    /// signature. On top of it, a CTR-EV receipt is authorized only when its
    /// signature covers every required field and a signature context naming
    /// the session (and the series), and when a unique trusted key of the
    /// expected issuer, permitted for exactly this kind of receipt, made it.
    /// The status a signature reports is always the mathematics; the
    /// authorization is reported next to it.
    /// </summary>
    public static partial class EVSignaturePolicy
    {

        #region Data

        /// <summary>
        /// The certificate roles a vehicle key may have.
        /// </summary>
        public static readonly IReadOnlySet<String> VehicleRoles = new HashSet<String>(StringComparer.Ordinal) {
            "iso15118-20-vehicle", "iso15118-2-contract", "iso15118-20-contract", "oem-measurement", "ephemeral-delegated"
        };

        [GeneratedRegex(@"-SHA(256|384|512)$")]
        private static partial Regex HashSuffix();

        #endregion


        #region CreateEVSignatureContext(Receipt, Session, Series = null)

        /// <summary>
        /// The signature context to place on a receipt before signing its JCS
        /// representation: { version: 1, receipt, sessionId, electricVehicleId?,
        /// chargingStationId?, seriesHash? }.
        /// </summary>
        /// <param name="Receipt">The kind of receipt.</param>
        /// <param name="Session">The charging session, as JSON; its "@id", "electricVehicleId" and "chargingStationId" are used.</param>
        /// <param name="Series">The EV measurement or clock comparison series the receipt belongs to.</param>
        public static JObject CreateEVSignatureContext(EVReceipt  Receipt,
                                                       JObject    Session,
                                                       JObject?   Series   = null)
        {

            var context = new JObject(
                              new JProperty("version",  1),
                              new JProperty("receipt",  Receipt.AsText())
                          );

            if (Session.Property("@id") is JProperty id)
                context.Add("sessionId", id.Value.DeepClone());

            if (Session.Property("electricVehicleId") is JProperty electricVehicleId)
                context.Add("electricVehicleId", electricVehicleId.Value.DeepClone());

            if (Session.Property("chargingStationId") is JProperty chargingStationId)
                context.Add("chargingStationId", chargingStationId.Value.DeepClone());

            if (Series is not null)
                context.Add("seriesHash", DocumentSignatures.ComputeCanonicalObjectHash(Series, [ "values", "verificationResult", "evVerificationResult" ]));

            return context;

        }

        #endregion

        #region VerifyEVSignatures(Object, Document, Property, Pins, Policy, Primary = null)

        /// <summary>
        /// Verify the signatures of a CTR-EV receipt and assess their authority.
        /// </summary>
        /// <param name="Object">The signed receipt.</param>
        /// <param name="Document">The charge transparency record it is part of.</param>
        /// <param name="Property">"signatures" or "stationCountersignatures".</param>
        /// <param name="Pins">Caller-supplied trusted keys; null to fall back to the keys the document lists.</param>
        /// <param name="Policy">What the receipt has to satisfy.</param>
        /// <param name="Primary">For station countersignatures: the verification of the EV signatures they countersign.</param>
        public static EVSignaturesResult VerifyEVSignatures(JObject                            Object,
                                                            JObject                            Document,
                                                            String                             Property,
                                                            IReadOnlyList<DocumentPublicKey>?  Pins,
                                                            EVReceiptPolicy                    Policy,
                                                            EVSignaturesResult?                Primary   = null)
        {

            if (Object[Property] is not JArray entries || entries.Count == 0)
                return EVSignaturesResult.Unsigned;

            var counter          = Property == "stationCountersignatures";
            var party            = counter ? "chargingStation" : Policy.Issuer;
            var usage            = counter ? "countersignEV"   : Policy.Receipt.KeyUsage();
            var subjectToken     = party == "chargingStation"
                                       ? Policy.Context?["chargingStationId"]
                                       : Policy.Context?["electricVehicleId"];
            var expectedSubject  = EVJSON.Str(subjectToken);

            var allowed          = new HashSet<String>(StringComparer.Ordinal) { Property, "result", "verificationResult" };

            if (!counter)
                allowed.Add("stationCountersignatures");

            if (Policy.Receipt == EVReceipt.ScheduledReading)
            {
                allowed.Add("acknowledgement");
                allowed.Add("fulfillment");
            }

            var assessments      = new List<EVSignatureAssessment>();
            var signatures       = new List<DocumentSignatureResult>();

            for (var index = 0; index < entries.Count; index++)
            {

                var entry              = entries[index];
                var signature          = entry as JObject;
                var id                 = signature?["keyId"];
                var keyId              = EVJSON.Str(id);

                var source = EVDualCTRMerge.SourceOf(entry, Document);
                var embedded = DocumentSignatures.CollectDocumentPublicKeys(source);
                var generation = DocumentSignatures.DocumentKeyIdGeneration(source);
                var issuerLocations = PartyLocations(source, party, subjectToken);
                var pinned             = Pins?.Where(key => key.Id is null ? DocumentSignatures.MatchesDocumentKey(key, keyId, generation) : key.Id == keyId).ToArray() ?? [];
                var listed             = embedded.Where(key => DocumentSignatures.MatchesDocumentKey(key, keyId, generation)).ToArray();
                IReadOnlyList<DocumentPublicKey> keys = Pins is null
                                                            ? listed
                                                            : pinned;

                var math               = DocumentSignatures.VerifyDocumentSignature(Object, entry, index, keys, generation, Property);
                var excluded           = math.ExcludedProperties ?? [];
                var coveredProperties  = Object.Properties().Select(property => property.Name).Where(name => !excluded.Contains(name)).ToArray();
                var findings           = new List<EVFinding>();
                var mathValid          = math.Status == DocumentSignatureStatus.ValidSignature;

                if (excluded.Any(name => !allowed.Contains(name)) ||
                    Policy.Receipt.RequiredProperties().Any(name => EVJSON.IsNullish(Object[name])) ||
                    (counter && (Object["signatures"] is not JArray primarySignatures || primarySignatures.Count == 0)))
                {
                    findings.Add(EVFinding.Error("EV_SIGNATURE_INCOMPLETE_COVERAGE", "The receipt lacks required signed evidence or excludes a payload field."));
                }

                if (counter && Primary?.Status != DocumentSignaturesStatus.AllValid)
                    findings.Add(EVFinding.Error("EV_COUNTERSIGNATURE_PRIMARY_INVALID", "The underlying EV signatures could not be verified."));

                else if (counter && Primary?.Assessments.Any(assessment => assessment.Authorization != EVSignatureAuthorization.Authorized) == true)
                    findings.Add(EVFinding.Warning("EV_COUNTERSIGNATURE_PRIMARY_UNAUTHORIZED", "EV signing authority for the countersigned receipt is unproven."));

                var scope              = Object["signatureContext"] as JObject;
                var sessionId          = EVJSON.Str(Policy.Context?["sessionId"]);
                var contextBound       = mathValid &&
                                         sessionId is not null && sessionId.Length > 0 &&
                                         scope is not null && coveredProperties.Contains("signatureContext") &&
                                         DocumentSignatures.ComputeCanonicalObjectHash(scope, []) == DocumentSignatures.ComputeCanonicalObjectHash(Policy.Context!, []);

                if (!contextBound)
                    findings.Add(new EVFinding("EV_SIGNATURE_CONTEXT_UNBOUND",
                                               EVJSON.Has(Object, "signatureContext") && Policy.Context is not null ? EVFindingSeverity.Error : EVFindingSeverity.Warning,
                                               "The signed receipt context is absent, unavailable or inconsistent with the session or series."));

                if (Policy.ReferencesValid == false)
                    findings.Add(EVFinding.Error("EV_SIGNATURE_REFERENCE_CONFLICT", "The receipt's entity references do not resolve uniquely in this session."));

                if (issuerLocations.Count > 1)
                    findings.Add(EVFinding.Error("EV_SIGNATURE_AMBIGUOUS_ISSUER", "Duplicate issuer at " + String.Join(", ", issuerLocations)));

                var candidates         = pinned.Concat(listed).ToArray();
                var fingerprints       = candidates.Select(DocumentSignatures.DocumentKeyFingerprint).ToHashSet();
                var subjects           = candidates.Where(key => key.Subject         is not null).Select(key => key.Subject!).        ToHashSet(StringComparer.Ordinal);
                var roles              = candidates.Where(key => key.CertificateRole is not null).Select(key => key.CertificateRole!).ToHashSet(StringComparer.Ordinal);
                var ambiguous          = math.Status == DocumentSignatureStatus.AmbiguousPublicKey || pinned.Length > 1 || fingerprints.Count > 1 || subjects.Count > 1 || roles.Count > 1;

                if (ambiguous)
                    findings.Add(EVFinding.Error("EV_SIGNATURE_AMBIGUOUS_KEY",
                                                 "Conflicting key claims: " +
                                                 String.Join(", ", pinned.Select(key => "caller[" + IndexOf(Pins!, key) + "]").
                                                                          Concat(listed.Select(key => key.Source ?? "")))));

                var pinnedKey          = pinned.FirstOrDefault();
                var issuerBound        = mathValid && !ambiguous && issuerLocations.Count <= 1 &&
                                         expectedSubject is not null && expectedSubject.Length > 0 &&
                                         pinnedKey?.Subject == expectedSubject;

                if (!issuerBound)
                    findings.Add(new EVFinding("EV_SIGNATURE_ISSUER_UNBOUND",
                                               pinnedKey?.Subject is not null && !EVJSON.IsNullish(subjectToken) && pinnedKey.Subject != expectedSubject
                                                   ? EVFindingSeverity.Error
                                                   : EVFindingSeverity.Warning,
                                               "No unique trusted key binds this signature to the expected issuer."));

                if (pinnedKey is not null)
                {

                    var roleOK          = party == "chargingStation"
                                              ? pinnedKey.CertificateRole == "station"
                                              : party == "electricVehicle" && VehicleRoles.Contains(pinnedKey.CertificateRole ?? "");

                    var signerRole      = signature?.Property("signerRole")?.Value;
                    var roleClaimOK     = signerRole is null ||
                                          EVJSON.Str(signerRole) == party ||
                                          (party == "electricVehicle" && EVJSON.Str(signerRole) == "vehicle");

                    var algorithm       = math.Algorithm is not null ? HashSuffix().Replace(math.Algorithm, "") : null;
                    var claimedRole     = signature?.Property("certificateRole")?.Value;

                    if (!roleOK ||
                        !pinnedKey.KeyUsage.Contains(usage) ||
                        !roleClaimOK ||
                        algorithm != pinnedKey.Algorithm ||
                        (claimedRole is not null && !(claimedRole.Type == JTokenType.String && EVJSON.Str(claimedRole) == pinnedKey.CertificateRole)) ||
                        (!counter && Policy.MeterId     is not null && pinnedKey.EnergyMeterIds is not null && !pinnedKey.EnergyMeterIds.Contains(Policy.MeterId)) ||
                        (!counter && Policy.MeterKeyIds is not null && !Policy.MeterKeyIds.Contains(math.KeyId ?? "")))
                    {
                        findings.Add(EVFinding.Error("EV_SIGNATURE_KEY_NOT_AUTHORIZED", "The trusted key does not permit this algorithm, role, meter or receipt usage."));
                    }

                }

                var authorization      = !mathValid || findings.Any(finding => finding.Severity == EVFindingSeverity.Error)
                                             ? EVSignatureAuthorization.Rejected
                                             : findings.Count > 0
                                                   ? EVSignatureAuthorization.Unproven
                                                   : EVSignatureAuthorization.Authorized;

                assessments.Add(new EVSignatureAssessment(index, coveredProperties, contextBound, issuerBound, authorization, findings));
                signatures. Add(math);
                Audit.ReplayFacts.Receipts.AddOrUpdate(math, new(Policy.Receipt.AsText(), counter ? "stationCountersignature" : party,
                    expectedSubject, Object[Policy.Receipt == EVReceipt.ScheduledReading ? "issuedAt" : "timestamp"]?.DeepClone()));

            }

            var validCount = signatures.Count(signature => signature.Status == DocumentSignatureStatus.ValidSignature);

            return new EVSignaturesResult(
                       validCount == signatures.Count
                           ? DocumentSignaturesStatus.AllValid
                           : validCount > 0
                                 ? DocumentSignaturesStatus.SomeValid
                                 : DocumentSignaturesStatus.NoneValid,
                       signatures,
                       assessments
                   );

        }

        #endregion

        #region RecordEVSignatureFindings(Findings, params Results)

        /// <summary>
        /// Add the findings of every assessment of the given results.
        /// </summary>
        /// <param name="Findings">The findings to add to.</param>
        /// <param name="Results">Signature verification results.</param>
        public static void RecordEVSignatureFindings(List<EVFinding>               Findings,
                                                     params EVSignaturesResult?[]  Results)
        {
            foreach (var result in Results)
                foreach (var assessment in result?.Assessments ?? [])
                    Findings.AddRange(assessment.Findings);
        }

        #endregion


        #region (private) PartyLocations(Document, Party, Id)

        private static List<String> PartyLocations(JObject Document, String Party, JToken? Id)
        {

            var paths = new List<String>();

            if (EVJSON.IsNullish(Id) || Party == "unknown")
                return paths;

            if (EVJSON.StrictEquals((Document[Party] as JObject)?["@id"], Id))
                paths.Add(Party);

            var collection = Party == "electricVehicle" ? "electricVehicles" : "chargingStations";

            if (Document[collection] is JArray entities)
                for (var index = 0; index < entities.Count; index++)
                    if (EVJSON.StrictEquals((entities[index] as JObject)?["@id"], Id))
                        paths.Add(collection + "[" + index + "]");

            return paths;

        }

        #endregion

        #region (private) IndexOf(Keys, Key)

        private static Int32 IndexOf(IReadOnlyList<DocumentPublicKey> Keys, DocumentPublicKey Key)
        {
            for (var i = 0; i < Keys.Count; i++)
                if (ReferenceEquals(Keys[i], Key))
                    return i;
            return -1;
        }

        #endregion

    }

}
