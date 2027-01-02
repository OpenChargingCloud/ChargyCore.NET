# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).
While the version number is below 1.0.0, breaking changes are released in minor
versions and are always listed first below.

No version of ChargyCore.NET has been released yet, so everything below is
*Unreleased* and describes what the first release will contain as a whole. That is
why this file can start now without leaving out any history: until something has
been published, there is no earlier version for an entry to be a change from. How
the port came about, phase by phase, is in [PORTING_PLAN.md](PORTING_PLAN.md).


## [Unreleased]

### Security

- **A record with two different public keys for one ChargePoint EVSE is refused.** The
  session is `InvalidPublicKey` with the error `AMBIGUOUS_EXTERNAL_KEY`, whichever of the
  keys fits the signature. The same key twice, and a key of another EVSE, are no conflict.
- **Public key files belong to the archive they came in.** They are used for the
  documents beside them and no longer for those of other archives in the same import.
- **Public key files are tried, not assigned by their names.** An OCMF document or a
  ChargePoint session is checked with every key file that came with it, and the signature
  decides. File names and order no longer matter, and several documents can share one key.
  - When several keys were tried and none fits, the error is
    `Verification_NoSuppliedKeyFits`: either the right key is missing or the data was
    changed. Signed readings of a live link have it as well, and a ChargePoint payload
    even with a single key.
  - A ChargePoint key that states another EVSE itself is not used.
  - A PCDF document contains its key. Only a key file with its name is compared, or one
    without a name of its own beside a single document.
  - Above 2,000 combinations of keys and documents (`ContentFormatDetector.MaxKeyAttempts`)
    only the key with the name of the document is used.
- **The check of a meter key compares every displayed field of an OCMF reading with
  the signed document.** A record that shows anything else is a `RecordConflict`
  (`record-conflict` in reports). In return, an exported and unchanged record can now
  be checked against an authorized meter key again, where it was `unsupported` before.
- **A published proof of a meter key has to belong to the session it names.** When
  the `poiEvidence` of a record names another session, `keyTrust` is
  `invalid-evidence`.
- **Edited charge transparency records no longer show changed readings as
  validly signed.** The signatures cover the original meter data, but a record
  read as JSON also states what an application shows. Some of these fields were
  not compared with the signed data, so a record could be edited and stayed
  `ValidSignature`. Among them were the unit (`Wh` shown as `kWh`), the scale, the
  time, the meter id, the OBIS code and, for ChargePoint, the value itself. A
  number that exceeds its signed width, such as a counter 2^32 higher, was cut to
  the signed one. After a signature was verified, the shown value, time, unit,
  scale, OBIS code, status, counters and meter id must now be the signed ones.
  Otherwise the reading is `InvalidMeasurement`, with the error
  `Verification_UnitDescriptorMismatch` when the unit or scale is not the signed one,
  otherwise `Verification_SignatureMismatch`, and the session is not valid. This applies to Alfen,
  BSM, chargeIT/EMH, ChargePoint, EDL40, GDF, Mennekes, OCMF and PCDF. The results
  for original files do not change.
- **An OCMF record read as JSON keeps the reasons of an invalid signature or key.**
  Its readings had the right status, but the errors found when the document was
  verified again were lost.
- **An unusable OCMF key is no longer reported as an invalid signature, and always has a
  reason.** A key that can be read but is none of the signature algorithm, e.g. because of
  its length or because it is no point of the curve, is an `InvalidPublicKey`, a text in no
  known encoding an `UnknownPublicKeyFormat`. Both have the error
  `Verification_PublicKeyDecodingFailed`. An empty key is `PublicKeyNotFound`. A raw
  signature of the wrong length is `Verification_SignatureMalformed`.
- **An OCMF key has to be in the encoding that is stated for it.** When it was not, the
  encoding was guessed. That is now only done for an ECDSA key whose encoding is missing
  or unknown. In return, Base64 keys without padding, with the URL alphabet or with line
  breaks are read, and a record can state several keys.
