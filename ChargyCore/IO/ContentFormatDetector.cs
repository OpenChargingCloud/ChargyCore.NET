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

using System.Xml.Linq;

using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.Crypto;
using cloud.charging.open.chargy.EV;
using cloud.charging.open.chargy.Formats;
using cloud.charging.open.chargy.Formats.ChargePoint;

#endregion

namespace cloud.charging.open.chargy.IO
{

    /// <summary>
    /// Works out what an EV driver actually handed over, and turns it into
    /// something Chargy can verify.
    ///
    /// This is the front door of the library. Whatever arrives — a ZIP download,
    /// a photograph of a QR code, a PDF invoice, an OCMF string pasted from an
    /// e-mail, a bare URL, or a public key file on its own — ends up here, and
    /// none of it announces what it is in a way worth trusting. So the content is
    /// unpacked, sniffed and tried against the known data formats, in an order
    /// that matters: several charge transparency formats would happily accept
    /// another's data and produce a plausible but wrong reading of a charging
    /// session.
    ///
    /// The pipeline is: PDF attachments out, containers unpacked (repeatedly,
    /// because archives nest), QR codes read, public keys collected, and only
    /// then each remaining file handed to the format it looks like.
    /// </summary>
    /// <param name="I18N">The dictionary used to describe what went wrong.</param>
    /// <param name="Formats">The charge transparency data formats to try.</param>
    /// <param name="PDFAttachmentExtractor">An optional reader for PDF/A-3 attachments.</param>
    /// <param name="QRCodeDecoder">An optional reader for QR code images.</param>
    /// <param name="URLResolver">
    /// An optional resolver for URLs. Without one a URL is reported as a URL and
    /// nothing is fetched, which is the privacy-preserving default.
    /// </param>
    /// <param name="ValidationRules">
    /// The plausibility rules to apply. A signature says the meter really
    /// reported this; it does not say the meter was right.
    /// </param>
    /// <param name="EVPublicKeys">
    /// Caller-pinned trusted keys for the CTR-EV evidence; null to fall back to
    /// the keys a document lists, which can never prove an issuer.
    /// </param>
    /// <param name="DCCTrust">
    /// What to trust about Digital Calibration Certificates. Null verifies those a
    /// record declares or that come with it without trusting any laboratory;
    /// <see cref="DCCTrustPolicy.Disabled"/> ignores them.
    /// </param>
    public class ContentFormatDetector(I18NDictionary                     I18N,
                                       ChargeTransparencyFormats?         Formats                 = null,
                                       IPDFAttachmentExtractor?           PDFAttachmentExtractor  = null,
                                       IQRCodeDecoder?                    QRCodeDecoder           = null,
                                       IURLResolver?                      URLResolver             = null,
                                       ValidationRules?                   ValidationRules         = null,
                                       IReadOnlyList<DocumentPublicKey>?  EVPublicKeys            = null,
                                       DCCTrustPolicy?                    DCCTrust                = null)
    {

        #region Properties

        /// <summary>
        /// The dictionary used to describe what went wrong.
        /// </summary>
        public I18NDictionary              I18N                      { get; } = I18N;

        /// <summary>
        /// The charge transparency data formats to try.
        /// </summary>
        public ChargeTransparencyFormats   Formats                   { get; } = Formats ?? ChargeTransparencyFormats.None;

        /// <summary>
        /// An optional reader for PDF/A-3 attachments.
        /// </summary>
        public IPDFAttachmentExtractor?    PDFAttachmentExtractor    { get; } = PDFAttachmentExtractor;

        /// <summary>
        /// An optional reader for QR code images.
        /// </summary>
        public IQRCodeDecoder?             QRCodeDecoder             { get; } = QRCodeDecoder;

        /// <summary>
        /// An optional resolver for URLs.
        /// </summary>
        public IURLResolver?               URLResolver               { get; } = URLResolver;

        /// <summary>
        /// The plausibility rules to apply to a verified charging session.
        /// </summary>
        public ValidationRules?            ValidationRules           { get; } = ValidationRules;

        /// <summary>
        /// Caller-pinned trusted keys for the CTR-EV evidence; null to fall back
        /// to the keys a document lists.
        /// </summary>
        public IReadOnlyList<DocumentPublicKey>? EVPublicKeys        { get; } = EVPublicKeys;

        /// <summary>
        /// What to trust about Digital Calibration Certificates.
        /// </summary>
        public DCCTrustPolicy              DCCTrust                  { get; } = DCCTrust ?? DCCTrustPolicy.Empty;

        #endregion


        #region DetectAndConvertContentFormat(Files, CancellationToken = default)

        /// <summary>
        /// Work out what the given files are and convert them into charge
        /// transparency data.
        /// </summary>
        /// <param name="Files">The files an EV driver handed over.</param>
        /// <param name="CancellationToken">An optional token to cancel this operation.</param>
        /// <returns>
        /// A <see cref="ChargeTransparencyRecord"/>, a
        /// <see cref="ChargeTransparencyLiveLink"/>, a <see cref="SimpleURL"/>, a
        /// <see cref="PublicKeyLookup"/>, or a <see cref="SessionCryptoResult"/>
        /// saying why it is none of those.
        /// </returns>
        public async Task<Object> DetectAndConvertContentFormat(IEnumerable<FileInfo>  Files,
                                                                CancellationToken      CancellationToken = default)
        {

            #region Initial checks

            var files = Files.ToArray();

            if (files.Length == 0)
                return new SessionCryptoResult(
                           SessionVerificationResult.NoChargeTransparencyRecordsFound,
                           I18N.GetMultilanguageText("No charge transparency records found!")
                       );

            #endregion

            var expandedFiles  = ExpandPDFAttachments(files);
                expandedFiles  = DecompressFiles     (expandedFiles);
                expandedFiles  = ExpandQRCodeImages  (expandedFiles);

            #region Calibration certificates accompany a record, they are none

            var certificates   = expandedFiles.Where(file => DCCVerification.IsDigitalCalibrationCertificate(file.Data.ToArray())).ToArray();

            if (certificates.Length > 0)
            {

                expandedFiles  = [ .. expandedFiles.Except(certificates) ];

                if (expandedFiles.Count == 0)
                    return new SessionCryptoResult(
                               SessionVerificationResult.NoChargeTransparencyRecordsFound,
                               I18N.GetMultilanguageText("No charge transparency records found!")
                           );

            }

            var dccTrust       = DCCTrust.With([ .. certificates.Select(file => new DCCDocument(file.Data.ToArray(), file.Name)) ]);

            #endregion

            // The keys of a container are collected first, whatever the order of its files.
            var handedOver     = new CompanionKeys();
            var processedFiles = new List<ExtendedFileInfo>();

            CompanionKeys CompanionsOf(FileInfo File)
                => File.Companions ?? handedOver;

            foreach (var expandedFile in expandedFiles)
                AddPublicKeyOf(expandedFile, CompanionsOf(expandedFile));

            foreach (var expandedFile in expandedFiles)
                processedFiles.Add(
                    await ProcessFile(
                              expandedFile,
                              CompanionsOf(expandedFile),
                              CancellationToken
                          ).ConfigureAwait(false)
                );

            #region Were these public key files and nothing else?

            if (PublicKeyFiles.TryCreateLookup(processedFiles) is PublicKeyLookup publicKeyLookup)
                return publicKeyLookup;

            #endregion

            var detachedKeys = new List<PublicKey>();

            foreach (var file in processedFiles)
            {

                IReadOnlyList<PublicKey> keys = file.Result switch {
                                                    PublicKey       key     => [ key ],
                                                    PublicKeyLookup lookup  => [ .. lookup.PublicKeys ],
                                                    _                       => []
                                                };

                detachedKeys.AddRange(keys);
                CompanionsOf(file.FileInfo).PublicKeys.AddRange(keys);

            }

            // Never construct a meter index or resolve an issuer across input files.
            foreach (var file in processedFiles)
                if (file.Result is ChargeTransparencyRecord original)
                {
                    foreach (var key in CompanionsOf(file.FileInfo).PublicKeys)
                        original.AddPublicKey(key);
                    foreach (var session in original.ChargingSessions)
                        session.SourceFile ??= file.FileInfo;
                    Processed(original, dccTrust);
                    if (HasAmbiguousKey(file.FileInfo, CompanionsOf(file.FileInfo)))
                        foreach (var session in original.ChargingSessions)
                            session.VerificationResult?.AddError(new Error(
                                I18N.GetMultilanguageText("Conflicting detached public keys"),
                                SeverityLevel.High,
                                "AMBIGUOUS_EXTERNAL_KEY"));
                    original.Originals = [new RecordOriginal(file.FileInfo, original, EVPublicKeys)];
                }

            if (processedFiles.Count == 1)
                return processedFiles[0].Result
                           ?? new SessionCryptoResult(
                                  SessionVerificationResult.InvalidSessionFormat,
                                  I18N.GetMultilanguageText("UnknownOrInvalidChargeTransparencyRecord")
                              ) { IsUnrecognized = true };

            if (processedFiles.Count > 1 &&
                MergeChargeTransparencyRecords(processedFiles) is ChargeTransparencyRecord mergedRecord)
            {
                // The keys of the other containers verified nothing in this record, but
                // what was handed over is shown.
                foreach (var key in detachedKeys)
                    if (!mergedRecord.PublicKeys.Contains(key))
                        mergedRecord.AddPublicKey(key);

                if (mergedRecord.Originals.Count > 1)
                    foreach (var meterId in EnergyMeterIndex.Of(mergedRecord).ConflictingMeterIds)
                        mergedRecord.AddError(new Error(I18N.GetMultilanguageText(
                            $"Conflicting public keys for energy meter '{meterId}' across originals.")));

                if (mergedRecord.ChargingSessions.Count > 0 &&
                    mergedRecord.ChargingSessions.All(session => session.VerificationResult?.Status == SessionVerificationResult.ValidSignature))
                    mergedRecord.Status = SessionVerificationResult.ValidSignature;
                return mergedRecord;
            }

            return new SessionCryptoResult(
                       SessionVerificationResult.InvalidSessionFormat,
                       I18N.GetMultilanguageText("No charge transparency records found!")
                   );

        }

        #endregion


        #region TryToParseLiveLinkMeterValues(LiveLink)

        /// <summary>
        /// The signed meter values a live link carries, parsed and verified with
        /// the public keys of the very same document, as an ordinary charge
        /// transparency record.
        ///
        /// A live link is not turned into one: it describes a charging session
        /// that is still running, a charge transparency record a collection of
        /// finished ones, and an application shows the two differently. The meter
        /// values are an optional part of the live link view, so they are only
        /// produced when they are asked for.
        /// </summary>
        /// <param name="LiveLink">A charge transparency live link.</param>
        /// <returns>
        /// A verified <see cref="ChargeTransparencyRecord"/>, or <c>null</c> when
        /// the live link carries no meter values yet — the normal state of the
        /// first document of a series — or none that are understood here.
        /// </returns>
        public ChargeTransparencyRecord? TryToParseLiveLinkMeterValues(ChargeTransparencyLiveLink LiveLink)
        {

            if (LiveLink.OriginalJSON?["signedMeterValues"] is not JObject signedMeterValues)
                return null;

            #region Only the plain textual OCMF form is understood here

            // Anything else — base64, a different meter value format — is left
            // alone rather than guessed at.
            if (signedMeterValues["encodings"] is not JArray encodings ||
                encodings.Count == 0                                   ||
                encodings[0].Value<String>() != "OCMF")
            {
                return null;
            }

            if (signedMeterValues["values"] is not JArray values ||
                values.Count == 0                                ||
                values.Any(value => value.Type != JTokenType.String ||
                                    value.Value<String>()!.Length == 0))
            {
                return null;
            }

            #endregion

            // The meter values are OCMF, so they are read by the OCMF format this
            // detector was given. An application that left that slot empty does
            // not vouch for OCMF and gets no meter values, which is what an empty
            // slot is for.
            if (Formats.OCMF is not IMultiDocumentChargeTransparencyFormat ocmf)
                return null;

            var publicKeys  = CollectLiveLinkMeterValueKeys(LiveLink);
            var usableKeys  = publicKeys.Where(publicKey => publicKey.IsUsable).Select(publicKey => publicKey.KeyHEX!).ToArray();

            var result      = ocmf.TryParseTexts(
                                  values.Select(value => value.Value<String>()!),
                                  usableKeys.Length > 0 ? usableKeys : null
                              );

            // A meter value section that cannot be read must not cost us the live
            // link itself: the transports still work, there is just nothing to
            // show. And what can be read goes through the very same verification
            // every other charge transparency record does, so the meter values
            // arrive with their crypto results.
            if (result is not ChargeTransparencyRecord record)
                return null;

            ReportUnusableKeys(record, [ .. publicKeys.Where(publicKey => !publicKey.IsUsable) ]);

            return new ChargeTransparencyRecordProcessor(I18N, ValidationRules, EVPublicKeys, DCCTrust).Process(record);

        }

        #endregion

        #region (private, static) CollectLiveLinkMeterValueKeys(LiveLink)

        /// <summary>
        /// Every public key of the document that is allowed to sign meter values,
        /// including the ones that cannot be read.
        ///
        /// A charging session is regularly signed by more than one of them: the
        /// meter signs its start and end values, the operator the intermediate
        /// ones, and an operator may hold several keys at a time while rotating
        /// them.
        ///
        /// A key whose encoding cannot be read is kept, with the reason, rather
        /// than left out: it is still a key that may have signed some of the
        /// readings, and leaving it out would make those readings look as if they
        /// did not match rather than as if they could not be checked.
        /// </summary>
        /// <param name="LiveLink">A charge transparency live link.</param>
        private static IReadOnlyList<LiveLinkPublicKey> CollectLiveLinkMeterValueKeys(ChargeTransparencyLiveLink LiveLink)
        {

            var publicKeys = new List<LiveLinkPublicKey>();

            void CollectFrom(JToken? Candidates)
            {

                if (Candidates is not JArray candidates)
                    return;

                foreach (var candidate in candidates.OfType<JObject>())
                {

                    // A key for something else is not a candidate, however it is
                    // encoded — and so it is not a key that could not be read.
                    if (candidate["keyUsage"] is JArray keyUsage &&
                       !keyUsage.Any(usage => usage.Value<String>() == "signMeterValues" ||
                                              usage.Value<String>() == "signEnergyMeterValues"))
                    {
                        continue;
                    }

                    if (LiveLinkPublicKey.Read(candidate) is LiveLinkPublicKey publicKey)
                        publicKeys.Add(publicKey);

                }

            }

            var document = LiveLink.OriginalJSON;

            CollectFrom(document?["chargingStationOperator"]?["publicKeys"]);
            CollectFrom(document?["chargingStation"]?["EVSE"]?["energyMeter"]?["publicKeys"]);

            return publicKeys;

        }

        #endregion

        #region (private) VerifyLiveLinkSignatures(LiveLink)

        /// <summary>
        /// Verify the signatures over a whole live link, and those its legally
        /// relevant log messages carry over themselves.
        ///
        /// A live link may be signed as a whole by its operator, which is what
        /// ties the transport URLs and the listed public keys to whoever signed
        /// them. A log message — a grid operator's power constraint, say — is
        /// signed by whoever sent it. The two prove different things: the
        /// document signature says the message has not been changed since the
        /// operator collected it, the message signature says the grid operator is
        /// who asked for the constraint.
        ///
        /// Nothing here rejects a document. An unsigned live link, an unknown key
        /// or even a signature that does not match is a warning, and the document
        /// stays usable: its transports still work, and its signed meter values
        /// carry their own signatures. The warnings are graded by what they say —
        /// that nothing was claimed, that the claim cannot be judged here, or that
        /// it is demonstrably false — and each is said once, however many
        /// signatures fail the same way.
        /// </summary>
        /// <param name="LiveLink">A live link, read from a document.</param>
        private void VerifyLiveLinkSignatures(ChargeTransparencyLiveLink LiveLink)
        {

            if (LiveLink.OriginalJSON is not JObject document)
                return;

            var reported = new HashSet<String>(StringComparer.Ordinal);

            void Warn(String MessageKey, SeverityLevel Level)
            {
                if (reported.Add(MessageKey))
                    LiveLink.AddWarning(new Warning(I18N.GetMultilanguageText(MessageKey), Level));
            }

            void Grade(DocumentSignaturesResult Result, String Prefix)
            {

                if (Result.Status == DocumentSignaturesStatus.Unsigned)
                    // Nothing is claimed here, so nothing is broken — but a reader
                    // who expects a signed document should be able to tell.
                    Warn($"{Prefix}_Missing", SeverityLevel.Low);

                foreach (var signature in Result.Signatures)
                    switch (signature.Status)
                    {

                        // A signature that demonstrably does not match is the one
                        // case that says something is actually wrong.
                        case DocumentSignatureStatus.AmbiguousPublicKey:
                            Warn($"{Prefix}_AmbiguousPublicKey", SeverityLevel.High);
                            break;

                        case DocumentSignatureStatus.InvalidSignature:
                            Warn($"{Prefix}_Mismatch",             SeverityLevel.High);
                            break;

                        // The rest mean "cannot be judged here", which is a weaker
                        // statement than "is wrong".
                        case DocumentSignatureStatus.UnknownPublicKey:
                            Warn($"{Prefix}_UnknownPublicKey",     SeverityLevel.Medium);
                            break;

                        case DocumentSignatureStatus.UnsupportedAlgorithm:
                            Warn($"{Prefix}_UnsupportedAlgorithm", SeverityLevel.Medium);
                            break;

                        case DocumentSignatureStatus.Malformed:
                            Warn($"{Prefix}_Malformed",            SeverityLevel.Medium);
                            break;

                    }

            }

            var result = DocumentSignatures.VerifyDocumentSignatures(document);

            Grade(result, "DocumentSignature");

            if (document["legallyRelevantLogMessages"] is JArray logMessages)
                foreach (var logMessage in logMessages.OfType<JObject>())
                    Grade(DocumentSignatures.VerifyEmbeddedSignatures(logMessage, document), "LogMessageSignature");

            LiveLink.SignatureVerification = result;

        }

        #endregion

        #region (private) ReportUnusableKeys(Record, UnusableKeys)

        /// <summary>
        /// Say which of the document's keys could not be read, and what that
        /// means for the readings none of the other keys verified.
        ///
        /// Such a reading cannot be called invalid: the key that could have
        /// verified it is right there, just not in a form this library reads. So
        /// it takes the verdict of that key — the format is unknown, or the key
        /// is invalid — and the reason, next to whatever the other keys found.
        /// A reading that failed for reasons of its own, an unknown algorithm or
        /// a malformed signature, keeps its verdict: no key would have changed it.
        ///
        /// The record carries the keys as well, so that an unreadable key is not
        /// only visible where it happened to matter.
        /// </summary>
        /// <param name="Record">The meter values, parsed and checked against the readable keys.</param>
        /// <param name="UnusableKeys">The keys that could not be read.</param>
        private void ReportUnusableKeys(ChargeTransparencyRecord            Record,
                                        IReadOnlyList<LiveLinkPublicKey>    UnusableKeys)
        {

            if (UnusableKeys.Count == 0)
                return;

            foreach (var unusableKey in UnusableKeys)
                if (unusableKey.ToError(I18N, SeverityLevel.Medium) is Error error)
                    Record.AddError(error);

            foreach (var result in Record.ChargingSessions.
                                          SelectMany(session     => session.Measurements).
                                          SelectMany(measurement => measurement.Values).
                                          Select    (value       => value.Result).
                                          // Readings of one document could share
                                          // a result, and a reason is said once.
                                          Distinct  ())
            {

                if (result is null ||
                    result.Status is not (VerificationResult.PublicKeyNotFound      or
                                          VerificationResult.UnknownPublicKeyFormat or
                                          VerificationResult.InvalidPublicKey       or
                                          VerificationResult.InvalidSignature)      ||
                    result.Errors.Any(error => error.Code == "Verification_SignatureMalformed"))
                {
                    continue;
                }

                result.Status = UnusableKeys[0].Status!.Value;

                foreach (var unusableKey in UnusableKeys)
                    if (unusableKey.ToError(I18N) is Error error)
                        result.AddError(error);

            }

        }

        #endregion

        #region (private) Processed(Record, DCCTrust)

        /// <summary>
        /// Verify a charge transparency record.
        ///
        /// A parsed record is only a claim until this has run: the parser
        /// establishes what the record says, and this establishes whether the
        /// signatures back it up.
        /// </summary>
        /// <param name="Record">What a data format made of a file.</param>
        /// <param name="DCCTrust">What to trust about calibration certificates, with those supplied beside the record.</param>
        private void Processed(ChargeTransparencyRecord Record, DCCTrustPolicy DCCTrust)

            => new ChargeTransparencyRecordProcessor(I18N, ValidationRules, EVPublicKeys, DCCTrust).Process(Record);

        #endregion

        #region ExpandPDFAttachments(Files)

        /// <summary>
        /// Replace every PDF by the charge transparency attachments inside it.
        ///
        /// A PDF/A-3 invoice can carry the record it bills for, which is what
        /// lets an operator hand over a single document that is both readable and
        /// verifiable.
        /// </summary>
        /// <param name="Files">The files an EV driver handed over.</param>
        public IReadOnlyList<FileInfo> ExpandPDFAttachments(IReadOnlyList<FileInfo> Files)
        {

            var expandedFiles = new List<FileInfo>();

            foreach (var file in Files)
            {

                var isPDF = ContentTypes.Normalize(file.Type) == ContentTypes.PDF ||
                            file.Name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ||
                            ContentTypes.FromContent(file.Data.Span) == ContentTypes.PDF;

                if (!isPDF)
                {
                    expandedFiles.Add(file);
                    continue;
                }

                if (PDFAttachmentExtractor is null)
                {
                    // Without a reader the PDF is passed through: the format
                    // detection will report it as unreadable, which is at least
                    // an honest answer.
                    expandedFiles.Add(file);
                    continue;
                }

                try
                {

                    var companions = new CompanionKeys();

                    foreach (var attachment in PDFAttachmentExtractor.ExtractAttachments(file.Data))
                        expandedFiles.Add(
                            new FileInfo(
                                attachment.Name,
                                attachment.Data,
                                attachment.Type,
                                Files[0].Path,
                                attachment.Info
                            ) { Companions = companions }
                        );

                }
                catch (Exception exception)
                {
                    expandedFiles.Add(
                        new FileInfo(
                            file.Name,
                            file.Data,
                            file.Type,
                            file.Path,
                            Error:      "Error extracting PDF/A-3 attachments!",
                            Exception:  exception
                        )
                    );
                }

            }

            return expandedFiles;

        }

        #endregion

        #region DecompressFiles     (Files)

        /// <summary>
        /// Unpack every container, and keep going until nothing is left to unpack.
        ///
        /// A ChargePoint download is a ZIP holding one "tar.bz2" per charging
        /// session, so a single pass would leave the actual data still packed.
        ///
        /// Unpacking is bounded the way ChargyCore.TS bounds it: archives nest
        /// at most <see cref="ArchiveReader.MaxArchiveNestingDepth"/> deep, a
        /// round yields at most <see cref="ArchiveReader.MaxArchiveEntries"/>
        /// files, and all archives together decompress into at most
        /// <see cref="ArchiveReader.MaxDecompressedBytes"/>. An archive that
        /// cannot be unpacked — beyond a limit, or simply damaged — is kept as a
        /// file with the reason as its error, so that the EV driver learns that
        /// part of what they handed over was not looked at.
        /// </summary>
        /// <param name="Files">The files an EV driver handed over.</param>
        public IReadOnlyList<FileInfo> DecompressFiles(IReadOnlyList<FileInfo> Files)
        {

            var currentFiles        = Files;
            var nestingDepth        = 0;
            var totalExtractedSize  = 0L;

            while (true)
            {

                var archiveFound   = false;
                var expandedFiles  = new List<FileInfo>();

                foreach (var file in currentFiles)
                {

                    if (file.Data.Length == 0)
                        continue;

                    var detectedType  = ContentTypes.FromContent(file.Data.Span);
                    var mimeType      = ContentTypes.ForQRCodeImage(file, detectedType);

                    #region A QR code image, a ".chargy" file, XML or JSON: keep as is

                    if (ContentTypes.IsQRCodeImage(mimeType))
                    {
                        expandedFiles.Add(new FileInfo(file.Name, file.Data, file.Type ?? mimeType, file.Path, "QR code image file") { Companions = file.Companions });
                        continue;
                    }

                    if (file.Name.EndsWith(".chargy", StringComparison.OrdinalIgnoreCase))
                    {
                        expandedFiles.Add(new FileInfo(file.Name, file.Data, file.Type, file.Path, ".chargy file") { Companions = file.Companions });
                        continue;
                    }

                    if (detectedType == ContentTypes.XML)
                    {
                        expandedFiles.Add(new FileInfo(file.Name, file.Data, file.Type, file.Path, "XML file") { Companions = file.Companions });
                        continue;
                    }

                    if (detectedType == ContentTypes.JSON)
                    {
                        expandedFiles.Add(new FileInfo(file.Name, file.Data, file.Type, file.Path, "JSON file") { Companions = file.Companions });
                        continue;
                    }

                    if (DCCVerification.IsMcborDCC(file.Data.ToArray()))
                    {
                        expandedFiles.Add(new FileInfo(file.Name, file.Data, file.Type, file.Path, "mCBOR file") { Companions = file.Companions });
                        continue;
                    }

                    #endregion

                    #region An archive: unpack it

                    if (ContentTypes.IsArchive(detectedType))
                    {

                        // A self-referential archive must exhaust a counter
                        // rather than the machine.
                        if (nestingDepth >= ArchiveReader.MaxArchiveNestingDepth)
                        {
                            expandedFiles.Add(KeptWithError(file, $"Archive nesting depth exceeded limit ({ArchiveReader.MaxArchiveNestingDepth})."));
                            continue;
                        }

                        IReadOnlyList<ArchiveEntry> entries;

                        try
                        {

                            var remainingEntries  = ArchiveReader.MaxArchiveEntries    - expandedFiles.Count;
                            var remainingBytes    = ArchiveReader.MaxDecompressedBytes - totalExtractedSize;

                            if (remainingEntries <= 0)
                                throw new ArchiveLimitException($"Archive entry count exceeded limit ({ArchiveReader.MaxArchiveEntries}).");

                            if (remainingBytes   <= 0)
                                throw new ArchiveLimitException($"Decompressed archive size exceeded limit ({ArchiveReader.MaxDecompressedBytes} bytes).");

                            entries = ArchiveReader.ExtractWithinLimits(
                                          file.Name,
                                          file.Data,
                                          detectedType!,
                                          remainingEntries,
                                          remainingBytes
                                      );

                            if (entries.Count == 0)
                                continue;

                            // An evidence package has a separate, authenticated entry
                            // point. Its archived policies and original records are
                            // not fed to the importer (ChargyCore.TS 2940f13, 040b4e6).
                            if (IsEvidencePackage(file.Name, entries))
                                throw new InvalidDataException("Open VEP inputs with LongTermVerification.Verify or VerificationEvidencePackage.Replay");

                            totalExtractedSize += entries.Sum(entry => (Int64) entry.Data.Length);

                            if (totalExtractedSize > ArchiveReader.MaxDecompressedBytes)
                                throw new ArchiveLimitException($"Decompressed archive size exceeded limit ({ArchiveReader.MaxDecompressedBytes} bytes).");

                            if (expandedFiles.Count + entries.Count > ArchiveReader.MaxArchiveEntries)
                                throw new ArchiveLimitException($"Archive entry count exceeded limit ({ArchiveReader.MaxArchiveEntries}).");

                        }
                        catch (Exception exception)
                        {
                            expandedFiles.Add(KeptWithError(file, exception.Message));
                            continue;
                        }

                        archiveFound = true;

                        // A single entry keeps the archive's own name, because a
                        // plain ".gz" holds one file that never had a name of its own.
                        if (entries.Count == 1)
                        {

                            var lastDot = file.Name.LastIndexOf('.');

                            expandedFiles.Add(
                                new FileInfo(
                                    lastDot > 0 ? file.Name[..lastDot] : file.Name,
                                    entries[0].Data,
                                    Path: file.Path
                                ) { Companions = file.Companions }
                            );

                            continue;

                        }

                        // A ChargePoint archive holds the record and its detached
                        // signature as two separate files, which only mean
                        // something together.
                        if (TryCombineChargePointArchive(file, entries) is FileInfo combined)
                        {
                            expandedFiles.Add(combined);
                            continue;
                        }

                        // Its files belong together, and to no others.
                        var companions = new CompanionKeys();

                        foreach (var entry in entries)
                            expandedFiles.Add(
                                new FileInfo(
                                    entry.Name,
                                    entry.Data,
                                    Path: file.Path
                                ) { Companions = companions }
                            );

                        continue;

                    }

                    #endregion

                    expandedFiles.Add(
                        new FileInfo(
                            file.Name,
                            file.Data,
                            file.Type,
                            file.Path,
                            file.Info,
                            file.Error ?? "Unknown file type!"
                        ) { Companions = file.Companions }
                    );

                }

                currentFiles = expandedFiles;

                if (!archiveFound)
                    break;

                nestingDepth++;

            }

            return currentFiles;

        }

        #endregion

        #region (private, static) KeptWithError(File, Error)

        /// <summary>
        /// The given file, unchanged, but carrying the reason it could not be
        /// unpacked.
        /// </summary>
        /// <param name="File">An archive that could not be unpacked.</param>
        /// <param name="Error">Why not.</param>
        private static FileInfo KeptWithError(FileInfo  File,
                                              String    Error)

            => new (
                   File.Name,
                   File.Data,
                   File.Type,
                   File.Path,
                   File.Info,
                   Error
               ) { Companions = File.Companions };

        #endregion

        #region ExpandQRCodeImages  (Files)

        /// <summary>
        /// Replace every QR code image by the text it holds.
        /// </summary>
        /// <param name="Files">The files an EV driver handed over.</param>
        public IReadOnlyList<FileInfo> ExpandQRCodeImages(IReadOnlyList<FileInfo> Files)
        {

            var expandedFiles = new List<FileInfo>();

            foreach (var file in Files)
            {

                var mimeType = ContentTypes.ForQRCodeImage(
                                   file,
                                   ContentTypes.FromContent(file.Data.Span)
                               );

                if (file.Data.Length == 0 ||
                   !ContentTypes.IsQRCodeImage(mimeType))
                {
                    expandedFiles.Add(file);
                    continue;
                }

                // Without a decoder the image is passed through untouched, exactly
                // as ChargyCore.TS does when its optional image modules are absent.
                if (QRCodeDecoder is null)
                {
                    expandedFiles.Add(file);
                    continue;
                }

                var qrText = QRCodeDecoder.DecodeQRCode(file.Data, mimeType);

                if (qrText is null)
                {
                    expandedFiles.Add(
                        new FileInfo(
                            file.Name,
                            file.Data,
                            file.Type,
                            file.Path,
                            Error: "No QR code with charge transparency data found!"
                        ) { Companions = file.Companions }
                    );
                    continue;
                }

                expandedFiles.Add(
                    new FileInfo(
                        TextFileNameForQRCodeContent(file.Name, qrText),
                        System.Text.Encoding.UTF8.GetBytes(qrText),
                        ContentTypes.Text,
                        file.Path,
                        "Text extracted from QR code image"
                    ) { Companions = file.Companions }
                );

            }

            return expandedFiles;

        }

        #endregion

        #region CollectPublicKeys   (Files)

        /// <summary>
        /// Collect the public keys that arrived alongside the charging data,
        /// keyed by the identifier their file names carry. An identifier that stands
        /// for different keys is left out.
        /// </summary>
        /// <param name="Files">The files an EV driver handed over.</param>
        public IReadOnlyDictionary<String, String> CollectPublicKeys(IReadOnlyList<FileInfo> Files)
        {

            var companions = new CompanionKeys();

            foreach (var file in Files)
                AddPublicKeyOf(file, companions);

            return companions.Unambiguous;

        }

        #endregion

        #region (private, static) AddPublicKeyOf(File, Companions)

        /// <summary>
        /// Add the public key of a file to those of its container, when it has one.
        /// </summary>
        /// <param name="File">A file.</param>
        /// <param name="Companions">The public keys of the container of this file.</param>
        private static void AddPublicKeyOf(FileInfo File, CompanionKeys Companions)
        {
            if (PublicKeyFiles.TryGetPublicKeyHEX(File.Name, File.AsText()) is String publicKeyHEX)
                Companions.Add(PublicKeyFiles.IdFromFileName(File.Name), publicKeyHEX);
        }

        #endregion

        #region (private) HasAmbiguousKey(File, Companions)

        /// <summary>
        /// Whether different keys came with a document that is verified with one of them.
        /// </summary>
        /// <param name="File">A file.</param>
        /// <param name="Companions">The public keys of the container of this file.</param>
        private Boolean HasAmbiguousKey(FileInfo File, CompanionKeys Companions)
        {

            if (Companions.CandidatesFor(PublicKeyFiles.IdFromFileName(File.Name)).Count < 2)
                return false;

            var text = File.AsText();

            return text.StartsWith("OCMF",   StringComparison.Ordinal) ||
                   text.StartsWith("\"OCMF", StringComparison.Ordinal) ||
                   Formats.PCDF?.CanParse(text) == true;

        }

        #endregion


        #region (private) ProcessFile(File, PublicKeys, CancellationToken)

        /// <summary>
        /// Work out what a single file is.
        ///
        /// The order of the cases below is the order of ChargyCore.TS and is part
        /// of the behaviour: an OCMF document and a public key file are both text,
        /// and a JSON container may match several formats at once.
        /// </summary>
        /// <param name="File">A file.</param>
        /// <param name="PublicKeys">The public keys of the container of this file.</param>
        /// <param name="CancellationToken">An optional token to cancel this operation.</param>
        private async Task<ExtendedFileInfo> ProcessFile(FileInfo           File,
                                                         CompanionKeys      PublicKeys,
                                                         CancellationToken  CancellationToken)
        {

            var processedFile  = new ExtendedFileInfo(File);
            var text           = File.AsText();

            #region XML

            if (text.StartsWith("<?xml", StringComparison.Ordinal) ||
                text.StartsWith("<",     StringComparison.Ordinal))
            {
                processedFile.Result = ProcessXML(text);
                return processedFile;
            }

            #endregion

            #region OCMF

            if (text.StartsWith("OCMF", StringComparison.Ordinal))
            {
                processedFile.Result = TryParseText(Formats.OCMF, text, File, PublicKeys);
                return processedFile;
            }

            if (text.StartsWith("\"OCMF", StringComparison.Ordinal) &&
                text.EndsWith  ("\"",     StringComparison.Ordinal))
            {
                processedFile.Result = TryParseText(Formats.OCMF, Unquote(text), File, PublicKeys);
                return processedFile;
            }

            #endregion

            #region PCDF

            if (Formats.PCDF?.CanParse(text) == true)
            {
                processedFile.Result = TryParseText(Formats.PCDF, text, File, PublicKeys);
                return processedFile;
            }

            #endregion

            #region Alfen

            if (text.StartsWith("AP;", StringComparison.Ordinal))
            {
                processedFile.Result = TryParseText(Formats.Alfen, text, File, PublicKeys);
                return processedFile;
            }

            if (text.StartsWith("\"AP;", StringComparison.Ordinal) &&
                text.EndsWith  ("\"",    StringComparison.Ordinal))
            {
                processedFile.Result = TryParseText(Formats.Alfen, Unquote(text), File, PublicKeys);
                return processedFile;
            }

            #endregion

            #region A public key, as PEM or as hexadecimal DER

            if (text.StartsWith("-----BEGIN PUBLIC KEY-----", StringComparison.Ordinal) &&
                text.EndsWith  ("-----END PUBLIC KEY-----",   StringComparison.Ordinal))
            {
                processedFile.Result = ProcessPublicKey(File.Name, text);
                return processedFile;
            }

            if (PublicKeyParser.LooksLikeAPublicKeyFile(File.Name, text))
            {
                processedFile.Result = ProcessPublicKey(File.Name, text);
                return processedFile;
            }

            #endregion

            #region JSON

            if (text.StartsWith("{", StringComparison.Ordinal) &&
                text.EndsWith  ("}", StringComparison.Ordinal))
            {
                processedFile.Result = ProcessJSON(text);
                return processedFile;
            }

            #endregion

            #region A bare URL

            if (SimpleURL.IsValidURL(text))
            {

                var url = new SimpleURL(text);

                processedFile.Result = URLResolver is not null
                                           ? await URLResolver.ResolveURL(url, CancellationToken).ConfigureAwait(false)
                                           : url;

                return processedFile;

            }

            #endregion

            return processedFile;

        }

        #endregion

        #region (private) ProcessXML     (Text)

        /// <summary>
        /// Work out which XML charge transparency format a document is written in.
        ///
        /// The SAFE transparency software v1.0 does not declare its own XML
        /// namespace, so a document without one has to be guessed at by its root
        /// element — which is exactly the kind of thing that makes a second
        /// implementation of this library worth having.
        /// </summary>
        /// <param name="Text">The contents of a file.</param>
        private Object ProcessXML(String Text)
        {

            XDocument document;

            try
            {
                document = XMLLimits.Load(Text);
            }
            catch (Exception exception)
            {
                return new SessionCryptoResult(
                           SessionVerificationResult.InvalidSessionFormat,
                           I18N.GetMultilanguageText("UnknownOrInvalidXMLChargeTransparencyFormat"),
                           Exception: exception
                       );
            }

            var rootElement    = document.Root;
            var xmlNamespace   = rootElement?.Name.NamespaceName ?? "";
            var rootLocalName  = rootElement?.Name.LocalName     ?? "";

            switch (xmlNamespace)
            {

                case "http://www.mennekes.de/Mennekes.EdlVerification.xsd":
                    return TryParseXML(Formats.Mennekes, document);

                case "http://transparenz.software/schema/2018/07":
                case "https://open.charging.cloud/CTR/2020/01":
                    return TryParseXML(Formats.SAFEXML, document);

                default:
                    {

                        // An EDL XML container is recognised by its root alone and
                        // never guessed from a failed SAFE parse (ChargyCore.TS d83e637).
                        if (rootLocalName == "signedMeterValues")
                            return TryParseXML(Formats.XMLContainer, document);

                        if (rootLocalName is "ChargingProcess" or "Billing")
                            return TryParseXML(Formats.Mennekes, document);

                        return TryParseXML(Formats.SAFEXML, document);

                    }

            }

        }

        #endregion

        #region (private) ProcessJSON    (Text)

        /// <summary>
        /// Work out which JSON charge transparency format a document is written in.
        /// </summary>
        /// <param name="Text">The contents of a file.</param>
        private Object ProcessJSON(String Text)
        {

            JObject json;

            try
            {
                json = ChargyLib.ParseJSON(Text);
            }
            catch (Exception exception)
            {
                return new SessionCryptoResult(
                           SessionVerificationResult.InvalidSessionFormat,
                           I18N.GetMultilanguageText("UnknownOrInvalidJSONChargeTransparencyFormat"),
                           Exception: exception
                       );
            }

            #region A charge transparency live link

            // A live link states when it was created, or it is not one: reading a
            // document no longer stamps it, because that recorded when it was
            // read (upstream 0.15.0).
            if (ChargeTransparencyLiveLink.TryParse(json, out var liveLink) &&
                liveLink is not null)
            {
                VerifyLiveLinkSignatures(liveLink);
                return liveLink;
            }

            #endregion

            #region The PTB container format

            if (json["format"]?.Value<String>() == "ptb")
                return TryParseJSON(Formats.PTB, json);

            #endregion

            #region A format that names itself through its JSON-LD context

            #region A charge transparency record whose context is an array (CTR-EV)

            if (json["@context"] is JArray contexts &&
                contexts.Any(entry => entry.Type == JTokenType.String && entry.Value<String>() == "https://open.charging.cloud/contexts/CTR+json"))
            {
                return ParseChargeTransparencyRecord(json);
            }

            #endregion

            #region An OCPI envelope of OCMF documents, which names itself by its fields

            // Recognised explicitly rather than left to the most confident guess
            // below (ChargyCore.TS d83e637).
            if ((json["@context"] is null ||
                 json["@context"] is JValue { Type: JTokenType.String, Value: "" }) &&
                json["encoding_method"] is JValue { Type: JTokenType.String, Value: "OCMF" } &&
                json.Property("signed_values") is not null)
            {
                return TryParseJSON(Formats.OCPI, json);
            }

            #endregion

            var context = json["@context"]?.Type == JTokenType.String
                              ? json["@context"]!.Value<String>()
                              : null;

            if (context is not null)
            {

                if (context.StartsWith("https://open.charging.cloud/contexts/CTR+json", StringComparison.Ordinal))
                    return ParseChargeTransparencyRecord(json);

                if (context.StartsWith("https://open.charging.cloud/contexts/publicKey+json", StringComparison.Ordinal))
                    return PublicKey.TryParse(json, out var publicKey) && publicKey is not null
                               ? publicKey
                               : new SessionCryptoResult(
                                     SessionVerificationResult.InvalidPublicKey,
                                     I18N.GetMultilanguageText("UnknownOrInvalidPublicKeyFormat")
                                 );

                if (context == cloud.charging.open.chargy.Formats.OCPI.OCPIFormat.ContainerContext)
                    return TryParseJSON(Formats.OCPI, json);

                if (context.StartsWith("https://www.lichtblick.de/contexts/charging-station-json",         StringComparison.Ordinal) ||
                    context.StartsWith("https://www.eneco.com/contexts/charging-station-json",             StringComparison.Ordinal) ||
                    context.StartsWith("https://www.chargeit-mobility.com/contexts/charging-station-json", StringComparison.Ordinal))
                {
                    return TryParseJSON(Formats.ChargeIT, json);
                }

                return new SessionCryptoResult(
                           SessionVerificationResult.InvalidSessionFormat,
                           I18N.GetMultilanguageText("UnknownOrInvalidJSONChargeTransparencyFormat")
                       ) { IsUnrecognized = true };

            }

            #endregion

            #region ..., or a format that identifies itself only by being readable

            // Some formats carry no marker at all, so each is asked in turn and
            // the most confident answer wins.
            var candidates = new[] {
                                 TryParseJSON(Formats.ChargeIT,    json),
                                 TryParseJSON(Formats.ChargePoint, json),
                                 TryParseJSON(Formats.OCPI,        json)
                             };

            var best = candidates.OrderByDescending(CertaintyOf).FirstOrDefault();

            return best ?? new SessionCryptoResult(
                               SessionVerificationResult.InvalidSessionFormat,
                               I18N.GetMultilanguageText("UnknownOrInvalidJSONChargeTransparencyFormat")
                           );

            #endregion

        }

        #endregion

        #region (private) ParseChargeTransparencyRecord(JSON)

        /// <summary>
        /// Read a JSON object with the CTR context as a charge transparency record,
        /// or report it as InvalidSessionFormat when its shape is not one: a record
        /// whose "chargingSessions" is missing, not an array or holds a session
        /// without a string "@id", or whose "begin" or "end" is not a string, is
        /// not imported as it is (ChargyCore.TS 0.22.0).
        /// </summary>
        /// <param name="JSON">A JSON object with the CTR context.</param>
        private Object ParseChargeTransparencyRecord(JObject JSON)

            => ChargeTransparencyRecord.IsAChargeTransparencyRecord(JSON) &&
               ChargeTransparencyRecord.TryParse(JSON, out var record) &&
               record is not null
                   ? record
                   : new SessionCryptoResult(
                         SessionVerificationResult.InvalidSessionFormat,
                         I18N.GetMultilanguageText("UnknownOrInvalidJSONChargeTransparencyFormat")
                     );

        #endregion

        #region (private) ProcessPublicKey(FileName, Text)

        /// <summary>
        /// Read a public key file.
        /// </summary>
        /// <param name="FileName">The name of the file.</param>
        /// <param name="Text">The contents of the file.</param>
        private Object ProcessPublicKey(String  FileName,
                                        String  Text)
        {

            var parsed = PublicKeyParser.TryParse(Text);

            if (parsed is null)
                return new SessionCryptoResult(
                           SessionVerificationResult.InvalidPublicKey,
                           I18N.GetMultilanguageText("UnknownOrInvalidPublicKeyFormat")
                       );

            var keyId     = PublicKeyFiles.IdFromFileName(FileName);
            var publicKey = new PublicKey(
                                parsed.ValueHEX,
                                // Named the way ChargyCore.TS names a key file's key,
                                // because the name travels on to the record it belongs to.
                                PublicKeyParser.KeyFileAlgorithmOf(parsed),
                                Context:   [ "https://open.charging.cloud/contexts/publicKey+json" ],
                                Subject:   keyId,
                                Type:      PublicKeyParser.KeyFileTypeOf(parsed),
                                Encoding:  "hex",
                                Certainty: 0
                            ) { Id = keyId };

            return new PublicKeyLookup([ publicKey ]);

        }

        #endregion


        #region (private) TryParseXML  (Format, Document)

        /// <summary>
        /// Hand an XML document to a data format, or explain that Chargy was not
        /// built with that format.
        /// </summary>
        /// <param name="Format">A data format, when one is registered.</param>
        /// <param name="Document">An XML document.</param>
        private Object TryParseXML(IXMLChargeTransparencyFormat?  Format,
                                   XDocument                      Document)
        {

            if (Format is null)
                return UnsupportedFormat("UnknownOrInvalidXMLChargeTransparencyFormat");

            try
            {
                return Format.TryParseXML(Document);
            }
            catch (Exception exception)
            {
                return new SessionCryptoResult(
                           SessionVerificationResult.InvalidSessionFormat,
                           I18N.GetMultilanguageText("UnknownOrInvalidXMLChargeTransparencyFormat"),
                           Exception: exception
                       );
            }

        }

        #endregion

        #region (private) TryParseText (Format, Text, File, PublicKeys)

        /// <summary>
        /// Hand text to a data format, together with whichever public key belongs
        /// to it.
        ///
        /// When exactly one key was handed over it is used regardless of its file
        /// name: a user who provides one record and one key has said everything
        /// there is to say about which belongs to which. Of different keys with the
        /// same name none is used.
        /// </summary>
        /// <param name="Format">A data format, when one is registered.</param>
        /// <param name="Text">The contents of a file.</param>
        /// <param name="File">The file the text came from.</param>
        /// <param name="PublicKeys">The public keys of the container of this file.</param>
        private Object TryParseText(ITextChargeTransparencyFormat?  Format,
                                    String                          Text,
                                    FileInfo                        File,
                                    CompanionKeys                   PublicKeys)
        {

            if (Format is null)
                return UnsupportedFormat("UnknownOrInvalidChargeTransparencyRecord");

            var candidates   = PublicKeys.CandidatesFor(PublicKeyFiles.IdFromFileName(File.Name));
            var publicKeyHEX = candidates.Count == 1
                                   ? candidates.First()
                                   : null;

            try
            {
                return Format.TryParseText(Text, publicKeyHEX);
            }
            catch (Exception exception)
            {
                return new SessionCryptoResult(
                           SessionVerificationResult.InvalidSessionFormat,
                           I18N.GetMultilanguageText("UnknownOrInvalidChargeTransparencyRecord"),
                           Exception: exception
                       );
            }

        }

        #endregion

        #region (private) TryParseJSON (Format, JSON)

        /// <summary>
        /// Hand a JSON object to a data format, or explain that Chargy was not
        /// built with that format.
        /// </summary>
        /// <param name="Format">A data format, when one is registered.</param>
        /// <param name="JSON">A JSON object.</param>
        private Object TryParseJSON(IJSONChargeTransparencyFormat?  Format,
                                    JObject                         JSON)
        {

            if (Format is null)
                return UnsupportedFormat("UnknownOrInvalidJSONChargeTransparencyFormat");

            try
            {
                return Format.TryParseJSON(JSON);
            }
            catch (Exception exception)
            {
                return new SessionCryptoResult(
                           SessionVerificationResult.InvalidSessionFormat,
                           I18N.GetMultilanguageText("UnknownOrInvalidJSONChargeTransparencyFormat"),
                           Exception: exception
                       );
            }

        }

        #endregion

        #region (private) UnsupportedFormat(MessageKey)

        /// <summary>
        /// Report that Chargy recognised the data format but was not built with it.
        /// </summary>
        /// <param name="MessageKey">The i18n key of the message.</param>
        private SessionCryptoResult UnsupportedFormat(String MessageKey)

            => new (
                   SessionVerificationResult.UnknownCTRFormat,
                   I18N.GetMultilanguageText(MessageKey)
               );

        #endregion


        #region (private, static) IsEvidencePackage(FileName, Entries)

        /// <summary>
        /// Whether an archive is a verification evidence package, by its name or
        /// by the entries only such a package holds.
        /// </summary>
        /// <param name="FileName">The name of the archive.</param>
        /// <param name="Entries">The files within the archive.</param>
        private static Boolean IsEvidencePackage(String                      FileName,
                                                 IReadOnlyList<ArchiveEntry> Entries)
        {

            Boolean Has(String Path)
                => Entries.Any(entry => entry.Path == Path);

            var name = FileName.ToLowerInvariant();

            return name.EndsWith(".vep",  StringComparison.Ordinal) ||
                   name.EndsWith(".vepl", StringComparison.Ordinal) ||
                   (Has("evidence.vep")   && Has("timestamps/0001.cose")) ||
                   (Has("manifest.mcbor") && Has("reports/verification.mcbor"));

        }

        #endregion

        #region (private) TryCombineChargePointArchive(File, Entries)

        /// <summary>
        /// Combine the two files a ChargePoint archive holds into one.
        ///
        /// ChargePoint ships the record as "secrrct" and its signature as
        /// "secrrct.sign", and the signature was computed over the record's exact
        /// bytes — whitespace and all. So the original text is carried along
        /// verbatim, base64 encoded, because re-serialising the parsed JSON would
        /// destroy the very thing that was signed. A record that is not valid UTF-8
        /// is refused, because reading it would replace some of its characters.
        /// </summary>
        /// <param name="File">The archive.</param>
        /// <param name="Entries">The files inside the archive.</param>
        private static FileInfo? TryCombineChargePointArchive(FileInfo                    File,
                                                              IReadOnlyList<ArchiveEntry> Entries)
        {

            var record     = Entries.FirstOrDefault(entry => entry.Path == "secrrct");
            var signature  = Entries.FirstOrDefault(entry => entry.Path == "secrrct.sign");

            if (record.Path is null || signature.Path is null)
                return null;

            try
            {

                var recordText  = new System.Text.UTF8Encoding(false, true).GetString(record.Data.Span);
                var json        = ChargyLib.ParseJSON(ChargePointCrypt01.WithoutByteOrderMark(recordText));

                json["original"]   = Convert.ToBase64String(record.Data.Span);
                json["signature"]  = Convert.ToHexStringLower(signature.Data.Span);

                return new FileInfo(
                           File.Name,
                           System.Text.Encoding.UTF8.GetBytes(json.ToString(Newtonsoft.Json.Formatting.None)),
                           Path: File.Path
                       ) { Companions = File.Companions };

            }
            catch (System.Text.DecoderFallbackException exception)
            {
                return KeptWithError(File, $"Invalid chargepoint 'secrrct' file: {exception.Message}");
            }
            catch (Exception)
            {
                // Not a ChargePoint archive after all; its files are handed on
                // individually instead.
                return null;
            }

        }

        #endregion

        #region (private) MergeChargeTransparencyRecords(ProcessedFiles)

        /// <summary>
        /// Merge several charge transparency records into one.
        ///
        /// An EV driver may well drop in a whole folder: one record per charging
        /// session, plus the operator's public key. What they want to see is one
        /// account of their charging, so the records are merged and everything
        /// that is not a record is kept aside as evidence or as a complaint.
        /// </summary>
        /// <param name="ProcessedFiles">The files Chargy has made sense of.</param>
        private static ChargeTransparencyRecord? MergeChargeTransparencyRecords(IReadOnlyList<ExtendedFileInfo> ProcessedFiles)
        {

            var records = ProcessedFiles.Select(file => file.Result).OfType<ChargeTransparencyRecord>().ToArray();

            if (records.Length == 0)
                return null;

            // There is nothing to merge when one file held the only record, and
            // merging it into a fresh one would quietly drop whatever the format
            // put on it beyond the common model: its certainty, and the
            // format-specific fields of a record such as OCMF's. Handing over a
            // public key alongside a charging session must not cost the session
            // half of what was read out of it.
            var merged = records.Length == 1
                             ? records[0]
                             : ChargeTransparencyRecordMerger.NewMergeTarget(records);

            foreach (var processedFile in ProcessedFiles)
                switch (processedFile.Result)
                {

                    case ChargeTransparencyRecord record when ReferenceEquals(record, merged):
                        break;

                    case ChargeTransparencyRecord record:
                        ChargeTransparencyRecordMerger.AppendContents(merged, record);
                        break;

                    case PublicKey:
                        break;

                    case PublicKeyLookup:
                        break;

                    default:
                        merged.AddInvalidDataSet(processedFile);
                        break;

                }

            return merged;

        }

        #endregion


        #region (private, static) TextFileNameForQRCodeContent(FileName, QRCodeText)

        /// <summary>
        /// Name the text taken out of a QR code after what it turned out to hold,
        /// so that the format detection sees a sensible file name rather than
        /// "photo.png".
        /// </summary>
        /// <param name="FileName">The name of the image file.</param>
        /// <param name="QRCodeText">The text the QR code held.</param>
        private static String TextFileNameForQRCodeContent(String  FileName,
                                                           String  QRCodeText)
        {

            var lastDot   = FileName.LastIndexOf('.');
            var baseName  = lastDot > 0 ? FileName[..lastDot] : FileName;
            var text      = QRCodeText.TrimStart();

            if (text.StartsWith("<?xml", StringComparison.Ordinal) || text.StartsWith("<", StringComparison.Ordinal))
                return baseName + ".xml";

            if (text.StartsWith("{",     StringComparison.Ordinal) || text.StartsWith("[", StringComparison.Ordinal))
                return baseName + ".json";

            if (text.StartsWith("OCMF|", StringComparison.Ordinal))
                return baseName + ".ocmf";

            return baseName + ".txt";

        }

        #endregion

        #region (private, static) CertaintyOf                (Result)

        /// <summary>
        /// How confident a data format was that the data was its own.
        /// </summary>
        /// <param name="Result">What a data format made of a file.</param>
        private static Double CertaintyOf(Object? Result)

            => Result switch {
                   ChargeTransparencyRecord record  => record.Certainty,
                   SessionCryptoResult      result  => result.Certainty,
                   null                             => -1,
                   _                                => 0
               };

        #endregion

        #region (private, static) Unquote                    (Text)

        /// <summary>
        /// Strip the surrounding quotation marks a JSON-encoded payload arrives with.
        /// </summary>
        /// <param name="Text">A quoted text.</param>
        private static String Unquote(String Text)

            => Text.Length >= 2
                   ? Text[1..^1]
                   : Text;

        #endregion


    }

}
