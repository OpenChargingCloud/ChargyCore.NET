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

### Added

- **The port of [ChargyCore.TS](https://github.com/OpenChargingCloud/ChargyCore.TS)**,
  following upstream up to `90250de` (v0.17.0 and the verification of POI-bound meter
  keys after it). Every one of the shared test fixtures is byte-identical with upstream,
  and the verification reports are compared line by line against upstream's golden files.

  - **Formats:** Alfen, Bauer (2 variants), ChargePoint (2 variants), EDL40 and
    ISA-EDL40 SML, EMH, GDF, Mennekes XML, OCMF v1.1 to v1.4 including the Bonner
    Eichrechtstage tariff text extension, and the Porsche Charging Data Format.
  - **Signatures:** ECDSA on secp192r1, secp192k1, secp224k1, secp256k1, P-256,
    P-384, P-521, brainpoolP256r1 and brainpoolP384r1; Ed25519 and Ed448;
    ML-DSA-44, ML-DSA-65 and ML-DSA-87, with FIPS 204 context strings.
  - **Representations:** plain files, the chargeIT, Chargy, SAFE XML, PTB, OCPI and
    generic XML containers, tar, ZIP, tar.gz and similar archives, and PDF/A-3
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
    operating system.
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

- **Every assembly records the commit it was built from** as `GitRepository` and
  `GitCommit` assembly metadata, marked `-dirty` when the working tree was not clean.

### Deviating from ChargyCore.TS

Deliberate, and listed with their reasons under "Deviations from ChargyCore.TS" in
[PORTING_PLAN.md](PORTING_PLAN.md). Every record that verifies upstream verifies
here as well, short of an SML file nested deeper than any meter writes one, and
the verdicts that differ are on records upstream declines to judge at all.

- OCMF on secp192k1, secp192r1, brainpool256r1 and brainpool384r1 verifies here and is
  `InvalidPublicKey` upstream, because the JavaScript curve library does not carry
  those curves.
- A public key with explicit curve parameters is read here and refused upstream.
- SML lists may nest at most 64 levels, because a deeper recursion ends a .NET process
  instead of raising an exception.
- An OCMF loss compensation is carried only when both `LR` and `LU` are present, each
  OCMF reading carries its own document's pagination counter, and
  `Authorization.IdentificationStatusText` keeps the word a SAFE 0.1 record wrote in
  `IS`.
- CTR-EV findings carry upstream's codes and severities, but their details are worded
  here. A CTR-EV quantity with an uncertainty and more than 28 significant digits is
  not read, because Styx keeps metrological values as `System.Decimal`; a plain one is
  read exactly. A CTR-EV record needs an `@id` like every other record, and a record
  merged from several files lists no `electricVehicles`, although each session keeps its
  EV evidence and its verification.
