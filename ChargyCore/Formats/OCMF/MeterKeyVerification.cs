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

namespace cloud.charging.open.chargy.Formats.OCMF
{

    /// <summary>
    /// Verify the original OCMF readings of a charging session with a meter key
    /// an authorized caller vouches for — one a roaming network attests for the
    /// EVSE, rather than the one the charge transparency file brought along.
    ///
    /// ChargyCore has no dependency on such a network: the caller verifies its
    /// own trust evidence and hands over a <see cref="MeterKeyBinding"/>. What is
    /// checked here is the readings: every original document is read anew with
    /// exactly that key, its signed meter and EVSE are compared with the binding,
    /// and what the session displays with what the documents say. Validation
    /// results the session already carries are not looked at, and nothing signed
    /// is changed.
    ///
    /// Key identities are compared using the canonical profile-specific
    /// SubjectPublicKeyInfo.
    /// </summary>
    public static class MeterKeyVerification
    {

        #region Data

        /// <summary>
        /// The key type the pilot handles.
        /// </summary>
        public const String PilotAlgorithm = "ECDSA-secp256r1";

        #endregion


        #region ReadOCMFSessionMaterial      (Session)

        /// <summary>
        /// The original OCMF documents of a charging session, and the keys its
        /// container brought along — read from the documents themselves, never
        /// from validation results the session carries.
        /// </summary>
        /// <param name="Session">A charging session read from OCMF documents.</param>
        /// <exception cref="ArgumentException">When a reading has no original document, a container key is not explicitly encoded, or the readings are not of exactly one meter.</exception>
        public static OCMFSessionMaterial ReadOCMFSessionMaterial(ChargingSession Session)

            => ReadOCMFSessionMaterial(ReadingsOf(Session));

        #endregion

        #region VerifyOCMFSessionWithMeterKey(Session, Binding, Now = null, I18N = null, CancellationToken = default)

        /// <summary>
        /// Read every original OCMF document of a charging session anew with the
        /// key the caller vouches for, and say how its readings came out.
        /// </summary>
        /// <param name="Session">A charging session read from OCMF documents.</param>
        /// <param name="Binding">The key, bound to the EVSE and the meter.</param>
        /// <param name="Now">The clock the binding's validity is checked against.</param>
        /// <param name="I18N">The dictionary the documents are read with.</param>
        /// <param name="CancellationToken">Cancels the check; its results are then discarded.</param>
        /// <exception cref="OperationCanceledException">When the check was cancelled.</exception>
        public static BoundOCMFResult VerifyOCMFSessionWithMeterKey(ChargingSession         Session,
                                                                    MeterKeyBinding         Binding,
                                                                    Func<DateTimeOffset>?   Now                = null,
                                                                    I18NDictionary?         I18N               = null,
                                                                    CancellationToken       CancellationToken  = default)

            => Verify(
                   Session.EVSEId,
                   ReadingsOf(Session),
                   Binding,
                   Now ?? (() => DateTimeOffset.UtcNow),
                   I18N ?? I18NDictionary.Default(),
                   CancellationToken
               );

        #endregion

        #region VerifyHistoricalOCMFSession  (Session, Bindings, Now = null, I18N = null, CancellationToken = default)