- **An OCMF session is no longer valid when a reading was not verified.** A
  reading without its signed document took over the result of the reading before,
  so a last value with an invented amount was accepted. The session is now
  `Unvalidated`.
- **Entries that are no readings make a session invalid.** A measurement or reading
  that cannot be read, e.g. one without a timestamp, was skipped, and the session
  stayed valid, although reports and the energy calculation take the entries from
  the JSON.
- **A chargeIT file with an unreadable reading is refused.** In the older container
  format such a reading was left out and the others were verified, so a session could
  be valid although the file held more than was shown. The error now names the reading
  and the missing or invalid field.
- **A Mennekes session is verified with the scale it shows.** The last reading could
  be signed with another scale than the first one, whose scale was shown for both.
- An OCMF public key whose shown value differs from the coordinates beside it is now
  an `InvalidPublicKey`. OCMF, EDL40 and PCDF documents that were not verified no
  longer keep the status the record claims.
- **A trust anchor of a roaming network is read completely.** Its URLs were ignored, so
  one that names user information (`https://hub.example@evil.example/…`), an invalid
  host or port, a host that is not written in ASCII, or another network was accepted.
  It is refused now, and the meter key is not confirmed. An anchor that gives one holder
  several keys is read as well, and that holder counts once for the quorum. Check the
  anchors an application ships or stores before updating.
- A measurement or reading with a value of the wrong type, e.g. an object as the unit
  or a scale of 2^32, no longer ends the import with an exception. It is refused like
  any other value that is not the signed one.

Not compared are the statements of the operator: begin and end of the session,
EVSE and location, names, tariffs and, in most formats, who authorized the
session. Not every format reveals a reading that is missing or listed twice.
EMH, GDF and Mennekes meters sign their local time without its offset, and
Mennekes meters only the lowest byte of the meter status.

- **XML files are held to 100 levels and 128 attributes per element** before a document is
  built from them. The time for that grows with the square of the depth, and a file of
  less than a megabyte could keep the application busy for minutes. SML lengths beyond the
  data are refused before memory is reserved for them: eight bytes could ask for 256 MB,
  and a length of more than 32 bits was read as another one. No verification result was
  affected. ChargyCore.TS and ChargyCore.RS have the same limits.

### Added

- **Digital calibration certificates** (PTB DCC 3.4.0, upstream v0.26.0 and v0.27.0):
  a certificate next to a record, within it or in the policy is recognised as XML or as
  mCBOR-DCC and verified by `EV.DCCVerification`: every signature algorithm of DCC.NET
  including the hybrid and post-quantum ones, the device it was issued for (serial
  number, manufacturer, model, firmware), its validity at the time of the session, the
  calibrated operating ranges, uncertainties a vehicle understates, the resistance of
  cable and connector, and the systematic bias of both directions. The energy balance
  between station and vehicle is then decided with the calibrated uncertainties
  (`ValidationRules.EnergyBalance`). Whom to trust is up to the caller
  (`EV.DCCTrustPolicy`): without one, certificates are reported as declared and read,
  but nothing is trusted; `DCCTrustPolicy.Disabled` turns the evaluation off.
  Builds need sibling DCC.NET and MetrologicalCBOR.NET checkouts, and TOTP.NET, which
  Hermod moved its one-time passwords to.
- **Verification reports v5 to v7**: v5 and v6 are read, replayed and archived in
  evidence packages (`EvidencePackageOptions.DCCTrust`), v6 is written whenever
  certificates are involved. v7, the audit profile, is written on request
  (`reportVersion: 7`, `EvidencePackageOptions.ReportVersion`): it identifies the policy
  and its trust anchors, the billing data, and the software down to every source file and
  package. Decision logs v1 to v3 are reconstructed.
- **The inventory of a build** (`Audit.VerificationInventory`): every build embeds the
  digests of its sources, those of its sibling repositories included, and its NuGet lock
  file. `VerificationInventory.Build` publishes it, and `Describes` compares a v7 report
  with the inventory of a build you trust. For each session a report names the source files
  that decided on it. For OCMF and calibration certificates these are several, as in
  ChargyCore.TS. Publishing an application for one runtime
  (`dotnet publish -r linux-x64`) leaves the lock file, and with it the stated commit
  and digest, as they are in the repository.