        /// <summary>
        /// Verify every original OCMF document of a charging session once, with
        /// the one key the caller vouches for at the times of its readings.
        ///
        /// Different documents may have been signed with different keys — a meter
        /// whose key was replaced between start and end — but one document never
        /// silently switches keys between its readings, and every reading needs
        /// exactly one binding that covers its time.
        /// </summary>
        /// <param name="Session">A charging session read from OCMF documents.</param>
        /// <param name="Bindings">Historical bindings, each covering the reading times it names.</param>
        /// <param name="Now">The clock the bindings' validity is checked against.</param>
        /// <param name="I18N">The dictionary the documents are read with.</param>
        /// <param name="CancellationToken">Cancels the check; its results are then discarded.</param>
        /// <exception cref="ArgumentException">When a reading is covered by no binding or by more than one, or a document's readings by different keys.</exception>
        /// <exception cref="OperationCanceledException">When the check was cancelled.</exception>
        public static HistoricalOCMFResult VerifyHistoricalOCMFSession(ChargingSession               Session,
                                                                       IEnumerable<MeterKeyBinding>  Bindings,
                                                                       Func<DateTimeOffset>?         Now                = null,
                                                                       I18NDictionary?               I18N               = null,
                                                                       CancellationToken             CancellationToken  = default)
        {

            var readings  = ReadingsOf(Session);
            var material  = ReadOCMFSessionMaterial(readings);
            var bindings  = Bindings.ToArray();
            var checks    = new List<BoundOCMFResult>();

            foreach (var raw in material.Documents)
            {

                CancellationToken.ThrowIfCancellationRequested();

                var ofDocument  = readings.Where(reading => reading.Raw == raw).ToArray();
                var times       = ofDocument.Select(reading => reading.Instant ?? throw new ArgumentException("Each original reading needs exactly one explicitly authorized historical binding", nameof(Bindings))).
                                             ToArray();

                var selected    = times.Select(time => {

                                      var candidates = bindings.Where(binding => binding.Evidence.Association == MeterKeyAssociation.HistoricalAttestation &&
                                                                                 binding.Evidence.MeasurementTimes?.Contains(time) == true).
                                                                ToArray();

                                      if (candidates.Length != 1)
                                          throw new ArgumentException("Each original reading needs exactly one explicitly authorized historical binding", nameof(Bindings));

                                      return candidates[0];

                                  }).ToArray();

                var binding     = selected.FirstOrDefault();

                if (binding is null || selected.Any(other => other.Key.CanonicalId   != binding.Key.CanonicalId ||
                                                             other.EVSEId            != binding.EVSEId            ||
                                                             other.MeterSerialNumber != binding.MeterSerialNumber))
                {
                    throw new ArgumentException("One original signed document cannot silently switch meter keys between readings", nameof(Bindings));
                }

                var combined    = binding with {
                                      Evidence = binding.Evidence with {
                                                     MeasurementTimes  = times,
                                                     VerifiedAt        = selected.Max(item => item.Evidence.VerifiedAt),
                                                     ValidUntil        = selected.Min(item => item.Evidence.ValidUntil)
                                                 }
                                  };

                checks.Add(
                    Verify(
                        Session.EVSEId,
                        ofDocument,
                        combined,
                        Now ?? (() => DateTimeOffset.UtcNow),
                        I18N ?? I18NDictionary.Default(),
                        CancellationToken
                    )
                );

            }

            return new HistoricalOCMFResult(checks);

        }

        #endregion


        #region (internal) Reading / ReadingsOf(Session)

        /// <summary>
        /// One reading of a charging session as the session shows it, with the
        /// measurement it belongs to.
        ///
        /// The readings of a record that was written out and read again are no
        /// <see cref="OCMFMeasurementValue"/>s, but they still carry their original
        /// documents, and what they show is what the JSON says.
        /// </summary>
        /// <param name="Measurement">The measurement the reading belongs to.</param>
        /// <param name="Value">The reading, or null for an entry of the record that could not be read as one.</param>
        /// <param name="Shown">The reading as the record shows it.</param>
        internal readonly record struct Reading(Measurement        Measurement,
                                                MeasurementValue?  Value,
                                                JObject            Shown)
        {

            /// <summary>
            /// The reading as an OCMF one, when a format parser produced it.
            /// </summary>
            public OCMFMeasurementValue? OCMF
                => Value as OCMFMeasurementValue;

            private JObject? DocumentJSON
                => (Value?.FormatProperties?["ocmfDocument"] ?? Shown["ocmfDocument"]) as JObject;

            /// <summary>
            /// The original signed document, when the reading has one.
            /// </summary>
            public String? Raw
                => (OCMF is not null
                        ? OCMF.Document.Raw
                        : SignedReadings.TextOf(DocumentJSON?["raw"])) is { Length: > 0 } raw
                              ? raw
                              : null;

            /// <summary>
            /// The time the reading shows, when it is one an authorization can cover.
            /// </summary>
            public DateTimeOffset? Instant
            {
                get
                {
                    try
                    {
                        return SignedReadings.TextOf(Shown["timestamp"]) is String timestamp &&
                               ChargyLib.ParseUTC(timestamp) is var instant && instant >= DateTimeOffset.UnixEpoch
                                   ? instant
                                   : null;
                    }
                    catch (FormatException)
                    {
                        return null;
                    }
                }
            }

            /// <summary>
            /// The key the container brought along for the document, and its encoding.
            /// </summary>
            /// <exception cref="ArgumentException">When the record states a key that is no text.</exception>
            public (String Value, String? Encoding)? ContainerKey
            {
                get
                {

                    if (OCMF is not null)
                        return OCMF.Document.PublicKey is String typed
                                   ? (typed, OCMF.Document.PublicKeyEncoding)
                                   : null;

                    if (DocumentJSON?.Property("publicKey")?.Value is not JToken stated)
                        return null;

                    var key = stated is JObject structured
                                  ? (SignedReadings.TextOf(structured["value"]), SignedReadings.TextOf(structured["encoding"]))
                                  : (SignedReadings.TextOf(stated),              SignedReadings.TextOf(DocumentJSON["publicKeyEncoding"]));

                    return key.Item1 is String value
                               ? (value, key.Item2)
                               : throw new ArgumentException("An explicitly encoded container key is required");

                }
            }

        }

        /// <summary>
        /// All readings a charging session shows, including the entries of a record
        /// that could not be read: what stands between two readings is not skipped.
        /// </summary>
        /// <param name="Session">A charging session.</param>
        internal static Reading[] ReadingsOf(ChargingSession Session)
        {

            var readings = new List<Reading>();

            foreach (var measurement in Session.Measurements)
            {

                if (measurement.SourceJSON?["values"] is not JArray shown)
                {
                    readings.AddRange(measurement.Values.Select(value => new Reading(measurement, value, value.Shown)));
                    continue;
                }

                foreach (var entry in shown)
                    readings.Add(new Reading(measurement,
                                             measurement.Values.FirstOrDefault(value => ReferenceEquals(value.SourceJSON, entry)),
                                             entry as JObject ?? []));

            }

            return [ .. readings ];

        }

        #endregion

        #region (internal) ReadOCMFSessionMaterial(Readings)

        internal static OCMFSessionMaterial ReadOCMFSessionMaterial(IEnumerable<Reading> Readings)
        {

            var documents      = new List<String>();
            var meterIds       = new HashSet<String>(StringComparer.Ordinal);
            var containerKeys  = new List<OCMFContainerKey>();

            foreach (var reading in Readings)
            {

                meterIds.Add(reading.Measurement.EnergyMeterId);

                var raw = reading.Raw
                              ?? throw new ArgumentException("Original OCMF documents are required for proven-key verification");

                if (!documents.Contains(raw))
                    documents.Add(raw);

                if (reading.ContainerKey is var (key, encoding))
                {

                    if (encoding is not ("hex" or "base64"))
                        throw new ArgumentException("An explicit hex/base64 SPKI container key is required");

                    containerKeys.Add(new OCMFContainerKey(key, [ "SubjectPublicKeyInfo", "DER", encoding ]));

                }

            }

            if (documents.Count == 0 || meterIds.Count != 1)
                throw new ArgumentException("Exactly one meter and original signed OCMF data are required");

            return new OCMFSessionMaterial(documents, meterIds.First(), containerKeys);

        }

        #endregion

        #region (internal) Verify(EVSEId, Readings, Binding, Now, I18N, CancellationToken)