- Reports v1 to v7, evidence packages and application identities of ChargyCore.RS, the
  Rust port, are accepted (`VerificationReport.Implementations`). In v7 it states its own
  sources (`src/….rs`) and crates (`pkg:cargo/…`), and no implementation those of another.
- An evidence package archives a portable WWCP verifier with its configuration, as
  upstream does, instead of only its digest. `ApprovedPolicySha256` can therefore restore it.
  EV pins (`evPublicKeys`) are restored as well.
- The trust anchor of a roaming network may also be given as its URL
  (`https://…/RNs/{RN_Id}?keys=…&minConsensus=…`), not only as the text of its QR code.
- Uncertainties a calibration certificate states in the deprecated notation of D-SI
  (`si:expandedUnc`, `si:expandedUncXMLList`) count in the energy balance.
- Reports read a record embedded in a PDF/A-3 invoice.
- The billing data around a signed Alfen reading (`chargingTariffs`,
  `chargingPeriods`, `totalCosts`) is kept, with evidence saying that no meter
  signature covers it.
- Check historical WWCP statements and validity windows with the external
  portable verifier policy. Reverify object-form OCMF public keys and
  serialized clock labels. An invalid signature precludes a positive
  total-energy plausibility decision.

- **The port of [ChargyCore.TS](https://github.com/OpenChargingCloud/ChargyCore.TS)**,
  following upstream up to `df4a8aa` (after v0.28.0). Every one of the shared test fixtures is
  byte-identical with upstream, and the verification reports are compared line by line
  against upstream's golden files.

  - **Formats:** Alfen, Bauer (2 variants), ChargePoint (2 variants), EDL40 and
    ISA-EDL40 SML, EMH, GDF, Mennekes XML, OCMF v1.1 to v1.4 including the Bonner
    Eichrechtstage tariff text extension, and the Porsche Charging Data Format.
  - **Signatures:** ECDSA on secp192r1, secp192k1, secp224k1, secp256k1, P-256,
    P-384, P-521, brainpoolP256r1 and brainpoolP384r1; Ed25519 and Ed448;
    ML-DSA-44, ML-DSA-65 and ML-DSA-87, with FIPS 204 context strings. OCMF
    verifies exactly the algorithms ChargyCore.TS verifies: a document signed on
    brainpool256r1 or brainpool384r1 is recognised and reported as
    `UnknownSignatureFormat`, as in Chargy Web, Desktop and Mobile.
  - **Outdated curves:** a session with valid signatures on a 192 or 224 bit curve
    gets the warning `Verification_OutdatedCryptography` in its `verificationResult`,
    with the algorithms in `details`. The verification result and the reports do not
    change. `Warning` has the optional properties `Code` and `Details` for this.
    Authorized meter keys can be on `secp192k1`, `secp192r1` and `secp256k1` as well.
  - **ISA-EDL40 transactions without their end:** the meter signs whether a document is
    from the start, the course or the end of a transaction. A session with valid
    signatures but none from the end gets the warning
    `Verification_TransactionNotCompleted`, with `START` or `UPDATE` in `details`. The
    verification result, `Completeness` and the reports do not change.
  - **OCMF files with several charging sessions:** each transaction is a session of its
    own, found by its begin and end readings in the order of the signed counter `PG`.
    Records of the file that cannot be read are stated as `OCMF_RECORDS_UNREADABLE`.
    An OCPI envelope describes one session, so several in it are refused. A gap in `PG`
    makes a session `incomplete`, its signatures stay valid. A single reading of a
    further register is accepted when its signed document also states the begin and the
    end of the transaction, as KEBA stations write it. An OCMF version other than 0.1
    and 1.0 to 1.4 is refused.
  - **Same answers as ChargyCore.TS** where the cross-platform conformance suite
    compares them: a public key file given alone names its algorithm as upstream
    does (`ecPublicKey` and `secp256r1`, with their object identifiers), and an OCMF
    payload missing `MS`/`GS`, `PG` or `IS` is `InvalidSessionFormat` without a
    message, as upstream's parser reports it.
  - **Representations:** plain files, the chargeIT, Chargy, SAFE XML, PTB, OCPI and
    EDL XML containers, tar, ZIP, tar.gz and similar archives, and PDF/A-3
    files carrying a record as an embedded file.
  - **Live link:** `ChargeTransparencyLiveLinkClient` follows a charging session while
    it happens, including signed log messages and document signatures.
    `LiveLink.LiveSessionContinuity` checks that a live session document is the next one
    after the one accepted before — the exact predecessor, the same session, EVSE, meter
    and operator, readings only ever added — and that it is the operator's own by keys
    the caller obtained independently, with an old-key co-signature across a key change.
  - **Keys someone vouches for:** `Formats.OCMF.MeterKeyVerification` reads the original
    OCMF documents of a session anew with a meter key an authorized caller hands over,
    now or at the times of the readings, and reports a container key that differs
    instead of replacing it. `Formats.OCMF.OCMFSessionPriceContext` finds the one signed
    start of a session and compares a declared price with its tariff texts in exact
    decimal cents. `DocumentSignatures.VerifyDocumentSignaturesWithKeys` verifies a
    document with keys it does not list itself.
    Every host it connects to, the event stream's too, is looked up with the DNS
    client it is given (or one of Hermod's own), never with the resolver of the
    operating system. The certificate validator it is given judges the server of an
    event stream as well, and no transport follows a redirect.
  - **CTR-EV** (upstream `c5cd6df` to `238934d`): a charge transparency record may
    carry the vehicle's own evidence next to the station's, under the additional
    context `ChargeTransparencyRecord.CTREVExtensionContext`. The `EV` namespace
    verifies it: signed EV measurement series with hash chains
    (`EVMeasurementVerification`), clock-offset comparisons with drift, interpolation
    and clock step detection (`EVClockAlignment`), EV confirmations bound to the
    original OCMF, EDL40 or PCDF bytes of the station reading they confirm
    (`EVConfirmationVerification`), scheduled meter reading requests
    (`ScheduledReadingVerification`), Control Pilot events and the energy balance
    between station and vehicle (`EVReconciliation`), and the merge of a station's and
    a vehicle's record of the same session (`EVDualCTRMerge`). Every signature is
    checked against the JCS v1 policy of `EVSignaturePolicy`: complete coverage, a
    signature context naming the session, and a unique trusted key of the expected
    issuer permitted for exactly this kind of receipt; keys pinned by the caller
    (`ContentFormatDetector`'s `EVPublicKeys`) are the only ones that can prove an
    issuer. `EVMetrologicalCBOR` encodes and decodes CTR-EV objects as metrological
    CBOR (tag 44252) and signs, countersigns and verifies them as COSE_Sign1, byte for
    byte as upstream does, through Styx. Energy is compared in exact joules
    (`EnergyQuantities`, `ExactDecimal`). A verified charging session publishes its
    `evVerificationResult` under upstream's JSON property names.

- **Endorsements after a time round** (upstream v0.25.0): an officer or a second service
  can sign a package a service already answered with a time round, and every later round
  covers it; `TimeRounds.ChainExtends` tells whether an answer kept everything that was
  sent. A service signs only what it replayed, and a time round whose uncertainty has not
  passed yet is `NOT_YET_SETTLED` instead of broken.

- **Replay by an independent implementation** (upstream v0.24.0 and v0.24.1): evidence
  packages record the application identity of the checking application (manifest v2,
  `Audit.ApplicationIdentity`, with one build digest over all delivered files, and in
  `runtime.description` the full user agent of the browser if wanted) and may be
  unsigned; a replay reports `findingsMatch` and the differing report paths; signed
  endorsements of a package (`Audit.EvidenceEndorsements`), with the application check
  against a published release and the replayed report beside a refusal; long-term report
  v4 over unsigned packages. Reports, package identities and endorsements name this
  port as `ChargyCore.NET` with its own version (`0.1.0`); ChargyCore.TS accepts them
  from its next release on.

- **Offline long-term verification** (`Audit.LongTermVerification`, upstream v0.23.0):
  reports v1 to v3 over verification evidence packages, with COSE evidence timestamps,
  post-quantum archive renewals, historical signer roles, WWCP checkpoint quorums,
  independent time quorums and RFC 3161 tokens. Every time round and timestamp is
  hashed once per algorithm.

- **EV reconciliation uses signed terms only** (upstream v0.23.0, security): an unsigned
  station uncertainty and declared cable or on-board-charger losses no longer enter
  the residual or the energy budget.

- **Hardened formats** (upstream v0.23.0): EDL XML containers are verified, every entry
  of an OCPI envelope is verified, `ocpi-2.1` is validated and gets no operator
  identity of its own, chargeIT/EMH readings must sign the displayed unit and scale,
  GDF fields are checked for their width, and an evidence package is never imported as
  a plain archive.

- **`cloud.charging.open.chargy.qrcodes`**, a separate package that reads records from
  QR code images (PNG, JPEG, GIF, WEBP, BMP and SVG), so that consumers who never see a
  QR code do not carry an image decoding stack.

- **`chargy-verify`**, a command line verifier and a worked example of the API. It
  exits `0` when everything read verified, `1` when something did not, `2` when the
  input was not charge transparency data and `64` on a command line it could not
  parse.

- **A public key with explicit curve parameters is read.** `PublicKeyParser.TryParseDER`
  used to accept a `SubjectPublicKeyInfo` only when it named its curve by object
  identifier, and one that spelled the curve out as explicit domain parameters became
  `InvalidPublicKey`. Such a key is now read as the curve its parameters describe, when
  that is one of the curves above and field, coefficients, generator, order and
  cofactor all match. Parameters of any other curve still yield no key, and so does a
  well-known curve with a generator of its own, the shape of CVE-2020-0601.

- **The audit hardening of ChargyCore.TS 0.19.0 to 0.19.2.**
  - *Strict DER.* `Crypto.ASN1DER` checks every `SubjectPublicKeyInfo` and ECDSA
    signature for canonical DER before BouncyCastle, which reads BER, gets to see it:
    definite minimal lengths, minimal integers, no unused bits, nothing after the end.
  - *OCMF keys fit their algorithm.* The key has to be `id-ecPublicKey` on the curve
    the `SA` names, as an uncompressed point of exactly the curve's length, or the
    reading is `InvalidPublicKey`. An `SA` without a curve is `UnknownSignatureFormat`,
    and so is a document the scanner already turned down, such as one with an unknown
    `SE`. Payload and signature are refused when a member name occurs twice, also
    when one of them is written with a Unicode escape, and braces inside JSON strings
    no longer end a payload early.
  - *True 64-bit readings.* `ChargyLib.SetUInt64D` and `SetInt64D` write the Alfen,
    EMH and GDF registers with range checks, so `-1` and `2^64 - 1` can no longer be
    the same eight bytes; a reading outside the register is `InvalidMeasurement`.
  - *A failure stays a failure.* The Alfen, BSM, EMH, GDF, Mennekes and OCMF verifiers
    no longer let a later valid measurement overwrite the verdict of an earlier one.
  - *Plausibility.* The default total energy rule allows 1500 kWh instead of 500 kWh.
    A session running backwards is always implausible, readings already scaled
    (`Measurement.AlreadyScaled`: ISA EDL40, PCDF) are not scaled again, BSM sessions
    are checked too, and the warning is said once per record.
  - *Conflicting meter keys.* Two declarations of one energy meter with different
    public keys within a record are a record error, and that meter verifies nothing
    (`Formats.EnergyMeterIndex`).
  - *Bounded archives.* At most 5 levels of nesting, 1000 entries and 50 MiB
    decompressed (`IO.ArchiveReader`, `IO.ArchiveLimitException`); a file beyond a
    limit, or one that does not decompress, is kept with its error instead of dropped.
  - *Lossless merges.* `IO.ChargeTransparencyRecordMerger` keeps the warnings, errors
    and unreadable data sets of every record, the first id, context and description,
    and the actual earliest begin and latest end, compared as instants.
  - `DocumentSignatureResult.ExcludedProperties` reports which properties a document
    signature left out, without changing the caller's array.

- **A reading's result is never read from a file.** `MeasurementValue.TryParse` used to
  keep the `result` a charge transparency record stored for a reading, as ChargyCore.TS
  did. The OCMF session verifier takes a reading as verified by the OCMF document it was
  read from and only collects that result, so a CTR JSON whose OCMF readings claimed
  `ValidSignature`, with no signature, key or document behind them, verified as
  `ValidSignature`. Such a session is now `Unvalidated`, and readings no verifier gets to
  show no result. Upstream drops the stored results on import as well.

- **A record written out as CTR JSON verifies again when it is read back in**
  (ChargyCore.TS 0.22.2). `MeasurementValue.ToJSON()` now writes what a reading says in
  the terms of its format, under upstream's names: the original `ocmfDocument`,
  `edl40Document` or `pcdfDocument` with the key it was checked against, the OCMF fields
  of a reading, and the snapshot fields of a BSM reading. A reading read from JSON keeps
  them as `MeasurementValue.FormatProperties`, and its verifier checks it again from the
  original signed data, never from a status the file states: OCMF, EDL40 and PCDF parse
  and verify the original document as the import does, and the reading shown has to be
  one that document signs (time, value, meter status, pagination, OBIS code and unit),
  or it is `InvalidMeasurement`. A reading without its original document stays
  `Unvalidated`. BSM checks the snapshot signature over the fields the reading states.
  The same applies to Alfen, EMH (also from an EDL container) and Mennekes, whose
  signed fields are now written as well. A value with more digits than a JSON number
  keeps is written as text. The unit of a BSM measurement (`Wh`), the pagination of an
  EDL40 reading (a number), the clock status of an OCMF reading (`unknown`, not `U`)
  and the status of an EMH reading (`infoStatus`) are written as upstream writes them,
  so ChargyCore.TS verifies these records, too. Records written before stay readable.
- **A BSM reading's displayed value must be the signed RCR.** The signature covers RCR,
  not the separate value that is shown; the import already compared them, and
  `BSMCrypt01` now does as well. A different value is `InvalidMeasurement`.
- **Every OCMF document of a session needs a valid pagination counter** (`T` or `F` and
  a number), not only the first one; otherwise the session is `InvalidSessionFormat`.
- **A malformed charge transparency record is reported instead of imported.**
  `ChargeTransparencyRecord.IsAChargeTransparencyRecord` checks upstream's shape:
  `chargingSessions` is an array of objects with a string `@id`, and `begin` and `end`
  are optional but strings when present. A JSON file with the CTR context that does not
  have it is `InvalidSessionFormat`, and in a batch import lands among the invalid data
  sets while the valid records are still merged. A record-level `begin` is no longer
  required.
- **Ed25519ctx needs a non-empty context.** Signing or verifying with `Ed25519ctx`
  without a context, or with an empty one, throws an `ArgumentException`, as RFC 8032
  advises and ChargyCore.TS 0.22.0 does; a signed JSON message whose `Ed25519ctx`
  signature carries no `context` verifies as `InvalidSignature`.

- **Every assembly records the commit it was built from** as `GitRepository` and
  `GitCommit` assembly metadata, marked `-dirty` when the working tree was not clean.

### Fixed

- **JSON is signed, hashed and archived as RFC 8785 requires.** Chargy used the canonical
  JSON of Styx, which is a format of its own. So a valid signature was refused when the
  document had an emoji, a no-break space or a similar character, a negative zero, a number
  such as `1e-7` or `1e21`, or an integer above 2^53. Reports and evidence packages with such
  content were refused as well, and an OCMF session had another id than in ChargyCore.TS and
  ChargyCore.RS. `JCS.Serialize` and `JCS.ToUTF8Bytes` are public. Published proofs of a meter
  key come from WWCP and still use the format of Styx, as WWCP does. What this port itself
  wrote before with such content has to be written again.
- **A published proof of a meter key may contain decimals with a zero at the end**, e.g. a
  price of `0.50`. WWCP hashes them as they are written. They were read as `0.5`, and the
  valid proof was refused.
- **A refused OCMF key stays in the record**, unless it is empty. An exported record gives
  the same result with the same reason when it is read again.
- **An OCMF signature that cannot be checked states why.** An unknown algorithm or encoding
  is `UnknownSignatureFormat` with `Verification_UnknownSignatureFormat`, and a signature
  that cannot be read has `Verification_SignatureMalformed`.
- The text for `Verification_SignatureMismatch` names both possible reasons: the data was
  changed, or the public key is not the right one.
- **White space around the signature of an OCMF document is allowed**, as in every other
  Chargy. An empty EdDSA or ML-DSA signature is `Verification_SignatureMalformed`. It was
  reported for its key.
- **A WWCP policy may require more witnesses than it lists.** `MeterTrustPolicy.HistoricalWWCP`
  threw an `ArgumentException`, so there was no report at all. Now the key trust of the
  session is `invalid-evidence`, as upstream reports it. Such a proof is still never accepted.
- Every error message has a German and an English text. Many were English only,
  e.g. `Invalid charging station manufacturer!`.
- The newer chargeIT container is checked like an `ocpi-2.1` container: charging
  station, meter, connector and costs. A missing country is no longer an error. Errors
  about the meter or the connector name the right field.
- The ids of conformity and calibration certificates no longer have to be URLs.
- `errors` and `warnings` of an exported record, and of its readings, are read again.
  They were written, but lost on import, and a BSM reading with errors could become valid.
- **ChargePoint records of ChargyCore.TS up to 0.27.0 verify with umlauts as well.** These
  versions stored the signed text as Latin-1, although the signature covers its UTF-8
  bytes. A station text with a byte order mark can be read, one that is not valid UTF-8 is
  refused, and an `original` that is not correct base64 is an `InvalidSignature`.
- **The OCMF details that several records agree on remain when they are combined.** They
  were dropped as soon as there was a second record. What differs, such as the tariff
  text, is still left out, so that it does not appear to belong to another session.

### Deviating from ChargyCore.TS

Deliberate, and listed with their reasons under "Deviations from ChargyCore.TS" in
[PORTING_PLAN.md](PORTING_PLAN.md). Every record that verifies upstream verifies
here as well, and the verdicts that differ are on records upstream declines to judge at
all, or on record JSON no implementation writes.

- A public key with explicit curve parameters is read here and refused upstream.
- A calibration laboratory key pinned with a `laboratoryCode` counts only for the
  certificates of that laboratory; upstream records the code without comparing it.
- An OCMF loss compensation is carried only when both `LR` and `LU` are present, and
  `Authorization.IdentificationStatusText` keeps the word a SAFE 0.1 record wrote in
  `IS`.
- A single record handed over alone is returned as it is rather than merged into a
  fresh one, so it keeps what the format put on it.
- A ZIP entry is held to the size its headers declare, and an entry that cannot be read
  is skipped rather than failing the whole archive. A gzip file that decompresses to
  nothing yields no entry.
- Energy is computed in `decimal`: 28 significant digits, and a threshold beyond that
  range saturates instead of becoming infinite.
- In record JSON, a counter written as text instead of a number is accepted for EDL40,
  OCMF and Mennekes, because this library wrote the one of EDL40 that way. The
  additional `statusMeter` of an EMH or OCMF reading must not contradict the signed
  status.
- CTR-EV findings carry upstream's codes and severities, but their details are worded
  here. A CTR-EV quantity with an uncertainty and more than 28 significant digits is
  not read, because Styx keeps metrological values as `System.Decimal`; a plain one is
  read exactly. A CTR-EV record needs an `@id` like every other record, and a record
  merged from several files lists no `electricVehicles`, although each session keeps its
  EV evidence and its verification.