        /// <summary>
        /// What every check of readings against an authorized key comes down to,
        /// for all readings of a session or only those of one document.
        /// </summary>
        internal static BoundOCMFResult Verify(String?                EVSEId,
                                               IReadOnlyList<Reading>  Readings,
                                               MeterKeyBinding        Binding,
                                               Func<DateTimeOffset>   Now,
                                               I18NDictionary         I18N,
                                               CancellationToken      CancellationToken)
        {

            var readingPhase = OCMFReadingPhase.Partial;

            BoundOCMFResult Finish(MeterKeyVerificationStatus  Status,
                                   String                      Detail,
                                   Int32                       SignatureCount    = 0,
                                   Int32                       MeasurementCount  = 0,
                                   ChargeTransparencyRecord?   Record            = null,
                                   Boolean                     SignaturesValid   = false)

                => new (Status, Detail, Binding, readingPhase, SignatureCount, MeasurementCount, Record, SignaturesValid);

            CancellationToken.ThrowIfCancellationRequested();

            #region The binding: current, and about this EVSE

            var current = Now();

            if (Binding.Evidence.VerifiedAt > current ||
                Binding.Evidence.ValidUntil < current ||
                !Enum.IsDefined(Binding.Evidence.Association))
            {
                return Finish(MeterKeyVerificationStatus.EvidenceExpired,
                              "The supplied observation is not current; reconstruct authorization and verify its proof again");
            }

            if (EVSEId != Binding.EVSEId || Binding.MeterSerialNumber.Length == 0)
                return Finish(MeterKeyVerificationStatus.IdentityConflict,
                              "The requested session EVSE differs from the authorized key binding");

            #endregion

            #region The original documents, and what the session displays of them

            OCMFSessionMaterial material;

            try
            {
                material = ReadOCMFSessionMaterial(Readings);
            }
            catch (ArgumentException e)
            {
                return Finish(MeterKeyVerificationStatus.Unsupported, e.Message);
            }

            if (material.MeterSerialNumber != Binding.MeterSerialNumber)
                return Finish(MeterKeyVerificationStatus.IdentityConflict,
                              "The session meter differs from the explicitly associated EVSE meter");

            #endregion

            #region The keys: the authorized one, and those the container brought along

            var key = OCMFKeyProfiles.Resolve(Binding.Key.Algorithm, Binding.Key.Value, Binding.Key.Encodings);
            if (key is null)
                return Finish(MeterKeyVerificationStatus.Unsupported, "Unsupported algorithm or invalid authorized key encoding");

            // A container key that differs is reported, never silently replaced,
            // and the readings are still checked with the authorized key: whether
            // they verify with it is the other half of what the caller needs.
            var conflict = false;

            foreach (var supplied in material.ContainerKeys)
            {

                var decoded = OCMFKeyProfiles.Resolve(Binding.Key.Algorithm, supplied.Value, supplied.Encodings);
                if (decoded is null)
                    return Finish(MeterKeyVerificationStatus.Unsupported, "Invalid supplied key encoding for authorized algorithm");
                if (decoded.Spki != key.Spki)
                    conflict = true;

            }

            #endregion

            #region The documents, read anew with the authorized key

            var parsed = new OCMFFormat(I18N).TryParse(material.Documents, key.VerificationHex, "hex", null);

            CancellationToken.ThrowIfCancellationRequested();

            if (parsed is not ChargeTransparencyRecord record)
                return Finish(MeterKeyVerificationStatus.Unsupported,
                              "The original OCMF documents could not be parsed with the authorized key");

            if (record.ChargingSessions.Count != 1)
                return Finish(MeterKeyVerificationStatus.IdentityConflict,
                              "The original readings do not describe exactly one charging session");

            var parsedReadings   = ReadingsOf(record.ChargingSessions[0]);
            var parsedDocuments  = new HashSet<String>(StringComparer.Ordinal);
            var transactions     = new HashSet<String>(StringComparer.Ordinal);
            var count            = 0;
            var valid            = true;

            foreach (var reading in parsedReadings)
            {

                var document = reading.OCMF?.Document;

                if (document is null || document.Raw.Length == 0)
                    return Finish(MeterKeyVerificationStatus.Unsupported,
                                  "Missing original parsed OCMF document");

                if (document.Payload["MS"]?.ToString()                         != Binding.MeterSerialNumber ||
                    document.Payload["CT"]?.ToString().ToUpperInvariant()      != "EVSEID"                  ||
                    document.Payload["CI"]?.ToString().Trim()                  != Binding.EVSEId)
                {
                    return Finish(MeterKeyVerificationStatus.IdentityConflict,
                                  "The signed OCMF meter/EVSE identification does not match the proven association");
                }

                if ((document.SignatureAlgorithmName ?? "ECDSA-secp256r1-SHA256") != key.SignatureAlgorithm)
                    return Finish(MeterKeyVerificationStatus.Unsupported,
                                  "The signature algorithm does not match the authorized key");

                if (Binding.Evidence.Association == MeterKeyAssociation.HistoricalAttestation &&
                   (reading.Instant is not DateTimeOffset instant ||
                    Binding.Evidence.MeasurementTimes?.Contains(instant) != true))
                {
                    return Finish(MeterKeyVerificationStatus.IdentityConflict,
                                  "The original reading timestamp is outside the explicitly proven historical coverage");
                }

                parsedDocuments.Add(document.Raw);
                valid = valid && reading.Value?.Result?.Status == VerificationResult.ValidSignature;

                if (reading.OCMF?.Transaction is String transaction)
                    transactions.Add(transaction);

                count++;

            }

            readingPhase = transactions.Contains("B") && transactions.Contains("E") ? OCMFReadingPhase.Complete
                         : count == 1 && transactions.Contains("B")                 ? OCMFReadingPhase.StartOnly
                         :                                                            OCMFReadingPhase.Partial;

            if (count == 0 || parsedDocuments.Count != material.Documents.Count)
                return Finish(MeterKeyVerificationStatus.Unsupported,
                              "Not every original document yielded readings");

            if (parsedReadings.Length != Readings.Count ||
                !Readings.Zip(parsedReadings).All(pair => ShowsTheSigned(pair.First, pair.Second)))
                return Finish(MeterKeyVerificationStatus.RecordConflict,
                              "Displayed measurement fields differ from the original signed documents");

            #endregion

            #region Still current?

            var checkedAt = Now();

            if (checkedAt < Binding.Evidence.VerifiedAt || checkedAt > Binding.Evidence.ValidUntil)
                return Finish(MeterKeyVerificationStatus.EvidenceExpired,
                              "The observation expired while the readings were being checked");

            #endregion

            return conflict

                       ? Finish(MeterKeyVerificationStatus.KeyConflict,
                                "The container key conflicts with the authorized EVSE key; no silent replacement",
                                parsedDocuments.Count, count, record, valid)

                       : valid

                             ? Finish(MeterKeyVerificationStatus.Verified,
                                      "Original reading signatures verified with the explicitly associated key; see the separate historical association result",
                                      parsedDocuments.Count, count, record, valid)

                             : Finish(MeterKeyVerificationStatus.InvalidSignature,
                                      "An original reading signature does not match the authorized key",
                                      parsedDocuments.Count, count, record, valid);

        }

        #endregion

        #region (private) ShowsTheSigned(Shown, Signed)

        /// <summary>
        /// Whether a session shows exactly the reading its original document signs: the
        /// same document, the same meter and series, and every signed field. A value
        /// written with more decimal places is still the same value.
        /// </summary>
        /// <param name="Shown">A reading of the session.</param>
        /// <param name="Signed">The reading at the same place within the documents read anew.</param>
        private static Boolean ShowsTheSigned(Reading Shown, Reading Signed)
        {

            var shown   = Shown. Measurement.Shown;
            var signed  = Signed.Measurement.Shown;

            return Shown.Raw == Signed.Raw                                                 &&
                   Shown.Measurement.EnergyMeterId == Signed.Measurement.EnergyMeterId     &&
                   SeriesFields.All(name => OCMFCrypt01.Same(shown, signed, name))         &&
                   SignedReadings.IsInteger(shown["scale"], Signed.Measurement.Scale)      &&
                   OCMFCrypt01.SameSignedReading(Shown.Shown, Signed.Shown);

        }

        /// <summary>What a measurement says about all of its readings, besides their scale.</summary>
        private static readonly String[] SeriesFields = [ "unit", "obis", "currentType" ];

        #endregion

    }

}
