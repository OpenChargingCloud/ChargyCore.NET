# ChargyCore.NET — Porting Plan

Porting [ChargyCore.TS](https://github.com/OpenChargingCloud/ChargyCore.TS) (v0.11.3)
to C# / .NET 10 as [ChargyCore.NET](https://github.com/OpenChargingCloud/ChargyCore.NET).

* **License:** AGPL-3.0-only (same as ChargyCore.TS)
* **Target framework:** `net10.0`
* **Test framework:** NUnit, in a separate test project
* **Dependencies:** [Vanaheimr Styx/Illias](https://github.com/Vanaheimr/Styx),
  [Vanaheimr Hermod](https://github.com/Vanaheimr/Hermod), BouncyCastle for all cryptography

---

## 1. What is being ported

Source inventory of ChargyCore.TS:

| Area | TypeScript files | LOC |
|---|---|---:|
| Charge transparency data formats | `OCMF`, `Alfen`, `EMHCrypt01`, `GDFCrypt01`, `BSMCrypt01`, `EDL40`, `Mennekes`, `chargePoint`, `PCDF`, `QIDigital_*`, `OCMF_BET_TariffTextExtension` | ~11,000 |
| Containers & orchestration | `chargy`, `chargeIT`, `SAFE_XML`, `PTBContainer`, `XMLContainer`, `qrCodeReader` | ~5,600 |
| Data model & helpers | `interfaces/*`, `ACrypt`, `SignatureCrypto`, `OCPI` | ~4,900 |
| **Total source** | 34 files | **~23,600** |
| Tests | 28 spec files | ~4,300 |
| Test fixtures | 265 files, of which **25 are `*.expected.txt` golden reports** | — |

Expected C# size: roughly 28,000–35,000 LOC, because the C# data model uses the
GraphDefined house style (`ToJSON()` / `TryParse()` per class) instead of bare
TypeScript interfaces.

### 1.1 Explicitly *not* ported

These exist only because ChargyCore.TS is consumed by a browser/Electron GUI:

* All `HTMLDivElement` rendering: `ACrypt.ViewMeasurement()`, `CreateLine()`,
  `CreateLocalizedLine()`, `AddToVisualBuffer()`, `chargyLib.CreateDiv/CreateDiv2`,
  `openFullscreen()` / `closeFullscreen()`.
  **Replacement:** a pure data `VerificationTrace` model (see §4.3) that a GUI can render.
  Nothing is lost — the same information is produced, just without DOM coupling.
* The dual browser/Node build split (`src/pdfjs/*`, conditional package exports).
  .NET needs one assembly; runtime-specific concerns become injectable interfaces (§4.5).
* `IChargingSession.GUI?: HTMLDivElement` and `setUILocale()`.

---

## 2. Solution layout

```
ChargyCore.NET/
├── ChargyCore.slnx
├── Directory.Build.props               settings and package metadata, shared
├── Directory.Build.targets             the packed README (needs IsPackable, so: targets)
├── LICENSE                             AGPL-3.0 (copied from ChargyCore.TS)
├── README.md  SECURITY.md  CONTRIBUTING.md  CODE_OF_CONDUCT.md
├── .gitignore  .gitattributes
├── .github/workflows/ci.yml
├── documentation/                      copied verbatim from ChargyCore.TS
│
├── ChargyCore/
│   ├── ChargyCore.csproj
│   ├── Chargy.cs                       orchestrator  (chargy.ts)
│   ├── ChargyLib.cs                    hex/OBIS/timestamp/byte helpers (chargyLib.ts)
│   │
│   ├── DataStructures/                 the CTR data model (interfaces/*.ts)
│   │   ├── ChargeTransparencyRecord.cs
│   │   ├── ChargingSession.cs
│   │   ├── Measurement.cs
│   │   ├── MeasurementValue.cs
│   │   ├── ChargingStationOperator.cs  ChargingPool.cs  ChargingStation.cs
│   │   ├── EVSE.cs  Connector.cs  EnergyMeter.cs
│   │   ├── Manufacturer.cs  DeviceModel.cs  Firmware.cs  Hardware.cs
│   │   ├── LegalCompliance.cs  Conformity.cs  Calibration.cs
│   │   ├── Tariffs/                    ChargingTariff, ParkingTariff, PriceComponent, …
│   │   ├── PublicKeys/                 PublicKey.cs, PublicKeyLookup.cs, KeyInfo.cs
│   │   ├── Results/                    SessionCryptoResult, CryptoResult,
│   │   │                               Warning, Error, all result enums
│   │   ├── ChargeTransparencyLiveLink.cs
│   │   ├── SimpleURL.cs
│   │   └── FileInfo.cs  ExtendedFileInfo.cs
│   │
│   ├── Crypto/
│   │   ├── ACrypt.cs                   abstract signature-verification base
│   │   ├── SignatureSuite.cs           ISignatureSuite + registry
│   │   ├── ECDSASignatureSuite.cs      secp192r1/224k1/256k1/256r1/384r1/521r1
│   │   ├── EdDSASignatureSuite.cs      Ed25519, Ed25519ctx, Ed25519ph, Ed448, Ed448ph
│   │   ├── MLDSASignatureSuite.cs      ML-DSA-44 / -65 / -87  (FIPS 204)
│   │   ├── Secp224k1.cs                (thin wrapper over BouncyCastle, see §4.2)
│   │   ├── PublicKeyParser.cs          DER/PEM/HEX SubjectPublicKeyInfo parsing
│   │   ├── CryptoUtils.cs              signed-JSON message sign/verify
│   │   └── VerificationTrace.cs        replaces the HTML "view" API
│   │
│   ├── Formats/                        one sub-directory per transparency data format
│   │   ├── OCMF/         OCMFFormat.cs, OCMFCrypt01.cs, OCMFDocument.cs,
│   │   │                 OCMFDocumentScanner.cs, OCMFMeasurement.cs,
│   │   │                 OCMFSignatureAlgorithm.cs, OCMFSignatureValidator.cs,
│   │   │                 OCMFSignatureDisplay.cs, OCMFBonnTariff.cs,
│   │   │                 OCMFChargeTransparencyRecord.cs
│   │   ├── Alfen/        Alfen.cs, AlfenCrypt01.cs
│   │   ├── EMH/          EMHCrypt01.cs
│   │   ├── GDF/          GDFCrypt01.cs
│   │   ├── BSM/          BSMFormat.cs, BSMCrypt01.cs, BSMSnapshot.cs,
│   │   │                 BSMMeasurement.cs
│   │   ├── ChargeIT/     ChargeITContainer.cs, ChargeITMeterValue.cs,
│   │   │                 ChargeITOperator.cs, ChargeITFormatChecks.cs
│   │   ├── EDL40/        EDL40Format.cs, EDL40Crypt01.cs, EDL40Document.cs,
│   │   │                 EDL40SignatureData.cs, EDL40Measurement.cs,
│   │   │                 SmlReader.cs, SmlValue.cs
│   │   ├── Mennekes/     MennekesFormat.cs, MennekesCrypt01.cs,
│   │   │                 MennekesChargingProcess.cs, MennekesMeasurement.cs
│   │   ├── ChargePoint/  ChargePointFormat.cs, ChargePointCrypt01.cs
│   │   ├── PCDF/         PCDFFormat.cs, PCDFCrypt01.cs, PCDFDocument.cs
│   │   ├── PTB/          PTBContainer.cs
│   │   ├── XMLContainer/ XMLContainerFormat.cs
│   │   ├── OCPI/         OCPIFormat.cs
│   │   └── QIDigital/    DigitalCalibrationCertificate.cs, DigitalCertificates.cs,
│   │                     DCCTypes.cs, DCCMeasurement.cs
│   │
│   ├── Containers/                     data *representations* (not formats)
│   │   ├── ChargeITContainer.cs        both chargeIT variants
│   │   ├── ChargyContainer.cs          multi-session ".chargy"
│   │   ├── SAFEXMLContainer.cs
│   │   ├── PTBContainer.cs
│   │   ├── XMLContainer.cs
│   │   └── Archives/  ZipReader.cs  TarReader.cs  GZipReader.cs  BZip2Reader.cs
│   │
│   ├── IO/
│   │   ├── ContentFormatDetector.cs    DetectAndConvertContentFormat pipeline
│   │   ├── IPDFAttachmentExtractor.cs  + PDFAttachmentExtractor.cs
│   │   ├── IQRCodeDecoder.cs           + ZXingQRCodeDecoder.cs
│   │   └── IURLResolver.cs             + HermodURLResolver.cs
│   │
│   ├── OCPI/                           OCPI tariff helpers (OCPI.ts)
│   └── Resources/                      i18n.json, validationRules.json (EmbeddedResource)
│
├── ChargyVerify/                       command line verifier, a worked example
│   ├── ChargyVerify.csproj
│   ├── Program.cs                      read the files, hand them to the detector
│   ├── CommandLine.cs
│   └── Report.cs                       ..., and print what came back
│
└── ChargyCoreTests/                    (naming follows HermodTests / StyxTests)
    ├── ChargyCoreTests.csproj
    ├── AChargyTests.cs                 base fixture + report formatter (testHelper.ts)
    ├── VerificationReportFormatter.cs
    ├── Formats/                        one test class per format
    ├── Containers/
    ├── Crypto/
    └── TestData/                       all 256 fixtures copied 1:1
```

**One type per file.** Every class, record, interface and enum lives in a file of its own,
named after it; only an enum or interface shares its file with its `…Extensions` class.
The tree above is the plan as it was drawn, and some of its files have since become one
file per type — `SignatureSuite.cs` is `ISignatureSuite.cs`, `SignatureSuites.cs` and
the files of the types they use, `DCCTypes.cs` is a dozen files, and so on.

**Namespace / assembly:** `cloud.charging.open.chargy` (+ `.DataStructures`, `.Crypto`,
`.Formats.OCMF`, …), matching the existing `cloud.charging.open.*` house convention;
tests live in `cloud.charging.open.chargy.tests`.

**Project references** (siblings on disk, exactly as Hermod already references Styx):

```xml
<ProjectReference Include="..\..\Styx\Styx\Styx.csproj" />
<ProjectReference Include="..\..\Hermod\Hermod\Hermod.csproj" />
```

---

## 3. Dependency mapping

| ChargyCore.TS | ChargyCore.NET |
|---|---|
| `@noble/curves`, `elliptic` | **BouncyCastle.Cryptography 2.7.0** (all six SEC curves incl. `secp224k1`, verified present) |
| `@noble/post-quantum` (ML-DSA) | **BouncyCastle** `MLDsaParameters` / `MLDsaSigner` (FIPS 204, verified present) |
| `asn1.js` | BouncyCastle `Asn1` / `SubjectPublicKeyInfo` |
| `decimal.js` | `System.Decimal` (28–29 significant digits ≫ what meter readings need); `Illias.WattHour` where the value is semantically energy |
| `moment` | `DateTimeOffset` + `Illias.Timestamp` / `DateTimeExtensions` |
| `DOMParser` | `System.Xml.Linq.XDocument` with namespace-agnostic local-name lookups |
| `JSON.parse` / JSON-LD | `Newtonsoft.Json.Linq.JObject` (what Illias' JSON helpers and `CanonicalJSON` are built on) |
| own `canonicalJSONStringify` | **`Crypto.JCS`** (RFC 8785). Until 2027-01-02 `Illias.CanonicalJSON` of Styx was used, which is another format, §7b. It stays for the proofs of WWCP in `PublishedMeterEvidence` only |
| own `I18NString` | **`Illias.I18NString`** |
| `IGeoLocation` | **`Aegir.GeoCoordinate`** |
| `fetch` (URL resolver, live link) | **Hermod** `HTTPClient` / SSE / WebSocket clients |
| `seek-bzip` | BouncyCastle `CBZip2InputStream` (verified present) |
| tar / zip / gzip | `System.Formats.Tar`, `System.IO.Compression` (BCL, no dependency) |
| `jsqr` + canvas/pngjs/jpeg-js | `ZXing.Net` + `SkiaSharp`, behind `IQRCodeDecoder` |
| `pdfjs-dist` (attachments only) | own minimal PDF `/EmbeddedFiles` reader behind `IPDFAttachmentExtractor` (see §4.5) |
| `vitest` | **NUnit 4.6.x** + `NUnit3TestAdapter` + `Microsoft.NET.Test.Sdk` (same versions as StyxTests) |

Everything ChargyCore.TS gets from JS crypto libraries is available in BouncyCastle 2.7.0 —
confirmed against the assembly: `MLDsa*`, `Ed25519ctxSigner`, `Ed448phSigner`,
`CBZip2InputStream`, `secp192r1`, `secp224k1`, `secp521r1`.

---

## 4. Key design decisions

### 4.1 Data model: interfaces → classes with `ToJSON()` / `TryParse()`

The TS `interface I…` shapes become C# classes in GraphDefined house style: immutable
properties, a static `TryParse(JObject, out T, out String?)`, and `JObject ToJSON()`.
This is the only way to round-trip JSON-LD faithfully *and* keep the public API idiomatic
for the other OpenChargingCloud .NET projects.

Enums (`SessionVerificationResult`, `VerificationResult`, `ErrorLevel`, …) map to C# enums
whose `ToString()` **must** stay identical to the TS string values, because those strings
appear verbatim in the golden test reports.

### 4.2 Cryptography

One `ISignatureSuite` abstraction over BouncyCastle covering all three families:

```csharp
public interface ISignatureSuite
{
    String            Algorithm          { get; }
    SignatureEncoding SignatureEncoding  { get; }

    SignatureKeyPair  GenerateKeyPair();
    Boolean           Verify(ReadOnlySpan<Byte> Message,
                             ReadOnlySpan<Byte> Signature,
                             ReadOnlySpan<Byte> PublicKey,
                             SignatureOptions?  Options = null);
    Byte[]            Sign  (ReadOnlySpan<Byte> Message,
                             ReadOnlySpan<Byte> PrivateKey,
                             SignatureOptions?  Options = null);
}
```

`secp224k1`: ChargyCore.TS ships a hand-written BigInt implementation because JS libraries
did not offer that Koblitz curve. BouncyCastle *does* (`SecNamedCurves.GetByName("secp224k1")`),
so `Secp224k1.cs` becomes a thin wrapper. The hand-rolled arithmetic is dropped — but the
existing secp224k1 test vectors are ported to prove equivalence before the old code goes.

### 4.3 `VerificationTrace` — replacing the DOM "view" API

`ACrypt.ViewMeasurement(…, HTMLDivElement×8)` exists to show *which bytes of the signed
buffer correspond to which field*. That is genuinely useful data, so it is kept — as data:

```csharp
public readonly record struct TraceLine(String  Id,            // i18n key or literal label
                                        String  Value,         // human-readable value
                                        String  ValueHEX,      // its hex bytes
                                        Range   BufferRange);  // position in the signed buffer

public sealed class VerificationTrace
{
    public IReadOnlyList<TraceLine>  Lines               { get; }
    public ReadOnlyMemory<Byte>      SignedBuffer        { get; }
    public ReadOnlyMemory<Byte>      HashedBuffer        { get; }
    public ReadOnlyMemory<Byte>      PublicKey           { get; }
    public ReadOnlyMemory<Byte>      ExpectedSignature   { get; }
    public CryptoResult              Result              { get; }
}
```

`ACrypt` then exposes `VerifyMeasurement(...)`, `VerifyChargingSession(...)` and
`TraceMeasurement(...)` — no UI types in the core library.

### 4.4 Modern .NET ("Span & friends")

The binary-heavy code is exactly where this pays off. ChargyCore.TS builds fixed-size
signature buffers with `DataView` + `SetHex/SetUInt32/SetTimestamp/SetText` helpers
(`chargyLib.ts`, `EMHCrypt01`, `GDFCrypt01`, `BSMCrypt01`, `Alfen`, `EDL40`).

* `stackalloc byte[N]` + `Span<Byte>` for every signature buffer (they are all ≤ a few hundred bytes)
* `System.Buffers.Binary.BinaryPrimitives` instead of manual `getInt32Bytes()` / endian juggling
* `Convert.FromHexString` / `Convert.ToHexStringLower` instead of the hand-rolled hex helpers
* `ReadOnlySpan<Char>` + `MemoryExtensions.Split` for OCMF / PCDF / Alfen text parsing — zero-allocation tokenizing
* `SearchValues<Char>` for hot scanning paths
* `[GeneratedRegex]` source generators for the OBIS regex and friends
* `FrozenDictionary` for the i18n dictionary and the OBIS → measurement-name table
* `record` / `required` / `init` / primary constructors / collection expressions throughout
* Nullable reference types enabled, warnings as errors in CI

Async: TypeScript makes everything `async` because JS crypto is promise-based. In .NET,
parsing and verification are synchronous. Only genuinely I/O-bound APIs
(URL resolution, live-link transports) stay `Task`-based. This removes a large amount of
incidental complexity.

Code style follows Hermod/Styx: block-scoped namespaces, `#region` sections, aligned
declarations, `Byte`/`String`/`Boolean` BCL type names.

### 4.5 Pluggable runtime concerns

Two features drag in heavy or platform-specific dependencies. Both go behind interfaces
with a default implementation registered in `Chargy`'s constructor, so a consumer can
swap or omit them:

* **`IQRCodeDecoder`** — default `ZXingQRCodeDecoder` (ZXing.Net + SkiaSharp for
  PNG/JPEG/WEBP/GIF/BMP raster decoding; SVG QR codes are rasterized first).
* **`IPDFAttachmentExtractor`** — Chargy only needs the PDF/A-3 `/Names /EmbeddedFiles`
  name tree and its `FlateDecode`d streams; it never renders a page. A focused ~400 LOC
  reader avoids taking a PDF library dependency. `PdfPig` is the fallback if edge cases
  (object streams, encrypted PDFs, cross-reference streams) prove too costly.

---

## 5. Test strategy

### 5.1 The golden-file harness is the backbone

`tests/testHelper.ts` renders every parsed CTR into a **plain-text verification report**
and compares it line by line against a checked-in `*.expected.txt`, e.g.:

```
format: ctr
sessions: 1
session 1: 19
session 1 evseId: DE*GEF*EVSE*CHARGY*1
session 1 meterId: 0a01445a470033008506
session 1 status: ValidSignature
session 1 measurements: 1
measurement 1.1 name: ENERGY_TOTAL
measurement 1.1 obis: 1-0:1.8.0*255
measurement 1.1 status: unknown
measurement 1.1 values: 2
value 1.1.1 timestamp: 2019-04-05T14:54:50.000Z
value 1.1.1 value: 22675
value 1.1.1 signatures: 1
value 1.1.1 status: ValidSignature
…
```

This format is implementation-independent. So `VerificationReportFormatter.cs` is ported
1:1, all 25 `.expected.txt` files are copied **unchanged**, and the .NET port must
reproduce them byte for byte. That gives cross-implementation parity with ChargyCore.TS
as a hard, automatically-checked contract — not a hope.

`expect.soft` (report *all* differing lines, not just the first) maps to
`Assert.Multiple(() => { … Assert.That(actualLine, Is.EqualTo(expectedLine), $"line {i+1}"); … })`.

> **Watch out:** the expected timestamps are not uniformly formatted —
> `2019-06-26T08:57:44.337+00:00` (OCMF) vs `2019-04-05T14:54:50.000Z` (Alfen). They
> reflect how each parser normalizes its input via `moment`. The C# port must reproduce
> the per-format formatting exactly; this is the single most likely source of diff noise
> and gets a dedicated helper (`ChargyLib.FormatTimestamp`) plus focused unit tests.

### 5.2 Test project

* NUnit 4.6.1 + NUnit3TestAdapter 6.2.0 + Microsoft.NET.Test.Sdk 18.8.1 (identical to StyxTests)
* `<Using Include="NUnit.Framework" />`
* All 256 fixtures under `TestData/`, `CopyToOutputDirectory="PreserveNewest"`
* One `[TestFixture]` per TS spec file, ~151 test cases total:

| TS spec | NUnit fixture | cases |
|---|---|---:|
| `PCDF.tests.ts` | `Formats/PCDFTests` | 16 |
| `data-structures.test.ts` | `DataStructures/DataStructureTests` | 12 |
| `chargeIT.tests.ts` | `Containers/ChargeITTests` | 11 |
| `CryptoUtils.test.ts` | `Crypto/CryptoUtilsTests` | 11 |
| `ALFEN.tests.ts` | `Formats/AlfenTests` | 9 |
| `SAFE.tests.ts`, `CanonicalJSON.test.ts` | `Containers/SAFEXMLTests`, `JCSTests` | 8 each |
| `Mennekes` | … | 7 |
| `SimpleURLs` | `IO/SimpleURLTests` | 7 → 9 |
| `ChargeTransparencyLiveLink` | `ChargeTransparencyLiveLinkTests` | 3 → 10 |
| `ChargePoint`, `EMHCrypt01`, `OCMFVersions`, `SAFE_withChargyExtensions` | … | 6 each |
| `OCMFSessionIdentity` | `Formats/OCMFSessionIdentityTests` | 6 → 7 |
| `PublicKeyFiles` | … | 5 |
| `EDL40`, `OCMFTariffText` | `Formats/OCMFTariffTextTests` | 4 each |
| `OCMF`, `chargyInterfaces` | … | 3 each |
| `OCMFDiagnostics` + `OCMFErrorPropagation` | `Formats/OCMFDiagnosticsTests` (merged: three tests, one subject) | 3 |
| `PTBContainer` | … | 2 |
| `KEBA` | … | 1 |
| `OCMFModernSignatures`, `OCMF_BET_TariffTextExtension`, `OCPI` | table-driven fixtures | n |

### 5.3 Additional .NET-only tests

* Round-trip tests `ToJSON()` → `TryParse()` → `ToJSON()` for every data structure
* Signature-suite conformance tests per algorithm (sign → verify, tampered message → fail,
  wrong key → fail) including the ML-DSA and Ed448 paths
* `secp224k1` vectors proving the BouncyCastle wrapper matches the TS implementation
* Archive/PDF/QR extraction tests against the existing binary fixtures

---

## 6. Implementation phases

Each phase ends with a compiling solution and green tests, so progress is verifiable
at every step.

### Phase 0 — Repository & solution scaffolding ✅ **done**
Git repo, AGPL `LICENSE`, `README.md`, `SECURITY.md`, `CONTRIBUTING.md`,
`CODE_OF_CONDUCT.md`, `.gitignore`, `.gitattributes`, GitHub Actions workflow
(`.github/workflows/ci.yml`, which checks out Styx and Hermod as siblings),
`ChargyCore.slnx` + both `.csproj` files with the Hermod/Styx project references,
`i18n.json` + `validationRules.json` as embedded resources, all fixtures copied
into `ChargyCoreTests/TestData/` — 203 of them at the time, 204 since the v0.12.0
sync in `f3bab3c`, 236 since v0.13.0 brought the OCMF-Test-01 live link series, and
256 since v0.16.1 regenerated it, and 265 since `90250de` brought the POI session and
live session documents (see §7b); `c87d282` added none, and `7a3910f` added
`ALFEN/signed-negative-scale.alfen`, 266 in all.

Two additions over the original plan:

* `ChargyResources` and `AChargyTests` were written already, so Phase 0 could ship
  **8 scaffolding tests** instead of an empty test run. They assert that the embedded
  resources parse, that all the fixtures and all 25 golden reports reach the output
  directory, that binary fixtures survive byte-exactly (ZIP magic intact) and that the
  golden reports carry no CRLF. An empty green test run would have proven nothing.
* `.gitattributes` marks `ChargyCoreTests/TestData/**` as `-text`. End-of-line
  normalisation on a signed fixture invalidates its signature, which would surface much
  later as a puzzling "invalid signature" on Windows checkouts only.

*Exit:* `dotnet build ChargyCore.slnx` — 0 warnings, 0 errors;
`dotnet test ChargyCore.slnx` — 8/8 passed.

> Note: `TestData/dataStructures.ts` and `TestData/OCMF/versionTestData.ts` are
> TypeScript *test data definitions*, not charge transparency fixtures. They are kept
> as the reference for the C# table-driven fixtures written in Phase 1 and Phase 4,
> and are part of the fixture set asserted above. `versionTestData.ts` is now mirrored
> by `ChargyCoreTests/Formats/OCMFVersionTestData.cs`, whose seeded generator is the
> same one bit for bit — so both implementations are fed the same generated documents.

### Phase 1 — Foundation ✅ **done**
`ChargyLib` (hex, byte, OBIS, timestamp helpers — Span-based), the complete
`DataStructures/` model with `ToJSON()`/`TryParse()`, results & enums, i18n dictionary
loading, validation rules.
*Exit:* `DataStructureTests`, `chargyInterfacesTests` green (~15 cases).

### Phase 2 — Cryptography ✅ **done**
`ISignatureSuite` + ECDSA/EdDSA/ML-DSA suites over BouncyCastle, `Secp224k1`,
`PublicKeyParser` (DER/PEM/HEX), `CryptoUtils` signed-JSON messages on top of
canonical JSON, `ACrypt` base class, `VerificationTrace`.
*Exit:* `CryptoUtilsTests`, `JCSTests`, `PublicKeyFilesTests` green (~24 cases).

### Phase 3 — I/O & container pipeline ✅ **done**
`ContentTypes` (magic-byte sniffing), `ArchiveReader` (zip/tar/gz/bz2),
`PDFAttachmentExtractor` behind `IPDFAttachmentExtractor`, `QRCodeDecoder` behind
`IQRCodeDecoder`, `PublicKeyFiles`, `HTTPURLResolver` behind `IURLResolver`, and
`ContentFormatDetector` — the `DetectAndConvertContentFormat` state machine, with the
data formats plugged in through `ChargeTransparencyFormats`.
*Exit:* 86 cases green — the five chargeIT container variants, the ChargePoint
`secrrct` combination, nested archives, the SAFE PDF/A-3 invoice, the PNG/JPEG/SVG QR
codes, and the public key file handling end to end.

### Phase 4 — Formats, one directory at a time ✅ **done**
Ordered so each step unlocks the largest number of golden tests with the least new
infrastructure. Every step is a self-contained increment: format + its `ACrypt` + its tests.

1. **SAFE XML container + Alfen** ✅ **done** → `AlfenTests` (7). Note the plan miscounted here:
   the `SAFE-Testdata-*` fixtures carry **OCMF** payloads, not Alfen ones, so `SAFETests`
   and `SAFE_withChargyExtensionsTests` unlock with step 2, not this one.
2. **OCMF** ✅ **done** → `OCMFScannerTests` (14), `OCMFSecp192Tests` (4), `OCMFTests` (9).
   The session id is `"OCMF-"` plus the SHA-256 of `canonicalJSON({payload, signature})`
   per document, joined by a newline — the **canonical form, never the document text**,
   which upstream corrected in `456252f` after a Windows checkout rewrote the line
   endings of a pretty-printed fixture and gave the same record a different identity.
   Two further details matter: the hash is not `hashValue` (that follows the signature
   algorithm and is empty for the directly signing ones), and `begin`/`end` are ordered
   **by instant, not lexically**, because the timestamps keep the meter's own UTC offset.
   Documents are grouped by their session identity, which is what keeps two drivers on one
   meter from being merged into one bill. Until the sync with `abfdc36` (§7b) only the
   first group became a record.

   That correction is now pinned by `OCMFSessionIdentityTests`, ported later than the
   rest: the identity has to survive rewritten line endings, and — a step further than
   upstream tests it — reformatting the signed payload itself. That last one is the
   mechanism rather than a symptom, and it makes the independence explicit: reformatting
   *does* break the signature, which covers the payload character for character, and a
   record can stop verifying without becoming a different charging session.

   Writing it turned up that `OCMF-DZG-01.ocmf` holds **two** concatenated documents, so
   splitting an OCMF file on its separator is only unambiguous for a single-document
   one. The scanner never had this problem — it tracks JSON nesting rather than
   counting separators — but a test that did it naively passed a truncated document to
   the parser and blamed the identity for changing.

   The remaining OCMF sub-features were pulled in afterwards, see step 10.
3. **EMH + EDL40 (SML)** ✅ **done** → `EMHCrypt01Tests` (6), `EDL40Tests` (12).
   EDL40 is the only format that is *never* detected on its own: an SML message carries
   no public key, so it can only be read inside a container that supplies one. It
   therefore has no slot among the text formats and is reached solely through the SAFE
   container — which is also why `EDL40/edl-40-0*.xml`, which declare no signed data
   format, never reach the pipeline and are tested by parsing them directly.
   The layout deduces its own curve from the lengths of key and signature (48 bytes of
   key → secp192r1 with a 24 byte hash, 64 → secp256r1 with 32), and the meter signs
   its *own local time*, not the UTC instant behind it. An ISA document is already a
   whole charging session: start and stop reading sit in one signed block, so unlike
   every other format this one does not insist on two documents.
   Beyond the four upstream tests, the unused ISA fixtures are now covered: two of them
   are genuine tampering and are reported as invalid, two are incomplete transactions
   whose signatures nevertheless hold, and `isa-edl-40p-veri-fail` is byte-for-byte
   identical to `isa-edl-40p-ok` — its "failure" lives only in the container's unsigned
   `context` attribute, which must never be allowed to downgrade a signature.
4. **chargeIT container + BSM + GDF** ✅ **done** → `ChargeITTests` (13), `GDFCrypt01Tests` (3).
   Two generations of the chargeIT container are in the field, and the older one
   declares no context at all — so recognising it means checking whether it has the
   right shape, and the share of those checks that passed becomes the record's
   certainty. That number is what separates "a damaged chargeIT file" from "not a
   chargeIT file", which are very different things to tell somebody holding a receipt.
   BSM is the first format whose measurement reports **several quantities under one
   signature** — energy since the session began, the meter's lifetime total, and
   momentary power — so `Measurement.Name` and `.OBIS` had to become optional and
   the parts name themselves per `Phenomenon`. The golden files say so directly:
   they print `name: undefined`.
   The two `chargeIT/bsm/ocmf*.xml` fixtures are not chargeIT at all — the path is
   SAFE XML to OCMF, and only the meter is a BSM. They passed unchanged, but the
   identification flags they carry did **not** reach the record: the verification
   report does not print them, so the golden files could not catch it. That gap is
   why upstream asserts them separately, and it is now closed here too.
   GDF is ported but has no fixture in either implementation. Its tests confirm the
   plumbing — dispatch, curve, full-hash verification — and say plainly that they
   cannot confirm the byte layout, because they sign the very buffer this port builds.
5. **Mennekes** ✅ **done** → `MennekesTests` (7).
   The only format that describes whole *charging processes* rather than a stream of
   readings: each one carries exactly two signed readings plus the token the driver
   authorized with, so there is nothing to reassemble into sessions — the document
   already says which readings belong together.
   Which is exactly why it needs checks a signature cannot give. The meter signs each
   reading on its own, so two perfectly genuine readings from two *different* charging
   processes would both verify, and billing the difference between them would be
   wrong. The event counter, the page numbers and the direction of the reading are
   what tie them together, and a process failing those is reported as
   `InvalidMeasurement` rather than as a bad signature — the signatures are real, and
   saying otherwise would accuse the meter of something it did not do.
   Two details: the meter signs *the time it displays*, so the stated UTC offset is
   added rather than applied, and a 50 byte signature is not a longer signature —
   only its first 48 bytes are checked, and the other two belong inside the signed
   block where a 48 byte signature puts the event counter instead.
6. **ChargePoint** ✅ **done** → `ChargePointTests` (18).
   The only format that signs the *document* rather than the readings: the bytes of
   "secrrct", with the signature alongside in "secrrct.sign". So the readings carry
   no signatures of their own and are labelled by their place in the session —
   `StartValue`, `StopValue` — rather than as valid or invalid. They are as good as
   the document and no better, and saying "valid signature" about one would claim
   evidence that does not exist.
   Both upstream fixes from §7b landed with it: the public-key fallback stops at the
   first key that verifies, and the hash variable is spelled `sha384Value`.
   Two shapes exist. Upstream tests only the newer one, so the older *invoice* shape
   — tariffs, parking periods, and a charging session whose span has to be worked out
   from the line items — had no coverage in either implementation. It does now: six
   tariff variants on both curves, twelve records, all verifying. Whether a variant
   records a parking period is stated per case, because the ones billed purely by
   time or energy do not, and a test that expected parking everywhere would have to
   be weakened until it checked nothing.
7. **PCDF** ✅ **done** → `PCDFTests` (17).
   A whole charging session on one line: fourteen parenthesised fields, the last of
   which signs the thirteen before it. What is signed is the document's **text** up
   to the signature — not a reassembled buffer — which makes verification unusually
   direct and leaves nothing in the layout to get subtly wrong. The layout *is* the
   document.
   What can go wrong instead is everything the fields claim, and those faults arrive
   in groups: a meter that lost its clock reports several impossible things at once.
   So they are collected and reported together rather than one at a time.
   Unlike every meter format, PCDF needs no second reading — it states the energy
   delivered during the session directly rather than as the difference between two
   meter states, so one reading is the whole answer.
   The document carries its own public key. That is not circular, but it does mean a
   key handed over alongside is a second opinion rather than a missing piece: when
   the two disagree the reading stops, because there is no honest way to choose
   between them.
8. **PTB container + XMLContainer + KEBA** ✅ **done** → `ContainerTests` (10).
   KEBA is a SAFE XML container carrying **100 OCMF documents** that group into one
   charging session of 190 readings — by far the largest fixture, and it passed
   unchanged except for the session id (see below).
   PTB is a small envelope around two OCMF documents plus the one thing OCMF cannot
   say: where the charging station stands. Its schema is checked strictly and every
   violation reported at once, because the place is exactly what somebody would have
   to falsify to bill a driver for a session at a station they never visited.
   The `XMLContainer` is ported faithfully and **stops where ChargyCore.TS stops**:
   it reads the container, checks it for internal consistency — one key, one
   signature method, one encoding throughout — and then reports that it cannot turn
   the values into a charging session. Upstream leaves that conversion as a ToDo, and
   inventing one here would mean claiming to verify something the reference
   implementation does not. A test pins that, so the day upstream finishes it, it says so.

   Two findings. The two `PTBContainer/*.expected.txt` files are **orphans in both
   repositories**: their report format (`format: ptb`, `energyDifferenceWh`) is
   produced by no code in ChargyCore.TS, and the three tests that would use their
   fixtures are `test.skip` — the fixtures are hand-made demo data that OCMF itself
   rejects. So the golden-file count is 23 reachable, not 25. A test pins that the
   PTB *envelope* accepts them and OCMF is what turns them down, since the fixtures
   are checked in, look usable, and are not.
   And OCMF was **discarding everything the container knew** — the address, the
   geographical location, the description, the firmware — rebuilding the charging
   station from identifications alone. No golden file prints an address, so nothing
   caught it. That is the whole reason a container exists, and an EV driver shown
   only a meter serial number had been told less than the file contained.
9. **QIDigital DCC/DCoA/DCoC + OCPI** ✅ **done** → `OCPITests` (4), `QIDigitalTests` (4).
   OCPI carries two shapes. The older is a thin envelope around a single signed OCMF
   value plus what the roaming protocol knows and the signed data does not. The newer
   declares itself as `ocpi-2.1` and is, field for field, the newer chargeIT
   container — so it is **handed to that reader** rather than copied, because two
   readers for one shape drift apart and an EV driver would then get a different
   answer depending on which name the file happened to carry. (ChargyCore.TS does
   copy it; `ChargeITContainer.TryParseNewContainer` is the entry point that makes
   delegation possible here.)
   The substance is the meter: the container describes it and so does the signed
   payload, and they are not equal. What the meter signed wins; the container may
   only fill the gaps. OCMF has no field for a manufacturer's web address or a
   hardware revision, so those can only come from the container — which is also the
   clearest evidence that the merge happened at all.

   The web address first went into `Manufacturer.Contact.Web`, for want of anywhere
   better. Upstream then arrived at the same merge independently in `7b7145a` and
   gave `IManufacturer` a `url` of its own, so this port followed: a contact's web
   address is where to write to about a device, and this is who the manufacturer is.
   The vendor homepages the other formats hardcode stay in `contact.web`, exactly as
   upstream keeps them.
   The three QIDigital files are **34 TypeScript interface declarations and nothing
   else** — no parser, no verification, no fixture, and referenced nowhere but
   `index.ts`. A TypeScript interface costs nothing at runtime; a C# data model has
   to be written out, so it is, with `TryParse`/`ToJSON` throughout and a round-trip
   test that says nothing was dropped and nothing invented. That is the only claim
   available without a real certificate, and it is stated as such.
10. **The remaining OCMF sub-features** ✅ **done** → `OCMFTariffTextTests` (4),
   `OCMFBETTariffTests` (20), `OCMFModernSignatureTests` (20), `OCMFVersionTests` (16),
   `OCMFDiagnosticsTests` (3). Deferred from step 2 and pulled in here.

   **The BET tariff text extension.** OCMF signs the tariff as free text in `TT`, which
   leaves an EV driver with a price they cannot check: `001;EUR;100;59;10;120` states
   what was charged only to somebody who already knows what the fields mean. The three
   profiles agreed at the Bonner Eichrechtstage give that string a meaning, and
   `OCMFBonnTariff` turns it into an ordinary charging tariff — the same shape a roaming
   platform would have delivered, except that this one arrived inside the meter's
   signature. A text that is *not* one of the three profiles is not an error: `TT` was
   free text before the extension existed and still is, so it becomes a tariff carrying
   only its own identification. Nine fixtures with expected mappings shared with
   ChargyCore.TS pin the result, and each fixture's signature is checked against the key
   it ships with — by BouncyCastle directly, not through Chargy, because a fixture is
   only evidence of something if it is what it claims to be.

   **What the payload says beyond the readings** now reaches the record.
   `OCMFChargeTransparencyRecord` carries an `OCMFInfo` with the gateway, the meter, the
   tariff text and its interpretation, the controller firmware and the loss
   compensation; `OCMFMeasurementValue` carries the pagination counter, the transaction
   type, the error index or flags, the cumulated loss and the meter status. `LC` becomes
   the connector's cable, `CF` the charging station's firmware — but only where the
   document or the container actually **named** a station: where nothing did, Chargy
   invents one to hold the meter, and giving that invention a signed firmware version
   would attach a real fact to a device no file ever mentioned.

   **Errors reach the reading.** Every verification failure was already recorded on the
   document as a stable key plus, where there is one, a technical detail. Those errors
   are now copied onto each reading's `CryptoResult`, which is the difference between
   telling an EV driver "invalid" and telling them why — and between "the signature does
   not match", which says something about the charging session, and "this curve is not
   implemented", which says something about Chargy.

   **The version matrix.** The fixtures in this repository come from the meters somebody
   happened to send a file from, which leaves whole OCMF versions covered by nothing.
   `OCMFVersionTestData` generates one signed document per version, every field holding a
   different value, and reads it back twice — with and without `FV`, because OCMF made
   the version optional. The generator is ChargyCore.TS's, reproduced down to the bit
   (FNV-1a seeding an xorshift32), so both implementations are fed the same documents;
   the signature is made here with a key derived from the same stream, since neither
   implementation signs deterministically and neither needs to.

   **Modern signatures.** Ed25519, Ed448 and all three ML-DSA parameter sets verify end
   to end, from a raw hex key and from the PEM the pipeline detects on its own. Each
   fixture's PEM is checked to be the SPKI wrapper of its own raw key, since two files
   claiming to hold the same key while holding different ones would make one half of
   these tests verify a document the other half cannot. `OCMFSignatureDisplay` was ported
   alongside: an EdDSA signature is r and s written one after the other and can be split,
   an ML-DSA signature has no components to split, and an ECDSA signature is a DER
   structure around two numbers — presenting all three alike would tell a reader that a
   value is something it is not.

   Two things were found along the way and fixed. `MergeChargeTransparencyRecords` built
   a fresh record even when a single file had held the only one, silently dropping its
   warnings, its certainty and everything a format-specific record carries: handing over
   a public key alongside a charging session cost the session half of what had been read
   out of it. And the `001-01__xss.ocmf` fixture, unused by either implementation, is now
   read: HTML and JavaScript inside payload strings have to arrive **untouched**, because
   those exact characters are what the meter signed and escaping them is the presentation
   layer's job at the moment of presentation.

### Phase 5 — Live link & online features ✅ **done, as far as there is anything to port**
→ `ChargeTransparencyLiveLinkTests` (10), `SimpleURLTests` (9).

Most of this arrived with the Phase 3 detector and only lacked tests, which is where
the two defects below came from. What the phase covers:

**A live link** is the one input that is not evidence: it is a list of addresses,
printed on a sticker anybody can replace, that somebody is being invited to contact.
`IsAChargeTransparencyLiveLink` therefore checks the whole document rather than only
its JSON-LD context, and does so through `TryParse`, so that the predicate and the
reader can never answer differently — a predicate saying yes where the reader says no
would send an application off to fetch data through a document nobody could read. A
transport Chargy cannot speak rejects the link entirely: keeping the readable ones
would leave an application believing it had been told everything. A link without a
timestamp is stamped when it is read, because live data is only worth something if its
age is known and a sticker carries no clock. (Both reversed with the upstream 0.15.0
sync, §7b: a transport that does not hold up is dropped, and a document without
`created` is not a live link.)

**A bare URL** is recognised from a text file and from a photographed QR code, and is
**not** contacted unless the application supplies a resolver. Following the link is
useful and it is also an observation — it tells the operator that this driver is
looking at this charging session, right now — so it happens only when asked. Only
`http:` and `https:` are accepted at all.

**`HTTPURLResolver`** is where Hermod earns its place, and it is the only genuinely new
code in this phase, so it is tested against a real socket rather than a stub: a local
`HttpListener` checks that the request really asks for `application/chargy`, that a
service answering with that content type comes back marked as one with its answer
attached, that anything else stays a bare URL, and that an unreachable service leaves
the URL as it was — an EV driver whose link is down has not thereby failed their
verification.

Two defects surfaced, both mine. `IsAChargeTransparencyLiveLink` checked only the
context while the structural validation sat in `TryParse`, so the published predicate
answered a weaker question than upstream's. And `TryParse` rejected a `timestamp` that
Newtonsoft had turned into a date on its own — the whole reason `ChargyLib.ParseJSON`
exists (§7a) — which would have cost any caller who reached the public API with a plain
`JObject.Parse` their live link. It now accepts a date token and renders it the way
Chargy writes instants; nothing here is signed, so nothing depends on the original
characters.

**What ChargyCore.TS declares but does not implement**, and therefore has no
counterpart to port:

| Declared | State upstream |
|---|---|
| The three transports (`https`, `httpSSE`, `websocket`) | Data model only. No client connects to any of them — `grep` over `src/` finds the transport types nowhere but in the interface that declares them. |
| `TOTPConfig` (`initialSharedSecret`, `timeStep`) | Data model only. No code computes a one-time password; the algorithm lives in the separate `DynamicQRCodes` repository. |

Both are carried faithfully as data: a link's transports, their weighted endpoint
lists and their TOTP configuration are read, kept and written back.

### Phase 5b — The live link client ✅ **done, and new rather than ported**
→ `TOTPGeneratorTests` (6), `LiveLinkEndpointTests` (9), `LiveLinkClientTests` (7).

A charge transparency file is written after the fact; a live link is the same evidence
while the car is still plugged in. `ChargeTransparencyLiveLinkClient` follows one and
reports what the station sends, over all three transports. **Every update goes through
the same pipeline as a file** — what arrives over a WebSocket is not more trustworthy
for having arrived quickly, so it is verified the same way, and the tests assert a
valid signature at the end of every transport.

Nothing here happens unless an application asks for it: this is the first part of
Chargy that opens a network connection on an EV driver's behalf.

**The TOTP was not written.** Hermod — already a dependency — implements the same
scheme as the Dynamic QR-Code reference implementations, together with a `TOTPConfig`,
a `TOTP` request header and clients that send it themselves. A second implementation of
one algorithm inside one dependency chain is exactly the drift that locks a driver out
of their own charging session, so ChargyCore only translates what a live link states
into what Hermod takes. What *is* tested here is the dependency, against the reference
implementation's own vectors: a one-time password is worth nothing unless the station
and the phone derive the same one, which makes those vectors a compatibility contract
of the same kind as the shared golden reports. Hermod passes all of them.

The password travels in the `TOTP` header, not in the address — an address ends up in
every server log along the way, which would outlive the ten seconds the password is
good for. The `{totp}` placeholder of the Dynamic QR-Codes convention is honoured where
a URL carries one, because there the address is all a QR code can hold.

Endpoints are chosen the way DNS chooses service records, which is what `priority` and
`weight` are named after: lower priority first, and equal priorities **drawn** in
proportion to their weight rather than sorted — a client that always took the heaviest
endpoint first would send every driver to one host and leave the weights meaning
nothing.

Two things are worth recording:

* **A polling loop must give up on an address that has never answered.** The first
  version kept asking, so a station whose first address was dead was never reached at
  its second — the fallback addresses were decoration. Once an address has answered,
  a failure is a moment with nothing new rather than a wrong address, and polling
  carries on.
* **All three transports go through Hermod.** The server-sent events did not at first:
  Hermod's HTTP client read a chunked `text/event-stream` response to its end before it
  returned, so a stream that never ends never returned, and this transport used the
  runtime's own HTTP client. Since Hermod hands over an event stream as it arrives,
  however it is framed, it is one stack: one DNS client, one judgement of the server's
  certificate, one way to send a one-time password, and no redirect followed to a host
  the live link does not name.

### Phase 6 — Polish & release ✅ **done**

**Documentation comments** were never a separate task in the end: `GenerateDocumentationFile`
has been on since Phase 0, so an undocumented public member has been a build warning
throughout and the build has run warning-free throughout. The one gap this phase found
was a `<param>` tag missing from `Authorization` after Phase 5 added a parameter to it —
which is exactly the kind of thing a compiler should be catching rather than a reviewer.

**`Directory.Build.props`** now holds what the two library projects had been repeating:
the target framework and language settings, the package metadata, deterministic builds,
symbol packages and the packed README. `IsPackable` defaults to **false** there and is
turned on per project, so a new project has to say that it wants to be published rather
than discover that it already is.

**`ChargyVerify`** is a command line verifier and a worked example of the API in one:
read the files, hand them to the detector, print what came back. It is deliberately thin
— every interesting decision belongs in the library, and an application should not have
to know that an OCMF string, a ZIP of chargeIT containers and a photograph of a QR code
are three different problems. It exits `0` when everything read verified, `1` when
something did not, `2` when the input was not charge transparency data at all and `64` on
a command line it could not parse, so it is usable from a script as well as readable by a
person. Numbers are printed culture-invariantly: a reading written as `50,387945` on one
machine and `50.387945` on the next cannot be compared, pasted into a bug report or piped
into anything.

It is tested like anything else — `CommandLineTests` (18) and `ChargyVerifyTests` (15),
added after the rest of Phase 6. Being a sample was not a reason to leave it out: the exit
codes and the argument grammar are the only interface a script has, and "it is only an
example" is exactly what nobody remembers once something depends on it. `Main` is called
in process with the console redirected, which covers the parsing, the wiring of the
detector, the report and the exit code — everything except the packaging of the
executable. Both exit-1 flavours are pinned separately, because they mean different
things: a record that was read and is not proven, and a record whose signature was
altered — the second one says so in words rather than merely withholding "verified".

**The README** gained a usage section, the command line section, and corrected status
tables — they still claimed Phase 4 was in progress and OCMF was next.

**Packaging** works: the two library projects pack with their documentation, the README
and a symbol package, and CI builds them as artifacts. Individually rather than
solution-wide, because Styx and Hermod are in the solution too. ChargyCore.NET is
consumed as a project reference, exactly as its own CI does and as Hermod consumes
Styx.

---

## 7. Risks & mitigations

| Risk | Mitigation |
|---|---|
| **Timestamp formatting drift** between `moment` and `DateTimeOffset` breaks golden files | Dedicated `ChargyLib.FormatTimestamp` with per-format behaviour + focused unit tests, tackled in Phase 1 before any format work |
| **Decimal formatting drift** (`decimal.js` `toString()` vs `System.Decimal.ToString()`), e.g. trailing zeros in `value 1.1.1 value: 268.978` | Explicit `FormatDecimal` helper mirroring `decimal.js` semantics + unit tests |
| **JSON property order / JSON-LD `@id`, `@context` keys** | `JObject` preserves insertion order; `Crypto.JCS` used wherever signatures depend on serialization |
| PDF/A-3 edge cases in the hand-rolled extractor | Interface-based; swap in PdfPig if the fixtures demand it — decision deferred to Phase 3 with a concrete fallback |
| Scope: ~24k LOC TS → multi-week effort | Strict phase boundaries; every phase leaves a building solution with more green golden tests than the previous one |
| Semantic drift from ChargyCore.TS over time | The 25 shared `*.expected.txt` files are the contract; any future TS change shows up as a .NET test failure |

---

## 7a. Findings from the port

Things discovered while porting that are worth knowing in ChargyCore.TS as well.

### The EMH and GDF signature buffers depend on the verifying machine's time zone

`chargyLib.SetTimestamp()` / `SetTimestamp32()` compute

```ts
timestamp.unix() + (addLocalOffset ? 60 * timestamp.utcOffset() : 0)
```

where `utcOffset()` is the offset of the **local time zone of whoever runs the
verification**, because `parseUTC()` returns `moment.utc(...).local()`.

`EMHCrypt01` and `GDFCrypt01` use the default `addLocalOffset = true`; `Alfen`
explicitly passes `false`. So an EMH or GDF measurement that verifies in Germany
fails in Portugal, and vice versa — the fixtures happen to pass because they were
produced by German meters and are tested on German machines. A CI runner on UTC
would fail them.

ChargyCore.NET reproduces the arithmetic exactly, but takes the time zone as an
explicit parameter (`TimeZoneInfo`, defaulting to `TimeZoneInfo.Local` so the
default behaviour is unchanged). The tests pin `Europe/Berlin`, which makes them
reproducible everywhere, including the UTC CI runners.

The proper fix in both implementations is to carry the charging station's time
zone in the charge transparency record instead of guessing it from the verifier.
That is a data model change and out of scope for the port.

### Newtonsoft.Json rewrites timestamps unless told not to

Found while porting BSM. `JObject.Parse` turns every string that looks like a date
into a `DateTime`, and reading it back out as a string then yields .NET's rendering
rather than the one in the file. `"2021-11-30T12:38:47+01:00"` came back as the
empty string, and every BSM snapshot failed its own consistency check.

This is not a formatting detail. The meters sign their timestamps as text, several
formats keep the meter's own UTC offset in them, and `MeasurementValue.Timestamp`
is documented to preserve exactly what the parser produced. A re-rendered timestamp
is a different timestamp, and the reports shared with ChargyCore.TS print it
verbatim. Every JSON entry point now goes through `ChargyLib.ParseJSON`, which sets
`DateParseHandling.None` — and, while it is there, `FloatParseHandling.Decimal` so a
meter reading never becomes a binary float, and a check that nothing follows the
JSON object.

This has no counterpart upstream: `JSON.parse` leaves strings alone.

Numbers, however, must stay **doubles** — Newtonsoft's default. Reading them as
decimals looks like the safer choice and is not: a decimal remembers that a meter
wrote `0.00` rather than `0`, canonical JSON renders numbers the ECMAScript way,
and the OCMF session identity is a hash over that canonical form. Preserving the
trailing zeros gives the same charging session a different identity from the one
every other implementation computes, which is exactly what the KEBA golden file
caught. The precision a double costs is irrelevant here — meter readings stay far
inside the fifteen significant digits a double round-trips exactly — while the
identity is not negotiable. `FloatParseHandling.Decimal` was added speculatively
alongside the date fix and has been removed again.

### `getInt64Bytes()` is a 32 bit conversion

JavaScript bitwise operators coerce to signed 32 bit, so `getInt64Bytes()` emits
eight bytes but sign-extends everything at or above 2^31 and wraps to zero at
2^32. Verified against Node: `2147483648` → `ffffffff80000000`, `4294967296` →
`0000000000000000`.

Harmless for real meter readings, which stay well below 2^31, and faithfully
reproduced by `ChargyLib.GetInt64Bytes` so that genuine measurements keep
verifying. Worth a bounds check in both implementations rather than a silent wrap.

*Since `cc2c2f7`/`0946b61` (ChargyCore 0.19):* upstream writes meter readings with
`SetUInt64D` / `SetInt64D`, true 64 bit with a range check, and so does this port
(`ChargyLib.SetUInt64D` / `SetInt64D`, little-endian when reversed). A reading that
does not fit its register — a fraction, `-1` on an unsigned one, `2^64 - 1` on a
signed one — is `InvalidMeasurement`. `GetInt64Bytes` is left to the timestamps,
where upstream still uses `getInt64Bytes()` too.

### Merging one record into a fresh one loses what the format put on it

`MergeChargeTransparencyRecords` builds a new record and copies the fields it
knows about. Its own comment says as much — *"the CTRs might have different
@context values and additional context/format specific data!"* — and the case
where it costs something is not an exotic one: an EV driver hands over a charging
session **and its public key**, which is the ordinary way to verify anything. Two
files, one record, and the merge runs.

What does not survive the copy is everything the merge has no field for: the
record's warnings, its certainty, its overall status, and — once a format carries
more than the common model, as OCMF now does with its payload block — the
format-specific data the comment already anticipated.

This port returns the record itself when exactly one file held one, because there
is nothing to merge in that case; the public keys and unreadable files are added
to it. Worth the same in ChargyCore.TS.

*Since `7a3910f` (ChargyCore 0.19.1):* upstream still merges into a fresh record,
but no longer loses anything on the way: warnings, errors and unreadable data sets
are appended, the first id, context and description win, and begin and end are
the earliest and latest instants rather than the first strings.
`IO.ChargeTransparencyRecordMerger` does the same here for two records or more;
the single-record shortcut stays (§8).

---

## 7b. Upstream changes to track

ChargyCore.TS is being worked on in parallel. Changes that land there after a
part of this port was written have to be carried over deliberately, because the
golden reports alone will not catch a behavioural difference in a code path no
fixture exercises.

### `46eec22` — "Fix secp521r1 typo and repair the verify pipeline"

Baseline of this port moved from `f6b3b3b` to `46eec22`. Four changes matter:

* **`IECCurves.secp512r1` → `secp521r1`** — already the case here; `ECCurve`
  keeps accepting the misspelling on input for records written before the fix.
* **`chargePoint.ts` public key fallback** — a `break` was added so the first
  matching public key wins. Without it, when no key matched the EVSE Id and all
  available keys were tried as a fallback, a later non-matching key overwrote an
  already successful result. ✅ Ported with the fix in Phase 4 step 6.
* **`CryptoUtils.signJSONMessage` verifies before attaching** — a signature that
  does not validate is no longer left behind in the caller's message.
  **Phase 2.**
* **`CryptoUtils.signJSONMessage` returns `signaturesCreated > 0`** — signing
  with only unusable key pairs used to report success, so callers could mistake
  an unsigned message for a signed one. **Phase 2.**

`tests/fixtures/OCMF/versionTestData.ts` changed with it and has been re-synced;
all 203 fixtures are byte-identical with upstream again.

### `9338dae`…`8d7735e` — the timestamp, secp224k1 and CI batch

Baseline moved to `8d7735e`. No fixture data changed. What matters here:

* **`4d9f778` — the signed timestamp offset** ✅ **ported.** This is the bug
  reported in §7a, and upstream fixed it more thoroughly than proposed: a
  timestamp ending in a numeric offset (`…+01:00`) states the offset the meter
  used and wins; a `Z` suffix or no zone says nothing about the meter, so
  Europe/Berlin is resolved for that instant, daylight saving included. Upstream
  confirms the impact — under UTC, five chargeIT tests reported
  `InvalidSignature` for a valid record.

  `ChargyLib.MeterLocalTime()` now mirrors this, `MeterTimeZone` is
  Europe/Berlin, and the parameter is called `AddMeterOffset` rather than
  `addLocalOffset`: the offset is the meter's, never the verifying machine's,
  and conflating the two is what caused the bug.

* **`6dac201` — secp224k1 hardened.** `validate()` is the only production
  method and now fails closed: `r`/`s` must be strictly positive (the old
  `== 0` check let negative values through), and the public key is checked to
  be a point on the curve before it reaches the group arithmetic. Any failure
  returns `false` instead of throwing, so a caller trying several candidate keys
  is never interrupted. `Sign()` and `PublicKeyGenerate()` are documented as not
  for production — not constant time, caller-supplied nonce.
  **Phase 2:** the BouncyCastle wrapper gets the point validation for free, but
  must keep the fail-closed contract and the strict `r`/`s` bounds.

* **`7ad9897` — `sha385Value` → `sha384Value`.** A misspelled variable, not a
  behavioural change, but the name is worth carrying over correctly.
  **Phase 4** (chargePoint).

* `9338dae` (PDF.js 6.2 API), `2ddd0d5`, `47ff213`, `a367fb7`, `503a16d`,
  `0dab5cb`, `cbd16f6`, `8d7735e` — dependency, CI and README changes with no
  counterpart in this port.

### `dbe61c0`…`3ede921` — the OCMF session identity, and a Windows checkout

Baseline moved to `3ede921`, which is upstream v0.12.0 plus two follow-ups. Eight
commits: two changed behaviour, one changed fixture data, one was answered here in
its own way, and four are npm work with no counterpart. All of it has landed — this
entry records where, because a register that stops at `8d7735e` reads as if nobody
had looked since.

* **`dbe61c0` — the session identifier and the time span** ✅ **ported** (`a079167`,
  fixtures in `f3bab3c`). The charging session built from OCMF carried a hardcoded
  `@id` that reached ten golden files with the same value, so the field identified
  nothing; it is now `"OCMF-"` plus a SHA-256 over the documents. `begin` and `end`
  were the literal `"?"` and are now the earliest and latest reading, **ordered by
  instant rather than lexically**, because the timestamps keep the offset the meter
  reported and would otherwise sort by their local reading. Substance in Phase 4
  step 2.

* **`456252f` — hashed over the canonical record, not over its text** ✅ **ported**
  (`6f56f29`). Upstream's Windows CI leg had been red on every push since `dbe61c0`:
  the id was hashed over the document text, the pretty-printed DZG fixture arrives
  there with rewritten line endings, and the same record therefore got a different
  identity. Not a Windows quirk but the wrong choice of input, which that platform
  merely exposed — pretty-printed against minified would diverge on one machine just
  as much. It now hashes `canonicalJSON({payload, signature})` per document, joined
  by a newline, which is the canonical form signature verification had been using all
  along. Upstream also removed a stray NUL byte from the old separator, which is why
  the published identifiers could not be reproduced from the printed source.

* **`1f3684e` — a real "IF" fixture instead of a duplicate** ✅ **carried**
  (`f3bab3c`). `ocmf_withoutIF.xml` was a byte-identical copy of `ocmf.xml`, and the
  intended pair was the wrong way round: the real BSM WS36A document carries no
  identification flags, so it *is* the "without" case. The generated and separately
  signed `ocmf_withIF.xml` supplies the branch no fixture had exercised. The fixture
  set moves 203 → 204 files, which is the added generator script; the golden reports
  stay at 25, since the expected file was renamed along with its fixture.
  `ChargeITTests.TheIdentificationFlagsReachTheRecord` asserts both directions,
  because the verification report does not list the flags and would not have covered
  them.

* **`7b7145a` — the OCPI container merge** ✅ **done** (`9da4dd5`), see Phase 4
  step 9.

* **`3ede921` — line endings pinned** — already covered here, differently, and since
  Phase 0 (`47c86c7`, a day earlier). Upstream normalises the whole repository
  (`* text=auto eol=lf`) and then lists the binary exceptions; this port marks the
  entire `ChargyCoreTests/TestData/**` tree `-text`, so no heuristic reaches a signed
  fixture at all. Verified rather than assumed, the way upstream verified its own: a
  worktree checked out with `core.autocrlf=true` yields every fixture byte for byte —
  `ocmf.xml` 2058 bytes either way, the golden reports unchanged — while `.cs` and
  `.md` do pick up CRLF, which nothing here depends on, the golden comparison
  normalising both sides before it looks (`ChargyCoreTests/AChargyTests.cs:224`).

  What this port did not have was the leg that caught the bug — CI ran on
  `ubuntu-latest` alone. It now runs the same two legs as the Styx and Hermod gates:
  **Windows and Debian 13**, the latter in a `debian:13` container on an Ubuntu
  runner, because Debian is what this code runs on in production and GitHub offers no
  Debian image. `fail-fast: false`, so that a red Windows leg cannot cancel Linux or
  the other way round — which is precisely the situation upstream was in. Ahead of the
  build, both legs hash every tracked file on disk with the filters switched off and
  compare it against the blob the repository holds: asking git for a diff would apply
  the very filter under suspicion to both sides and always come back clean.

  The non-fixture files are measured too, as the control that decides whether the
  fixture result means anything, and the first Windows run answered that question
  outright: `core.autocrlf` is **`true`** on the GitHub Windows image, **197 of the
  202 other tracked files were rewritten on checkout, and 0 of the 204 fixtures
  were.** So the exposure upstream closed in `3ede921` is not hypothetical here
  either — without `.gitattributes` the signed material would arrive altered on that
  runner — and the leg reports a fact rather than performing a ritual. On Linux
  nothing is converted at all, and the step says so in the log instead of letting a
  green line imply more than it shows.

  561 tests pass on both platforms.

* **`77d1917`, `e4ab74e`, `c0ad03c`** — the inert `.npmignore` removed, the Noble
  stack moved to `@noble/curves` 2.3.0 together with `@noble/post-quantum` 0.7.0 so
  that every copy deduplicates, and release 0.12.0. No counterpart: the cryptography
  here is BouncyCastle and the packaging is NuGet. One habit is worth taking over
  regardless — upstream keeps a `CHANGELOG.md`, and this port does not yet.

All 204 fixtures are byte-identical with upstream again, file names and checksums
compared across both trees.

### `1f033a5`…`96a6c56` — the live link grows up, and OCMF learns several keys

Baseline moves to `96a6c56`, upstream v0.13.0. Thirteen commits ignoring the merges:
five changed behaviour, one replaced the live link fixtures wholesale, one added
documentation, and the rest are npm work and version bumps.

* **`022c30b` — `timestamp` → `created`, `transports` → `liveTransports`** ✅ **ported.**
  The names now say what the properties are, and there is deliberately no fallback to
  the old ones. Here that is `Created` and `LiveTransports`, the JSON names they read
  and write, and the stamp the detector puts on a link that arrives without one. A
  document still using the old names remains a live link — both properties are optional
  — and says nothing this reader looks at, right down to a transport that would have
  been rejected under the new name. `The_old_property_names_are_read_by_nobody` states
  that outright, because "accepted" and "read" are easy to confuse in a type guard.

* **`022c30b` — the fixtures replaced by a generated series** ✅ **carried.** The
  hand-maintained live link is gone; `ChargeTransparencyLiveLink_1.json` is now byte-
  identical with the last of twenty documents describing one 22 kW AC session, each
  signed as a whole by an ECDSA and an Ed25519 operator key and chained to its
  predecessor by hash. 32 new files, so the fixture set moves 204 → 236. The series is
  the first fixture with a shape this port had never seen, and three tests moved with
  it: the websocket transport lost its priority-20 fallback endpoint, so
  `TheFixtureIsOrderedTheWayItReads` now asserts two endpoints rather than three — the
  priority rule itself stays covered by `TheLowerPriorityIsTriedFirst`, which builds its
  own transport and does not depend on a fixture keeping that shape.

* **`3a2d3ad` — the parts named as a charge transparency record names them.** The
  position and the address moved onto the charging station, the meter and the connector
  below an EVSE below it, `contract.id` became `contract.@id`. Upstream's interface
  declares none of this and nothing there had to change: a live link *is* its JSON
  object in TypeScript. Here the reader is typed, and two things followed.

  **`GeoLocation` and `Connector` are read from the charging station** when the top
  level does not state them, and leniently — a malformed value there is ignored rather
  than fatal. The top-level properties keep the strict contract, because those are the
  ones the type guard validates; refusing a usable list of addresses over a bad
  coordinate inside a station block nobody validates would be stricter than upstream for
  nothing. Without this the verifier's `located at:` line would have silently gone
  missing for every document written since `3a2d3ad`, which is the same "answered a
  weaker question" failure §7a records.

  **The whole document is kept and written back unchanged** (`OriginalJSON`). The new
  fixtures are signed over themselves with the signatures excluded, so a reader that
  reassembled a link from its own model would drop the station, the operator, the meter
  and the meter values — and with them the bytes those signatures cover. This is not
  tidiness: it is the difference between a stored link that can still be checked and one
  that cannot. `ALiveLinkSurvivesBeingReadAndWrittenBack` compares the whole document,
  where before it had to excuse an empty `signatures` array.

* **`87f495f` — the signed meter values are read on demand** ✅ **ported** as
  `ContentFormatDetector.TryToParseLiveLinkMeterValues()`, which is where upstream's
  `Chargy.TryToParseLiveLinkMeterValues()` belongs here. It reads the plain textual OCMF
  form and nothing else, collects the public keys the document names for signing meter
  values — the operator's, then the meter's — and puts the result through the same
  `ChargeTransparencyRecordProcessor` every other record goes through. The live link
  stays a live link: the values are produced when asked for, to be shown next to it.

  The OCMF format is reached through the detector's own format slot rather than
  constructed on the spot as upstream does, so that an application which removed OCMF
  gets no meter values instead of getting them anyway — that slot being empty is how an
  application says which formats it will vouch for. The slot is typed
  `ITextChargeTransparencyFormat`, which takes one document and one key, so
  `IMultiDocumentChargeTransparencyFormat` was added beside it for the case a whole
  session actually needs.

* **`87f495f` — OCMF accepts several public keys** ✅ **ported.**
  `OCMFSignatureValidator.Validate(document, keys, encoding)` tries each candidate and
  keeps the first that verifies, clearing the previous attempt's verdict, errors and key
  first so a failure cannot be left behind for the next one — or for the report, if the
  last candidate is the one that holds. `OCMFFormat.TryParse` takes the keys as an
  enumerable; the single-key overload delegates to it and behaves exactly as before.

  This is not a nicety. In the OCMF-Test-01 session the meter signs the start and the
  end value while the operator signs the seventeen readings in between:
  `NoSingleKeyVerifiesTheWholeSession` measures that either key alone accounts for 17 or
  3 of the 20 readings, and both together for all of them, in either order. A reader
  that took the first key it found would tell an EV driver their sound session was
  mostly unproven.

* **`20b7f75` — an https transport may say how often to ask again** ✅ **ported.**
  `Transport.Refresh` is a `TimeSpan`, validated only on https, and on the other two
  transports `refresh` is an unknown property like any other. The live link client, which
  upstream has no counterpart to, polls at the period the document states and falls back
  to the interval it was configured with when the document states none. Upstream's
  "absence means: do not poll" is a statement about the format; turning it into a client
  policy would let a document silently override an interval a caller chose explicitly.

* **`b7848b3`, `8eea749`, `60372a5`** — a real RFID UID as the contract identifier, the
  Berlin PTB time server, the restored httpSSE transport. All three regenerate the
  series, and all three arrive here as fixture bytes.

* **`660ce7e` — the LiveLink format documentation** ✅ **carried verbatim**, the
  documentation tree being shared with upstream byte for byte. It is **stale there**:
  written a week before the renames, it still documents `timestamp` and `transports`,
  knows nothing of `refresh`, `signedMeterValues` or the station/EVSE containment, and
  its "Complete Example" is a document v0.13.0 reads as carrying no transports at all.
  Copied as it stands rather than corrected here, because a fix belongs upstream and a
  deviation in a shared tree has to be maintained forever — recorded so the discrepancy
  is not later mistaken for a porting error.

* **`1f033a5`, `5d646c3`, `c6a70b5`, `130a39c`, `96a6c56`** — npm updates, `@vanaheimr/cose`
  and `@vanaheimr/metrological-cbor` added, releases 0.12.1 and 0.13.0. No counterpart.

* **`CHANGELOG.md`** — upstream's 0.13.0 entry has nothing to land in: this port still
  has no changelog, which stays the open point §7c already records. Writing one that
  began here would describe a tenth of the history and imply the rest.

One thing this port did beyond the port, because leaving it undone would have made the
verifier lie: `chargy-verify` now reports the meter values a live link carries. They are
in the file, reading them costs no request and tells no operator anything, and the old
report said "nothing here has been verified" over a document holding twenty valid
signatures. The exit code follows the readings.

613 tests pass. All 236 fixtures are byte-identical with upstream, compared against the
repository blobs of `96a6c56` rather than against a working tree, since the checkout is
what the line-ending question above was about.

### `1129f34`…`29d1d01` — document signatures, a grid operator, and a tariff that changes

Baseline moves to `29d1d01`: upstream v0.16.1, plus the change to live link keys both
repositories made together. Twenty-five commits. All 256 fixtures are byte-identical with
upstream again, compared against the repository blobs: 29 changed — the regenerated
OCMF-Test-01 series, both live link documents, two fixture READMEs — and 20 are new, the
documents `__0020` to `__0034`, `OCMF-Test-01__LRLMs.json` and the four PEM files of the
grid operator. `documentation/` (four files) and `i18n.json` (297 messages) are carried
verbatim as well.

* **`3fd3fa3`, `ba2c868` — the signatures over a whole document** ✅ **ported** as
  `Crypto.DocumentSignatures`. Every entry of `signatures` is checked: the excluded
  properties are removed, the rest canonicalized per RFC 8785, the key resolved by its
  `keyId` under the document's own `keyIdGeneration`, the signature verified. Reading a
  live link through the detector fills `ChargeTransparencyLiveLink.SignatureVerification`
  and grades what did not verify into `Warnings` — unsigned is low, unknown key,
  unsupported algorithm and malformed are medium, a mismatch is high — each said once
  however many signatures fail the same way. Nothing refuses the document. The fixture is
  the proof that the canonicalization here produces upstream's bytes: both operator
  signatures, ECDSA and Ed25519, verify, and `chargy-verify` says so next to the
  addresses.

  Two differences, both deliberate. The outcome is kept in properties rather than written
  into the document, as upstream does with `signatureVerification` and `warnings`:
  `ToJSON()` hands back the document as it was signed. And a raw key is wrapped into its
  SubjectPublicKeyInfo for every curve and ML-DSA parameter set this library knows, where
  upstream carries fixed headers for P-256, P-384, P-521, Ed25519 and Ed448 — a key id
  upstream cannot compute is one this port can, never the other way round.

* **`9af1f4d`, `de4382d` — custom headers, and https polls by default** ✅ **ported.**
  `Transport.CustomHeaders` holds the literal value or the provider a header names, and
  is validated on every transport. The live link client, which upstream has no
  counterpart to, sends the literal ones with every request to that transport — the
  https poll, the server-sent event request, the WebSocket handshake — and never a
  provider's description, a field that is not an HTTP token or carries a line break, or
  one the request machinery owns (`Host`, `Content-Length`, the `Sec-WebSocket-*` fields,
  `TOTP`). A document says what it wants sent; it does not get to write the request.
  `Transport.DefaultRefresh` is upstream's ten seconds; the client's `PollingInterval`
  defaults to the same and still applies where the document says nothing, so a caller who
  configured another interval keeps it — the policy of `20b7f75`, unchanged.

* **`5696bd3`, `dc19037`, `c6baf4b` — what makes a document a live link** ✅ **ported**,
  and it reverses what this port did since Phase 5. A live link is its context — alone,
  or in a list naming it among extensions — a `created` timestamp and a `liveTransports`
  array. Everything optional is read where it holds up and dropped where it does not, a
  transport included: refusing the whole document over one bad transport made it fail as
  an "unknown format", which helps nobody. Reading no longer stamps a missing `created`,
  which recorded when the document was read; a document without one is not a live link.
  Endpoints are named in `urls` alone and `url` is not read; `Transport.URL` stays for
  transports built in code and is written as the first entry of `urls`. The TOTP
  configuration says `sharedSecret` and gained `validityTime`, `totpLength`, `alphabet`,
  `timestamp` and `hashAlgorithm`, all of which reach Hermod except `timestamp`, which
  is carried and not used; a hash algorithm Hermod does not know yields no password
  rather than a wrong one.

  The rest of `c6baf4b` and `dc19037` gives TypeScript shapes to documents upstream reads
  as plain JSON — the metrological text aliases, the topology ids, image URLs, an EVSE's
  power type and maximum, a key's usage and encodings, support messages. This port's
  model reads what it acts on, and a live link keeps its whole document in
  `OriginalJSON`, so nothing is lost by not modelling them. The top-level `imageURLs`,
  `geoLocation` and `connector` upstream dropped from the interface are still read where
  a document states them.

* **`fe5fbfb` — a TOTP hash algorithm is a string** — part of the above; the series
  re-signed with it arrives as fixture bytes.

* **`43aff9d` — a grid operator is a party to a charging session** ✅ **ported.**
  `GridOperator`, of which `@id` is all that is required, is read, written and merged
  as `ChargeTransparencyRecord.GridOperators`; a live link's `gridOperator` keys are
  collected for the document signatures. An operator's `contact`, `support` and
  `privacy` are optional now, upstream's reasoning being that no document carries them
  and nothing validates them — this port required them and dropped every operator that
  lacked one, so a record lost the party a driver would dispute a bill with.
  `ChargingStationOperator.Name` came along.

* **`a02c7a0` — a signed log message, and a tariff that changes** ✅ **ported.** A
  legally relevant log message is verified against the keys of its document
  (`DocumentSignatures.VerifyEmbeddedSignatures`, warnings `LogMessageSignature_*`); in
  the fixture, both signatures of the grid operator's power constraint hold. `TT` is no
  longer part of the key OCMF documents are grouped by: it split a session at every tariff
  change, and since only the first group is returned, the readings under every later
  tariff were dropped without a word — here exactly as upstream, seven of the series'
  readings. `OCMFBonnTariff.ParseList` reads a tariff history; a record still interprets
  the first document's `TT` alone, as upstream does. A merge keeps grid operators.

* **`29d1d01` — live link keys that are not hex, and COSE keys** ✅ — the counterpart of
  `39dbfe8`, `f657a15` and `445a986`, decision 11. Its format README note arrives here
  with this sync.

* **`1129f34`** — `TryToParseOCMFDocument()` taking an array of keys. No counterpart:
  `OCMFFormat.TryParseText` takes one key and `TryParseTexts` several.

* **`1e64499`, `90851c8`, `ee2fcc1`, `aefa159`** — documentation, carried verbatim.

* **`398c8da`, `5778cc5`, `6d04f12`, `f678f81`, `b05e9a8`, `f18f808`, `d581232`,
  `0a886de`, `163863e`** — releases, npm updates, the lock file, Finder metadata and a
  merge. No counterpart.

The live link tests followed upstream's own lesson of 0.16.0: they no longer name what the
generator produces — twenty readings, seventeen by the operator, a fixed `created` — but
count the documents and compare against what a document states. 663 tests pass.

### `b352653`…`90250de` — meter keys someone vouches for, a price bound to the start, and live session continuity

Baseline moves to `90250de`: upstream v0.17.0 and the verification of POI-bound meter keys
after it. All 265 fixtures are byte-identical with upstream again, compared against the
repository blobs; the nine new ones are the POI session containers and their provenance,
copied upstream from ChargyWebApp `97da24d`, and the four documents of a live session from
waiting to completed. Every key in them is a test key.

* **`90250de` — `MeterKeyVerification.ts`** ✅ **ported** as
  `Formats.OCMF.MeterKeyVerification`. A `MeterKeyBinding` is what an authorized caller
  hands over after verifying its own trust evidence; nothing in a file can make one.
  Every original OCMF document is read anew with exactly that key, its signed `MS`, `CT`
  and `CI` compared with the binding, and what the session displays with what the
  documents say; validation results the session carries are not looked at. A container
  key that differs is `KeyConflict`, never replaced. `VerifyHistoricalOCMFSession` checks
  each document with the one binding covering its reading times.
* **`90250de` — `SessionPriceContext.ts`** ✅ **ported** as
  `Formats.OCMF.OCMFSessionPriceContext`: the one signed start, the SHA-256 of its exact
  bytes and its tariff texts, a comparison of declared gross rates in exact decimal cents,
  and the check of the start document alone.
* **`90250de` — `LiveSessionContinuity.ts`** ✅ **ported** as
  `LiveLink.LiveSessionContinuity`, with `LiveSessionException` for what upstream throws as
  an `Error`. The fixtures' `updates` references were computed upstream, so a transition
  accepted here is also proof that both canonicalize a document to the same bytes.
* **`90250de` — `verifyDocumentSignaturesWithKeys`** ✅ **ported** as
  `DocumentSignatures.VerifyDocumentSignaturesWithKeys`.
* **`90250de` — the crypto details of an OCMF reading show its own result** rather than the
  session's. No counterpart: this port renders nothing, and a reading carries its own
  `Result` already.
* **`b352653`** — node-canvas rasterizes an SVG QR code large enough to read. No
  counterpart: `cloud.charging.open.chargy.qrcodes` reads images its own way.
* **`9befc3a`, `97a6f4b`** — a release and npm updates. No counterpart.

The names say what upstream leaves inline or generic: the key and its evidence are
`AuthorizedMeterKey` and `MeterKeyBindingEvidence`, and the enums of a result
`OCMFReadingPhase` and `OCMFHistoricalAssociation`. `MeterKey` was the Modbus/TLS meter's
own name for its signing key, and `MeterKeyEvidence` WWCP_POI's for the evidence of a
roaming network, both in code that uses this library too; the first `a1a4886` had them, and
the meter's tests no longer compiled against it.

Three differences, all of shape rather than substance. The checks are synchronous, as
`OCMFFormat.TryParse` is, and a `CancellationToken` takes the place of an `AbortSignal`.
Times are `DateTimeOffset`s rather than milliseconds since 1970. And a session whose
readings a test wants changed is built anew, because the readings of this port cannot be
changed in place. One test more than upstream: a historical binding handed over directly
covers only the reading times it names — upstream never reaches that check from its tests,
because its historical check selects covering bindings first. 699 tests pass.

### `affe91f`…`c87d282` — BSM numbers that say what the meter's model says

Baseline moves to `c87d282`: upstream v0.18.0 and the BSM check after it. No fixture
changed; `documentation/BSM/README.md` is carried verbatim, and all 293 files carried
from upstream — documentation, `i18n.json`, fixtures — are byte-identical with its
repository blobs.

* **`c87d282` — BSM numeric units and scale factors** ✅ **ported** in
  `BSMSnapshot.Parse`. Before the signed bytes are rebuilt, each of the thirteen
  numerical fields has to occur exactly once in its snapshot, with the unit code of the
  meter's model (`BSMSnapshot.NumericUnitCodes`, which `BuildSignedData` now writes
  from) and a label agreeing with it — `MIN` and `MINUTE` both, no label for a unitless
  field. Energy and power need a whole-number scale in the signed-byte range; every other
  field may leave it out and otherwise has to say zero. `W` and `TZO` fit 32 signed bits,
  the rest 32 unsigned. Anything else throws a `BSMValidationException` with upstream's
  wording, and the snapshots are an invalid session format. `UnitNameOf` reads `WH` and
  `W` too.

  This also closes a gap of this port's own: through the cast to `Int32`, a scale of
  `0.5` was read as `0`, and a unit code of `283` was written as its low byte, `27`. Scales and unit codes are now taken as whole numbers or not at all
  (`BSMFormat.IntegerOf`), with the JSON token kept beside them for the check.
  `BSMNumericFormatTests` are upstream's 54 cases; the independent signer is .NET's
  `ECDsa`, and where upstream compares the trace string of the power field, the test
  compares the same six bytes of `BuildSignedData`.
* **`affe91f`, `d46b9d6`, `0051b96`, `962da8d`, `6cbbd68`, `b0ad4b3`** — COSE and CBOR
  0.12, the 0.18.0 release and its documentation, ESLint, Vitest. No counterpart.

753 tests pass.

### `cc2c2f7`…`0946b61` — the audit hardening of ChargyCore 0.19

Baseline moves to `0946b61`: upstream v0.19.2. One fixture is new,
`ALFEN/signed-negative-scale.alfen`; `SAFE/SAFE-Testdata-04.expected.txt`,
`i18n.json`, `validationRules.json` and four documentation files (`AUDIT.md` among
them) changed and are carried byte for byte.

* **`cc2c2f7` — strict ASN.1 DER** ✅ **ported** as `Crypto.ASN1DER` with
  `DERSubjectPublicKeyInfo` and `DERECDSASignature`. BouncyCastle reads BER, so the
  bytes are checked first: definite minimal lengths, minimal positive integers, a BIT
  STRING without unused bits, SEC1 points of the right length, nothing after the end.
  `ECDSASignatureSuite`, `ECCurveVerifier.TryDecodeDERSignature` and
  `PublicKeyParser.TryParseDER` go through it; the last one still takes explicit curve
  parameters (§8). The error messages are upstream's.
* **`cc2c2f7` — OCMF keys have to fit the algorithm** ✅ **ported** in
  `OCMFSignatureValidator`: `id-ecPublicKey`, the curve OID of the `SA`, an
  uncompressed point of exactly the curve's length — otherwise `InvalidPublicKey` with
  `Verification_PublicKeyDecodingFailed`. An `SA` without a curve is now
  `UnknownSignatureFormat`, which moves `SAFE-Testdata-04` upstream from
  `InvalidPublicKey` to `UnknownSignatureFormat` (§8).
* **`cc2c2f7` — OCMF scanning** ✅ **ported** in `OCMFDocumentScanner`: braces inside
  JSON strings do not count, the string state resets at `|`, and payload and signature
  go through `ChargyLib.ParseJSONWithoutDuplicateKeys`, which also catches a name
  repeated through a Unicode escape. Following the new branch tests showed a gap of
  this port's own: a document the scanner had already turned down (unknown `SE`,
  signature that is no DER) was validated anyway and ended `InvalidSignature`.
  `OCMFFormat` now validates only what is still `Unvalidated`, as upstream does.
* **`cc2c2f7`/`0946b61` — 64-bit readings** ✅ **ported**, see §7a.
* **`cc2c2f7`/`7a3910f` — a failure stays a failure** ✅ **ported** as
  `ACrypt.CombineSessionStatus`: Alfen, BSM, EMH, GDF and Mennekes fold the session
  status so that a later valid measurement cannot hide an earlier failure; OCMF does
  it per measurement. ChargePoint sets `AtLeastTwoMeasurementsRequired` only over a
  status that is still good.
* **`cc2c2f7` — document signatures** ✅ **ported**: the effective excluded properties
  are reported (`DocumentSignatureResult.ExcludedProperties`) and the caller's array
  is no longer the one that gets used.
* **`7a3910f`/`0946b61` — energy plausibility** ✅ **ported** in
  `ChargeTransparencyRecordProcessor`: the energy measurement is found by name or by
  its `value` phenomenon, `Measurement.AlreadyScaled` (ISA EDL40 and PCDF) keeps a
  reading from being scaled twice, BSM readings use their `RCR` scale, a negative
  delta is always implausible, `mWh` is milli and every other spelling of `MWh` mega,
  unit code 30 means Wh, and the warning is said once per record. The default rule
  allows 1500 kWh.
* **`0946b61` — conflicting meter keys** ✅ **ported** as `Formats.EnergyMeterIndex`:
  the same meter declared with two different sets of public keys is a record error,
  and the meter is not found for any reading.
* **`7a3910f`/`0946b61` — archives** ✅ **ported** in `ArchiveReader` and
  `ContentFormatDetector`: nesting depth 5, 1000 entries and 50 MiB decompressed over
  the whole input, `ArchiveLimitException` for the throwing variants, and a file that
  hits a limit or does not decompress (gzip and bzip2 included) is kept with its error.
* **`7a3910f` — merging** ✅ **ported** as `IO.ChargeTransparencyRecordMerger`, see §7a.
* **Tests** ✅ **ported** as far as they reach the .NET API: `ASN1DERTests` (ASN1 and
  the DER branches of CoreBranchCoverage, with upstream's seeded fuzzing),
  `SecurityHardeningTests`, `AdversarialSecurityTests` (bzip2 and gzip bombs, a ZIP
  that lies about its size, duplicate keys, hostile containers, 60 seeded mutations of
  OCMF, Alfen and PCDF), `PTBAuditRegressionTests`, `Secp224k1Tests`,
  `OCMFPublicKeyValidationTests` (the SPKI and `SA` branches of
  OCMFAndMeterKeyBranchCoverage), `ChargeTransparencyRecordMergerTests` and the new
  Alfen and EDL40 cases. `AChargyTests.Verify` takes `ValidationRules` now. The Mulberry32
  generator is upstream's bit for bit, so both fuzz the same inputs. One test takes a
  different route: upstream reverses the readings of an Alfen record in its JSON and
  imports that, which this port's record JSON cannot carry (§8); the test hands the
  two signed data sets over in reverse order instead.
* **Not ported:** the DOM removal and `BuildMeasurementDetails` /
  `CheckMeterPublicKeySignatureResult` (this port never produced HTML; the
  verification trace covers it), dropping elliptic, asn1.js, moment and base32-decode
  and the `Chargy` constructor that took them, the browser/node split of the QR code
  reader, the bundle and declaration files, the browser and bundle tests, the
  presentation helpers `UTC2human` and `formatLocal*`, the prototype pollution test
  (JSON.NET builds no objects from member names), the tests of noble-only APIs
  (`CompatibleCurve`, `signJSONMessage`, canonical JSON), the EMH and
  OCMFErrorPropagation test edits that only swap libraries, the remaining
  branch-coverage tests of upstream internals, and `495bbb8`, `567fc73`, `7d3c426` —
  SBOM, reproducible-build and release scripts — beyond the documentation they changed.

856 tests pass, 103 more than before this sync.

#### Follow-up: the cross-platform conformance suite

The conformance suite runs ChargyCore.NET and ChargyCore.TS over all 282 shared
fixtures and compares the results. Against this sync three causes remained, and all
three now give upstream's answer:

* **OCMF curves upstream does not verify.** `secp192k1`, `secp192r1`,
  `brainpool256r1` and `brainpool384r1` are `UnknownSignatureFormat` with
  `Verification_UnknownSignatureFormat` for the session and every reading, as in
  ChargyCore.TS. Decisions 9 and 10 are reversed and the two rows are gone from the
  deviations in §8; `SAFE-Testdata-04` matches its golden file unchanged.
* **Public key files given alone** name their algorithm as upstream's
  `TryToParseDERPublicKey` does: type `ecPublicKey` (`1.2.840.10045.2.1`) and the curve
  as `secp224k1`, `secp256r1`, `secp384r1` or `secp521r1` with its object identifier,
  every other curve `unknown`; EdDSA and ML-DSA keys keep their names.
  `PublicKeyParser.KeyFileTypeOf` and `KeyFileAlgorithmOf` build them;
  `ParsedPublicKey.Algorithm` (`ECDSA-P256` and so on) is unchanged for everything else.
* **An OCMF payload without `MS`/`GS`, `PG` or an `IS` that is a boolean or a word** —
  `PTBContainer/ptb-simple.json` and `ptb-simple-signature_invalid.json` among them —
  is `InvalidSessionFormat` without a message. Upstream checks these fields and the
  optional ones in one condition of `tryToParseOCMFv1_0` and falls through to a bare
  `InvalidSessionFormat` when it fails: a generic fall-through, not a bug, so this port
  says the same rather than its own "Unknown or invalid charging session format!".
  A payload without `IS` used to be accepted here.

854 tests pass: the curve tests now pin the unverified result, a few of them merged
into one parameterised test, `ECCPublicKeyFiles_AreNamedAsChargyCoreTSNamesThem` pins
the key file names, and the PTB demo fixtures assert the missing message.

### `238934d`…`813079b` — ChargyCore 0.20.0 and 0.21.0

Baseline moves to `813079b`: upstream v0.21.0. The CTR-EV support that went into
v0.20.0 was ported from `238934d` already (see the changelog). Since then, no fixture
or golden report has changed; fixtures, `i18n.json` and `validationRules.json` are
byte-identical with upstream's blobs. The documentation had fallen behind in that
CTR-EV sync and is carried byte for byte now: `AUDIT.md` (bilingual since `3c6c892`,
`AUDIT.de.md` is new), `README.md` and `SoftwareArchitecture.md` changed, and
`CTR_EV_JCS.md` (the CTR-EV signature profile) and upstream's CTR-EV work plan are
new. The whole `documentation/` tree matches upstream's blobs again.

The three fixes of v0.21.0 came out of the
cross-platform conformance suite. This port already behaved the way upstream
behaves now, so no code moves:

* **`3e2ad80` — links inside a verified record are no longer enumerable.** Upstream's
  session, measurement and reading pointed at their parents and at their verifier
  with ordinary properties. A cycle-tolerant serializer therefore wrote the KEBA
  record, with its 285 readings, as about 238 MB. Here the links (`ChargingSession.CTR`,
  `Measurement.ChargingSession`, `MeasurementValue.Measurement`, `EVSE.ChargingStation`,
  `EnergyMeter.EVSE` and `EnergyMeter.ChargingStation`) were never written by
  `ToJSON()`. No reading keeps a link to its verifier. ✅ **pinned** by
  `ContainerTests.KEBASerializesAsDataOnly`, the counterpart of upstream's new KEBA
  test.
* **`8f732fc` — an empty default XML namespace is no namespace.** Firefox reports
  `xmlns=""` as `""`, not `null`, and upstream's separate `case ""` also handed
  valid SAFE results to the XML container parser. `XDocument` reports `""` for an
  empty namespace and for a missing one alike, and `ContentFormatDetector.ProcessXML`
  takes the same branch for both. Already covered by
  `OCMFTests.SAFETestdata02_AllNamespaceVariants`.
* **`c2d78b6` — SVG QR codes in browsers.** The browser adapter now rasterises SVGs
  the way the Node adapter does, at 1024 pixels or more. `QRCodeDecoder.RasterizeSVG`
  has always done so, on a white background. Its upper bound is 8192 pixels; the
  browser's is 4096, which a browser canvas needs and a server does not.

948 tests pass, one more than before this sync.

### Stored reading results — fixed in both, ahead of upstream's next release

The conformance suite showed the station readings of the CTR-EV fixtures with the
`"result": { "status": "ValidSignature" }` stored in the file, although their session
names no signature format and nothing verified them. Following that up found the
real problem behind it: `OCMFCrypt01.VerifyMeasurement` (upstream
`OCMFv1_x.VerifyMeasurement`) recomputes nothing and takes a reading's result as the
one the OCMF parser gave it. A CTR JSON with an OCMF session and readings that claim
`ValidSignature`, with no signature, key or OCMF document at all, verified as a valid
session, upstream and here alike, because this port read the stored result
(`MeasurementValue.TryParse`) to stay conformant.

Upstream now (`e8b2343`) drops every reading's `result` when it accepts a CTR read as JSON; the
results the parsers produce while reading are kept. This port no longer reads it at all,
since its parsers build their readings directly. Such an OCMF session is
`Unvalidated` on both sides now. ✅ **pinned** by
`CTREVFileImportTests.DoesNotTakeAStoredValidSignatureForAnOCMFSessionsVerdict`,
`ShowsNoStoredResultForAStationReadingNoVerifierChecked` and
`ShowsNoStoredResultForAReadingOfAMeasurementTooShortToVerify`, the counterparts of
upstream's new tests in `chargyInterfaces.tests.ts`; they replace
`KeepsTheStoredResultsOfStationReadings`. 950 tests pass.

### `e8b2343`…`103e9af` — ChargyCore 0.21.1 to 0.22.2

Baseline moves to `103e9af`: upstream v0.22.2. No fixture, `i18n.json` or
`validationRules.json` changed; `AUDIT.md` and `AUDIT.de.md` changed (version and the
supported-version table) and are carried byte for byte, so the whole `documentation/`
tree matches upstream's blobs again. `e8b2343` (0.21.1) is the stored reading results
entry above. The rest:

* **`b651bec` — Ed25519ctx needs a non-empty context.** `@noble/curves` 2.5 refuses an
  empty one, and upstream checks it before the library does. BouncyCastle accepts an
  empty context, so the check is what keeps both ports alike:
  `EdDSASignatureSuite` throws an `ArgumentException` on signing and on verifying, and
  `CryptoUtils.VerifySignature` turns it into `InvalidSignature` with the message, as
  upstream does. ✅ `CryptoUtilsTests.Ed25519ctx_without_a_context_is_rejected_when_signing_and_verifying`,
  `A_stored_Ed25519ctx_signature_without_its_context_is_invalid`.
* **`4825410` — the shape of a CTR.** `IsAChargeTransparencyRecord` no longer needs a
  record-level `begin`, and checks that `chargingSessions` is an array of objects with
  a string `@id` and that `begin`/`end` are strings when present. A JSON file with the
  CTR context, string or array, that fails it is `InvalidSessionFormat`
  (`ContentFormatDetector.ParseChargeTransparencyRecord`), and a batch import keeps it
  among the invalid data sets. Upstream's tests build records without a record `@id`;
  here every record needs one (as the CTR-EV deviation already says), so the ported
  tests give theirs one. ✅ `CTREVFileImportTests.ImportsASessionRecordWithoutARecordLevelBegin`,
  `ReportsMalformedCTREnvelopesForBothContextForms`,
  `KeepsAMalformedRecordOutOfTheMergedSessionsAndReportsItsSourceFile`.
* **`869202b` — readings of a CTR JSON are verified from their original signed data.**
  Upstream's security fix was that the EDL40 and PCDF verifiers took the
  `validationStatus` a file stated for the reading's document. This port never had that
  hole: its readings from JSON were plain `MeasurementValue`s, which these verifiers did
  not trust. It had a gap instead: a record written out by `ToJSON()` carried no
  original documents, so an OCMF, EDL40, PCDF or BSM session read back in was
  `Unvalidated` or invalid. Now:
  * `MeasurementValue.ToJSON()` is virtual and writes the format's own fields under
    upstream's names: `OCMFMeasurementValue` its OCMF fields and the `ocmfDocument`
    (`OCMFDocument.ToJSON()`: raw, payload, signature, key and encoding, status),
    `EDL40MeasurementValue` its `edl40Document`, `PCDFMeasurementValue` its
    `pcdfDocument`, `BSMMeasurementValue` its snapshot fields (`Typ`, `RCR`, `RCR_SF`, …).
  * `MeasurementValue.TryParse` keeps every property it does not model as
    `FormatProperties`, and `ToJSON()` writes them back, so a record survives being
    written out and read in more than once.
  * `OCMFCrypt01` verifies every reading without a result of this run (the session
    verifier now calls `VerifyMeasurement` for each, as upstream's does) from its
    `ocmfDocument.raw` with the stored key, through `OCMFFormat.TryParse` and once per
    document, and the reading must be one that document signs with the same OBIS code,
    unit and current type; `InvalidMeasurement` is a session result of its own now.
    `EDL40Crypt01` parses and verifies `edl40Document.raw` with its key and compares
    the reading with `EDL40Format.ToMeasurementValues`; `PCDFCrypt01` reads
    `pcdfDocument.raw` with `PCDFDocument.Read` and compares reading, unit and the
    meter's keys, and its session verdict says how the first failing reading failed.
    The stored document is replaced by the one read now.
  * `BSMCrypt01` reads the snapshot fields back (`BSMMeasurementValue.TryParse`) and
    checks the signature over them; and, from the same upstream commit, a valid
    signature whose displayed value is not the signed RCR is `InvalidMeasurement`.
  ✅ `CTRJSONReverificationTests`, the 15 tests of upstream's
  `CTRJSONReverification.tests.ts`.
* **`869202b` — every OCMF document of a session needs a valid `PG`.** The per-document
  counter on each reading was a deviation of this port; upstream does the same now,
  and the row is gone from the deviations. What upstream added with it, the check that
  every document's `PG` is `T` or `F` and a number, is new here too: before, a later
  document with a malformed counter fell back to the first document's.
  ✅ `ChargeTransparencyLiveLinkTests.EveryDocumentOfASessionNeedsAValidPaginationCounter`.
* Dependencies (Noble, `@vanaheimr/cose`), the nightly `npm audit` script and the
  README/SECURITY wording have no counterpart here.

975 tests pass; no golden report changed.

### `103e9af`…`644cd34` — ChargyCore 0.23.0

Baseline moves to `644cd34`: upstream v0.23.0. `05e97e3`…`c96b5c0` came with
`port/ts-c96b5c0`; what it missed and what came after:

* **`05e97e3` — measurement names from the OBIS code.** The earlier sync kept the OBIS
  string as the name. `ChargyLib.ObisEnergyDirection` recognises the import and export
  registers (`1-b:1.8.0`, `1.8.0*255`, the hexadecimal form and the three special
  codes), `OBIS2MeasurementName` names them `ENERGY_TOTAL` and `ENERGY_DISCHARGED`, and
  `EnergyQuantities.StationEnergyDirection` asks the OBIS code first. The KEBA, OCMF-01
  and SAFE-02/03 golden reports are upstream's again.
  ✅ `ChargyLibTests`.
* **`af483c7`, `8420106` — security: the EV reconciliation uses signed terms only.**
  A station reading's `measurementUncertainty` is not covered by the meter signature;
  it is ignored and reported as `RECONCILIATION_STATION_UNCERTAINTY_UNSIGNED`. The
  declared cable and on-board-charger loss estimates are never applied (`Missing` or
  `Unsigned interval estimate`), the auxiliary load is reported but does not change the
  residual, and without signed terms for every loss there is no residual and the energy
  budget stays `BALANCE_UNAVAILABLE`. `VerificationReport.CheckBalance` accepts only
  station terms without uncertainty and vehicle terms.
  ✅ `EVExtensionsM2Tests.KeepsUnsignedLossEstimatesOutOfTheResidualAndTheEnergyBudget`,
  `AuditReportTests.InletBudgetStaysOpenWithoutUnsignedLosses`,
  `V4AcceptsStationAndVehicleTermsOnlyWithoutStationUncertainty`,
  `V4RefusesAnImplicitZeroTimeContribution`; the golden EV fixtures moved with upstream's.
* **`cd39980` — chargeIT/EMH unit code and scale belong to the displayed measurement.**
  A chargeIT container whose readings differ in unit code or scale is
  `InvalidSessionFormat` (`InconsistentSignedMeterValueUnits`); each reading keeps its
  original descriptor as `emhUnit`, and `EMHCrypt01` refuses a reading whose descriptor
  is not the measurement's (`Verification_UnitDescriptorMismatch`). The energy of a
  station reading is computed from the signed descriptor (`ENERGY_UNIT_CONFLICT`).
  ✅ `CTRJSONReverificationTests`, `EnergyNormalizationTests`.
* **`d83e637` — format hardening.**
  * *EDL XML* (`XMLContainerFormat`) is read now, where it used to stop as upstream did:
    a namespace-free `signedMeterValues` root of at least two `signedMeterValue`s, each
    with exactly the five fields of the `ECDSA192SHA256`/`EDL` profile, binary fields in
    canonical hex or base64 of their exact length, unit 30 and zero padding, all of one
    meter, key, OBIS code, scale, authorization and start. The session gets the context
    `EMHCrypt01.EDLXMLSessionContext`, under which `EMHCrypt01` signs the authorization as
    the complete 128 byte binary field. The detector recognises the root name instead of
    trying the container after a failed SAFE parse.
  * *OCPI*: every `signed_values` entry is verified, and all of them must be complete
    OCMF documents of one session (`OCMFFormat.TryParse(…, ExactEnvelope: true)`). The
    `ocpi-2.1` container has its own validation now instead of the chargeIT reader's:
    nested objects, costs and meter fields are checked before anything is dispatched,
    only the chargeIT BSM profiles and `ALFEN` are accepted by their exact names, and the
    operator is anonymous (`""`, no contact, no keys). The detector routes both shapes
    explicitly.
  * *OCMF*: the grouping key is a JSON array, so a `|` inside an identifier cannot merge
    two sessions.
  * *GDF*: meter id (at most 10 bytes, no NUL), OBIS code (12 hex digits),
    authorization (at most 128 bytes of hex), unit code and scale are validated before
    the fixed-width fields are written. `GDFCrypt01Tests` use a 10 byte meter id and the
    hexadecimal OBIS code now.
  * The `ReplayFacts` hooks in the format verifiers belong to the long-term
    verification below.
  ✅ `FormatAuditTests`, the counterpart of upstream's `FormatAudit.tests.ts`; the EDL and
  GDF vectors are copied byte for byte. Upstream's GDF measurement details (the
  32 byte header) have no counterpart, because this port renders no GDF details.
* **`2940f13` (missed by the earlier sync) — an evidence package is not an archive.**
  A `.vep`/`.vepl` file, or a ZIP holding `evidence.vep` and `timestamps/0001.cose` or
  `manifest.mcbor` and `reports/verification.mcbor`, is not unpacked by the importer.
  ✅ `FormatAuditTests.AnEvidencePackageIsNeverImportedAsAPlainArchive`; the
  conformance vector `fixture:time/alfen.vep` agrees again.
* **`040b4e6`, `8823309`, `d83e637`, `65cd228`, `bb54063` — offline long-term
  verification v1 to v3** (`Audit/LongTermVerification`, `LongTermPolicy`,
  `EvidenceTimestamps`, `TimeRounds`, `RFC3161`, `TimeQuorum`, `SignatureHistory`,
  `ReplayFacts`; the three report schemas are embedded byte for byte). COSE evidence
  timestamps and post-quantum archive renewals, historical signer roles and WWCP
  checkpoint quorums replayed from the signatures the format verifiers remember
  (Alfen, BSM, ChargePoint, EDL40, EMH, GDF, Mennekes, PCDF, document signatures),
  independent time quorums with RFC 3161 tokens and full archive renewals. Security
  (`bb54063`): each time round and evidence timestamp is hashed once per algorithm, so a
  crafted archive cannot make the verification quadratic. `EvidenceCose` gains the
  algorithm-agile primitives of `213634d`; the rest of `213634d` only moves code between
  modules. Where it differs: the evidence package of this port is ES384-only and always
  signed (no `allowUnsigned`), so manifest and report trust keys are ES384 keys; the
  pinned EV keys of a long-term report are new internal plumbing
  (`LongTermVerificationOptions.EVPublicKeys`); the WWCP verifier also pins the effective
  tree and checkpoint, and has no revocation list (`revokedFrom` is always null); the
  schemas are checked by an internal draft-07 subset validator instead of Ajv.
  ✅ `LongTerm/LongTermVerificationTests`, `SignatureHistoryTests`, `TimeQuorumTests`,
  `TimeRoundHashingTests`, test for test upstream's four files; fixtures `time/`,
  `VerificationReport/historical.key-policy.json` and `poi-trust.json` byte for byte.
* `6792368`, `2f19709`, `8fbb5d5` and `f53f0f7` are dependencies and CI.

The EDL container names no charging station; upstream writes one with the
identification `""`. `ChargingStation.TryParse` needs an identification, so the
station is added as an object, and a record written out and read in again loses it.

1086 tests pass; the conformance suite reports no difference between this port and
upstream v0.23.0 (252 vectors agree, 56 known, golden 38/38).

### `644cd34`…`8186e88` — ChargyCore 0.24.0 and 0.24.1: application identity, endorsements, replay by another implementation

Baseline moves to `8186e88`: upstream v0.24.1 (`2034b67` only releases it). The goal of
this sync is the one upstream's work plan (`documentation/2026-12-16-verification-report-work-plan.md`,
package 7) gives this port: to be the *independent* replay implementation behind a
verification service. Ported:

* **`2af6318`, `2664e15`, `8186e88` — the application identity and manifest v2**
  (`Audit/ApplicationIdentity`). `Normalize`/`NormalizeFor`, `NormalizeRelease`,
  `MatchesRelease`, `Parse` (strict UTF-8, required fields, exactly the canonical form),
  `ArtifactOf` and, from 0.24.1, `BuildDigest` (`ALG:hex` over the canonical JSON of
  the path-sorted artifacts). Lengths are UTF-16 code units, whitespace is JavaScript's
  `trim` set, control characters and lone surrogates are refused, sorting is ordinal —
  all as upstream. `VerificationEvidencePackage.Create(inputs, EvidencePackageOptions)`
  writes `software/application.json` and the v2 context when `Application` is given, and
  may now leave the manifest unsigned; `Open(bytes, EvidencePackageTrust)` mirrors
  upstream's decoder, error messages included (`VEP input differs from report: …`,
  `No trusted signer`, the `inconsistent` version/artifact check).
* **Replay results** (`Reproduce`, `EvidenceReproduction`): `findingsMatch` (equal apart
  from `software`), `differences` (JSON pointers, at most 100, `truncated`), and
  `ApprovedPolicySha256`, which restores the options from the archived policy.
  `VerificationEvidencePackage.Differences` is upstream's `verificationReportDifferences`.
  The order of `differences` follows the key order of the packaged report as upstream
  decodes it, so `Open` reads the report from its canonical JSON once both encodings agree.
* **`dcfab40`, `7ffef76`, `7bb98fe`, `744c4b1`, `5d66bf7`, `bf39fdd`, `8bd3c56`, `f3664f7` —
  endorsements v1** (`Audit/EvidenceEndorsementFormat`, `Audit/EvidenceEndorsements`):
  `Preview`, `Create`, `Append`, `Verify`; `ALG:hex` digests, `applicationCheck` with a
  release and an https reference pinned by SHA-512, `endorsements/NNNN.report.json`
  beside a replayed endorsement, a refusal only together with its report, the
  `verified`/`unknownSigner`/`invalidSignature`/`roleMismatch` statuses. An endorsement
  can only be created from the `EvidenceReproduction` object a local replay of exactly
  this package returned (a `ConditionalWeakTable` of replay records, as upstream's
  `WeakMap`). `EvidenceTimestamps` reads endorsements and their reports as chain entries.
* **Long-term report v4**: `AllowUnsigned`, `manifest: null`, upstream's messages for
  an unsigned package (`requires a time quorum`, `requires a trusted manifest signer, or
  allowUnsigned`), and the independence check: a time authority — a COSE key or the key of
  a pinned RFC 3161 TSA certificate (`RFC3161.TSACoseKey`) — that validly signed an
  endorsement is refused (`Ambiguous or non-independent time authority`).
* **Schemas** `application-identity-v1`, `evidence-endorsement-v1`,
  `verification-evidence-package-v2`, `long-term-verification-v4`, embedded byte for byte.
* **`MeterTrustPolicy`** gains `historicalStatementDigest` and `attestationValidUntil`
  (`MeterKeyBindingEvidence`) and `MeterTrustPolicy.FromJSON`, which reads upstream's
  `IMeterKeyTrustPolicy` with direct bindings and archives it exactly as received. Before,
  the two fields were always `null` in the report, which upstream's fixtures now show.
* **This port names itself `ChargyCore.NET`** in `software` of its reports, as the
  implementation component of the identities in its packages, and as `implementation` of
  its endorsements, with its own version (decision 12, §8). Upstream's
  `verificationImplementations` and the report, VEP manifest and application identity
  schemas accept exactly `@open-charging-cloud/chargy-core` and `ChargyCore.NET`
  (ChargyCore.TS `6232250`, after 0.24.1, released with its next version; schemas copied byte for byte); `Open` checks the
  identity against the report's `software`, name and version.
  ✅ `ApplicationIdentityTests.AcceptsTheOtherImplementationsAsTheOneThatProduced…`,
  upstream's new test seen from this side.

✅ `LongTerm/ApplicationIdentityTests` (upstream's `ApplicationIdentity.tests.ts`, the
0.24.1 build digest known answer included), `LongTerm/EvidenceEndorsementsTests`
(`EvidenceEndorsements.tests.ts`, test for test), `LongTerm/VerificationReportFlowTests`:
every file of `tests/fixtures/VerificationReportFlow` (copied byte for byte, with
`time/endorsing-tsa.der`) gives the outcome in `expected.json` — opens or not, the error
messages, findings, endorsement status, release check, `differences`, the v4 time evidence
and `buildDigest`. The reports in the fixtures name upstream's software, so the flow test
compares `differences` without `/software`, and maps upstream's `reproduced` to the
policy matching and `findingsMatch`, because another implementation never reproduces a
report byte for byte.

**Cross-checked with ChargyCore.TS 0.24.1** (a scratch script against its `dist`, no
change there), while this port still named itself `@open-charging-cloud/chargy-core`
`0.24.1-dotnet`: upstream's `verifyEvidenceEndorsements` accepts the endorsements this port
signs — a confirmation with `knownRelease` and a refusal with its stored report — and
recomputes the same `differences` from the stored report; upstream's decoder opens a v2
package this port creates, its replay gives `findingsMatch: true` with the only
difference `/software/version`, and its `applicationBuildDigest` is the fixture's.

Where it differs:

* **`ApprovedPolicySha256`** restores rules, energy balance and direct meter-key
  bindings. An archived policy with EV pins, a meter-key proof verifier or revocations
  cannot be rebuilt by this port and is refused with `NotSupportedException`.
  *(EV pins and the portable WWCP verifier are restored since; see the end of §7b and §8.)*
* **The https reference of an application check** is checked against a conservative
  subset of the WHATWG URL serialisation (lowercase ASCII host, no IDNA, canonical IPv4,
  no default port, no dot segments, a restricted character set). Every URL upstream's
  tests accept or refuse is decided alike; an exotic URL upstream accepts may be refused here.
* **Signatures are randomized.** .NET ECDSA does not use RFC 6979, so packages and
  endorsements of this port are not byte-identical across runs; upstream's are.
  `ApplicationIdentityTests` compares the unsigned packages instead.
* Manifest and report keys of a signed package remain ES384 keys (§7b, 0.23.0).

Not done: **conformance vectors** for the endorsement format. `ChargyConformanceTests` has
uncommitted work by someone else in exactly the files new vectors need (`corpus/manifest.json`,
the .NET runner), so the vectors wait until that work is committed.

`reproduced` stays upstream's: the report byte for byte *and* the policy. A report of
ChargyCore.TS replayed here differs in `software`, so it is never reproduced, by design;
`findingsMatch` is the answer across implementations.

Until ChargyCore.TS releases the new schemas (0.25.0 expected), its released decoders up
to 0.24.1 refuse reports and packages of this port; ChargyCore.TS master opens them.

`ed388ca` (`.vepl` binary) is covered by `ChargyCoreTests/TestData/** -text`; the
work plan and documentation commits have no counterpart here.

1119 tests pass.

### `8186e88`…`898f2e5` — ChargyCore 0.25.0: a service signs what it replayed, fresh rounds settle, endorsements after a time round

Baseline moves to `898f2e5`: upstream v0.25.0. `6232250` (the `ChargyCore.NET` name) was
ported with 0.24.1 above; new here are `20f2b29` (decisions G22, G23, G26, G27) and the
release commit. Ported:

* **G22 — a service signs only `replayed`.** `EvidenceEndorsementFormat.Check` refuses the
  role `service` with `acknowledged` (`a service signs only the statement replayed`), so
  `Preview`, `Create` and `Append` do too; the schema `evidence-endorsement-v1` gains the
  top-level `not` and the statement description, copied byte for byte. The schema checker
  of the tests (`LongTermSchemas.Matches`) learns `not`.
* **G26 — `NOT_YET_SETTLED`.** `TimeQuorum` checks a round in upstream's new order:
  `EXCESSIVE_UNCERTAINTY`, `FUTURE_TIME` only for a considered vote issued after the
  evaluation time, `TIME_CONFLICT`, `ROUND_ORDER`, then `upper > now` as
  `unproven`/`NOT_YET_SETTLED`, then the quorum checks. Long-term schemas v3 and v4 list it.
* **G27 — endorsements after a time round** (`TimeRounds`). After `base.vepl`, rounds
  and endorsements share one numbering (`rounds/NNNN.json`, `endorsements/NNNN.cose`,
  `endorsements/NNNN.report.json`); the first entry is a round, each round's
  `previousDigests` cover every earlier entry, at most 64 rounds and 64 archive
  endorsements, and the chain's rules hold (same package, no repetition across chain and
  archive, a report only right after a replayed endorsement, a refusal only with it).
  `EvidenceTimestamps.EndorsementEntry`, `AttachEndorsementReport` and
  `RequireEndorsementReport` are shared by chain and archive. `EvidenceEndorsements.Append`
  goes through `TimeRounds.AppendEndorsement`; `Verify` lists chain endorsements first,
  then the archive's at the serial entry count plus their archive index, with no covering
  timestamps and only the later rounds. `LongTermVerification` disqualifies a time
  authority that signed an archive endorsement. Archives with rounds only stay
  byte-identical.
* **G23 — `TimeRounds.ChainExtends(before, after)`**, upstream's `chainExtends`.
* **Fixtures** `tests/fixtures/VerificationReportFlow` from v0.25.0 (the reports name
  0.25.0), byte for byte.

✅ `EvidenceEndorsementsTests.LetsAServiceSignOnlyWhatItReplayed`, the three tests of
upstream's describe "after a service's time round"
(`LetsAnOfficerSignAPackageAServiceAnswered…`, `AppliesTheChainsRulesToAnEndorsementAfterARound`,
`TellsWhetherAnAnswerKeptEverythingThatWasSent`), `NamesTheReleaseAnIdentityCheckFound…`
now endorsing as a replaying service; `TimeQuorumTests.AFreshTimeRoundIsNotYetSettled…` and
the `FUTURE_TIME` case at `Year(2029) + 1000`.

**Cross-checked with ChargyCore.TS 0.25.0** (scratch scripts against its `dist`, no change
there): over a TS time round on upstream's `step2-endorsed.vepl`, this port appended an
officer endorsement, a refusal with its stored report and a further round; upstream did
the same with its own officer. For all eight archives both implementations give identical
endorsement assessments (position, signature, role, covering timestamps and rounds, stored
report), the same next time-round request and the same original package, and the full 8×8
`chainExtends` matrix agrees.

No deviation from upstream in this sync. 1125 tests pass.

### `898f2e5`…`b1fb799` — ChargyCore 0.25.1: a reproducible release

Baseline moves to `b1fb799`: upstream v0.25.1. The release changes no code and no schema:
it rebuilds the package from a clean checkout (the source maps of 0.24.0 to 0.25.0 had
embedded two `src/` files with CRLF), lets `verify:reproducible` refuse a working tree
whose line endings differ from the repository, updates dependencies (file-type 22.4.0)
and regenerates the `VerificationReportFlow` fixtures. Ported:

* **Fixtures** `tests/fixtures/VerificationReportFlow` from v0.25.1 (the reports name
  0.25.1), byte for byte, compared against the repository blobs. `a62a210`, `00c0bdf`
  and `b1fb799` touch only upstream's README and work plan, which this port does not
  carry.

No deviation from upstream in this sync. 1125 tests pass.

### `b1fb799`…`e806c68` — ChargyCore 0.26.0 and 0.27.0: calibration certificates, reports v5 to v7

Baseline moves to `e806c68`: upstream v0.27.0. A first part arrived with `88bcd6d`
(P2.5b, without an entry here): reading reports v6 and v7, decision logs v2 and v3, the
WWCP verifier policy, and a narrow recomputation of the charge balance from two detached
XML certificates. This sync replaces that recomputation with the full verification. Ported:

* **Certificates** (`a955567`, `c0319f4`, `22055aa`; `src/DCCVerification.ts` and
  `src/DCCMetrologicalProfile.ts`) in `EV/DCC*.cs`, on DCC.NET `ea7deab`. Detection of XML
  and mCBOR-DCC in the import; hash, schema, signature, signer, device, validity, ranges,
  connector and bias; `declaredMeters`; the balance of both directions; the summary for
  user interfaces; the 22 finding codes with their texts. Certificates are separated from
  the records before these are processed.
* **Reports** (`7e2509b`, `6df9d69`): v5 is read and replayed (never created anew), v6 is
  created when a DCC policy is given or a session carries DCC evidence, and a stored v1 to
  v4 stays what it is even if its session declares certificates.
* **Evidence packages** archive `dccTrust`, mCBOR certificates as `mcbor-hex:`.
* **Alfen billing data** (`6df9d69`): `chargingTariffs`, `chargingPeriods` and
  `totalCosts` of the container with `costEvidence` in v7, "not-covered" by the meter.
* **Fixtures, schema v5, i18n** byte for byte, compared against the repository blobs.
* **Tests**: `DCCVerification`, the report, import isolation and archive depth tests, and
  CHARGY-INV-013 and -014 with whole-number oracles. Upstream's tests of its browser
  bundle, of its package audit and of the import state its `Chargy` class keeps have no
  counterpart here.

**Both implementations compared directly.** 436 reports were computed by the build of
`e806c68` and by this port: the three DCC scenarios under varied policies, tampered,
transplanted and expired certificates, and each of the 59 signature algorithms in XML and
mCBOR, trusted, untrusted and under `RequirePostQuantum`. Apart from `software` they are
equal. Eight evidence packages in each direction are replayed by the other side. Upstream's
own differential corpus matches in all eleven cases. Mistakes of this port found on the way:

* A report on a session with **two registers** failed with an exception, because the index
  moved on with every comparison (since `2b67c45`).
* **Balance policies** were archived with their defaults filled in and compared byte for
  byte, so no package of ChargyCore.TS with such a policy could be replayed. They are now
  archived as stated and compared by meaning; older archives stay readable. The digest of
  such a policy therefore changes, to the one `evidencePolicySha256` gives.
* XMLDSig names **prehash algorithms** by object identifier only; they were not recognised.
* An OCMF display changed in a CTR JSON lost the transaction markers of its series.

Deviations: `laboratoryCode` and native v7 reports, see §8. 1202 tests pass.

### `e806c68`…`9550076` — what the DCC fields mean without a certificate

Baseline moves to `9550076`, two commits after upstream v0.27.0. Neither changes a result.

* `0e69ad4` states that the fields of a "missing-certificate" are fixed placeholders. This
  port already returned the same values; the remark on `DCCMeterVerification` and
  `MissingCertificate_HasFixedPlaceholdersAndKeepsTheDeclaredDigest` are taken over.
  Ten reports, six of them on missing certificates, equal those of a build of `9550076`
  apart from `software`.
* `9550076` lets upstream's CI skip macOS. The CI of this port has no macOS leg.

**Frozen reports of upstream**, which had not been taken over: the reports v1 to v3 with
their mCBOR encoding and COSE signature, and the manifest of the composite records.
`UpstreamReportTests` reads them, computes them again from the same records and verifies the
signature. This found one mistake: `MeterTrustPolicy.HistoricalWWCP` refused a policy with
`historical` but without `requiredWitnesses`, which upstream reads as none required.

No new deviation from upstream in this sync. 1213 tests pass.

### `9550076`…`488b072` — native reports v7

Baseline moves to `488b072`. That commit opens the v7 schema for the inventory of a
verifier that is not written in TypeScript: any relative source path and any package URL.
The schema is taken over byte for byte, and this port now creates v7 itself.

* **On request only** (`reportVersion: 7`), also calibrated and in evidence packages. The
  other versions are chosen as before.
* **Inventory** (`VerificationInventory.targets`, `Audit/VerificationInventory.cs`). While
  compiling, the build hashes every source of ChargyCore and of the projects it references.
  Paths begin with the name of the repository. CRLF counts as LF, so that a checkout on
  Windows and one on Linux agree. Generated files are left out. The packages come from
  `packages.lock.json`, which is new and has to be committed with every package update.
  A build for one runtime keeps its lock file below `obj/`: NuGet would add the runtime to
  the checked-in one, which changed the digest and marked the published build `-dirty`.
  .NET itself, `ChargyCore.QRCodes` and native libraries are not part of it.
* **Sources per session** are noted where a verifier is called, never read from a record.
  They name the files of ChargyCore; sibling repositories are covered by `sourceTreeSha256`.
* **Policy and billing** as upstream: digest of the archived policy, trust anchors, and
  the digest of each billing field. A package whose report names another policy is refused.

**Both implementations compared directly**, 305 inputs: fixtures as single files, and
composite, WWCP and certificate cases. ChargyCore.TS accepts all 305
reports, their inventory, decision log and mCBOR encoding. Apart from `software` the reports
are equal in 304 cases; the last is the reason of a rejected WWCP proof, see §8. Mistakes of
this port found on the way, all but the first older than v7:

* The digest of a tariff derived from an OCMF tariff text was taken over numbers;
  upstream serialises these prices as decimal text.
* A file that no format claims was "InvalidSessionFormat" in a report. It is "unsupported".
* POI evidence without a historical proof made the key trust "unsupported" rather than
  "missing".
* Reports did not look into PDF/A-3 invoices.

The last three change `importStatus` or `keyTrust` in reports of every version. An evidence
package that this port wrote before for such an input is therefore no longer replayed.

1237 tests pass.

### `488b072`…`9e858ba` — the other side compares native v7

Baseline moves to `9e858ba`. Nothing to port: no source, schema, fixture or translation
changed. Upstream now documents that this port creates v7 itself (`e486f24`), and its
differential test compares these reports instead of only their findings (`51679cc`).

Since `9e858ba` upstream's manual CI job runs that test against this port at `9a82a4e`.
All eleven cases match, v6 and v7 included. The job names exact commits of this repository
and its siblings, so they have to be moved there after a change that affects reports.

The test builds with `--artifacts-path`, and that failed with the inventory as first
written: generated files were then outside of every repository. They are skipped since
`b7fecba`, and CI now collects the inventory both ways and compares the two.

### `9e858ba`…`abfdc36` — several OCMF sessions, and outdated curves

Baseline moves to `abfdc36`. `i18n.json` has two new messages, and the golden files of
`KEBA_container` (100 sessions) and `SAFE-Testdata-04` (two sessions, both valid) changed.

* **`e601b37` — OCMF sessions.** `OCMFTransactions.Split` divides the documents of one user
  at one meter into transactions, `OCMFFormat.CombineRecords` puts them into one record. A
  session keeps the id it has in a file of its own. What could not be read beside a readable
  session is the error `OCMF_RECORDS_UNREADABLE`.
* **Completeness** (`OCMFSeries`): a gap in `PG` makes a session `incomplete`. A single
  reading of a further register is accepted when its signed document states the begin and
  the end of the transaction and has no other reading of that register. For a CTR JSON this
  is decided from the document that was read again, not from the copy in the file.
* **`abfdc36` — outdated curves.** OCMF is verified on secp192k1 and secp192r1; decision 9
  in §8 is reversed again. `SessionDimensions.OutdatedSignatureAlgorithms` finds the 192 and
  224 bit curves of every format, and the record processor adds the warning to the session.

**Mistake of this port found on the way:** the OCMF version was never checked. Upstream
refuses anything but 0.1 and 1.0 to 1.4, this port read it. It is refused now.

**Both implementations compared directly** on all 298 fixture files, 1500 generated OCMF files
with one to six documents, and 1252 records exported by ChargyCore.TS. The fixtures give the
same sessions, ids, results, dimensions and warnings. So do the generated files, apart from
counters above 2^53, which JavaScript cannot represent; no meter gets there. Of the exports
only those of Alfen (§8) and those with such counters differ. The errors an exported record states are not read here.
The differential test of upstream matches in all eleven cases, so no report changed.

`OCMFTransactionsTests` and `OutdatedCryptographyTests` are upstream's tests. An OCMF record
carries no contract in this port, only the authorization of each session, so there is none to
drop when the users differ.

1276 tests pass.

### `abfdc36`…`1c8ce4e` — unfinished ISA transactions, and authorized 192 bit keys

Baseline moves to `1c8ce4e`. Written for both implementations at the same time. `i18n.json`
has one new message. `8f4c752` only moves the revision of this port in upstream's CI.

* **ISA-EDL40.** `SessionDimensions.UnfinishedISATransaction` reads the list name from the
  signed data (bytes 268 to 273). Valid signatures without one from the end give the warning
  `Verification_TransactionNotCompleted`. `Completeness` stays `not-evaluated`, because it is
  part of the reports and earlier ones have to be reproducible. An unknown list name gives no
  warning, although `ListNameContext` shows it as `START`.
* **Authorized meter keys.** `OCMFKeyProfiles` knows the SubjectPublicKeyInfo of secp192k1
  and secp192r1, and `PublishedMeterEvidence` accepts them.

**`documentation/` matches upstream again.** It had not been carried since v0.22.2: seven
files were outdated, among them `AUDIT.md`, which still called the 192 bit curves rejected in
OCMF, and thirteen were missing. They are upstream's files and describe upstream's sources, so
links to `src/`, `scripts/` or `package.json` lead nowhere here. `Port-c96b5c0.md` is the one
file of this port.

1279 tests pass.

### `a0795f1` — readings shown must be the signed ones

A security fix, written for all implementations at the same time.

A charge transparency record read as JSON carries the signed data and what is shown, and
several shown fields were not compared. `Formats/SignedReadings.cs` is upstream's
`SignedReadings.ts`: whether a signed field holds the shown value unchanged and completely.
Every verifier asks it after the signature was verified, so files that were invalid before
keep their result.

* **As it was written.** The typed properties are too late for that: they had already cut or
  refused a value. `Measurement`, `MeasurementValue` and `ChargingSession` therefore keep the
  JSON they were read from (`Shown`), and `LenientJSON` reads what a signed field would take
  of an odd value instead of throwing.
* **Only here:** Mennekes records were never verified again from record JSON, nor were Alfen
  and EDL container records. They are now, as upstream does. Entries without a timestamp or
  value were skipped, which left the session valid and moved the later entries to a wrong
  index. The end reading of a Mennekes session was verified with its own scale, although the
  scale of the first one is shown. The status word of an EMH or OCMF reading, which this port
  also writes as `statusMeter`, is compared as well.
* **DCC.** Upstream computed the variances of absolute uncertainties with tens of thousands of
  digits. This port rounds each step to 50 digits (`DCCMetrologicalProfile.Precision`); the
  certificate that took upstream minutes takes half a second here. Only the test was added.

**Both implementations compared directly**: every fixture exported by either and read by the
other gives the same result, and every original fixture gives the same result as before this
change. Of 13066 exports with one field changed each, 52 are valid only here: the same number
written as text, or a field that is absent, `null` or not shown as a reading. 382 are valid only
upstream: this port still throws, as before, on a wrong type outside the shown reading, e.g. an
object as `EVSEId` or in a signature, and refuses BSM numbers written as text and what §8 lists.

`TamperedRecordsTests` and `SignedReadingsTests` are upstream's tests, with cases for the
differences above. The unit conflict test that upstream had to change had no counterpart here.

1846 tests pass.

### `1d8c462`…`346f420` — ChargyCore.RS, and errors that name the right member

Baseline moves to `346f420`, the state before upstream v0.28.0. One fixture is new,
`VerificationReport/chargycore-rs-v7.json`, and `i18n.json` has 412 keys instead of 324: every
fixed message now has a German and an English text. Fixture, schemas, texts and documents are
copied byte for byte.

* **ChargyCore.RS** is the third name in `VerificationReport.Implementations`. The rules for
  Rust sources and crates are in the v7 schema, which this port reads. Apart from `software`
  this port computes the same report as ChargyCore.RS did.
  ✅ `AuditProfileTests.RustSourcesAndCrates_AreAcceptedOnlyFromChargyCoreRS`.
* **The members of the containers.** The newer chargeIT container and `ocpi-2.1` describe the
  charging station, the meter, the connector and the costs alike, and
  `ChargeITContainerMembers` checks them for both. An error about the meter or the connector
  names the member itself; upstream's texts were about "signed meter value 1" before. The ids
  of conformity and calibration certificates are text and no longer have to be URLs.
* **Only here: readings of the older chargeIT container were left out.** Upstream always
  refused a container with a reading it cannot read. This port skipped the reading and
  verified the others, so the session could be valid although the file held more than was
  shown. `ChargeITMeterValue.Check` now names what each reading lacks, with its number. A
  value that is text but no number is refused as well; upstream reads it as `NaN`.
* **Only here: the newer container was hardly checked.** The optional members and the costs
  above were not looked at, a missing country was an error, the member `format` of a reading
  was ignored, and readings without any format were read as those of the older container.
* Splitting `OCMF.ts` and `DCCVerification.ts` moved code only and has no counterpart here.
  Upstream's v7 reports now name each of the new files, six for OCMF and four for calibration
  certificates. This port names the files that hold the same code (`VerifierSource`), see
  below. The digest of the source tree covers the rest.

✅ `ChargeITContainerTests` is upstream's `ChargeITContainer.tests.ts`, with the OCPI container
added to the optional members, and `I18NDictionaryTests` checks the texts of every message.

1861 tests pass.

**Source files of OCMF and calibration certificates**, added afterwards. A v7 report named only
`OCMFCrypt01.cs` for OCMF, which mostly passes on the result of the signature check, and two
files for certificates. Upstream's `ocmfSources` and `dccSources` correspond to:

| ChargyCore.TS | here |
|---|---|
| `OCMF.ts`, `OCMFRecords.ts` | `OCMFFormat.cs` |
| `OCMFDocuments.ts` | `OCMFDocumentScanner.cs` |
| `OCMFAlgorithms.ts` | `OCMFSignatureAlgorithm.cs` |
| `OCMFSignatureValidation.ts` | `OCMFSignatureValidator.cs` |
| `OCMFSessionVerification.ts` | `OCMFCrypt01.cs` |
| `SessionVerification.ts` (named for every session) | `OCMFSeries.cs`, besides `SessionDimensions.cs` |
| `DCCCalibration.ts` | `DCCMetrologicalProfile.cs` |
| `DCCDocuments.ts` | `DCCTrustPolicy.cs` |
| `DCCVerification.ts`, `DCCSessionVerification.ts` | the files of the same name |

As upstream, transactions (`OCMFTransactions.cs`) and key profiles (`OCMFKeyProfiles.cs`) count
as helpers. Only `software` changes in a report, and a report of an earlier build still reads.
✅ `AuditProfileTests.OCMFAndCertificates_NameEveryFileThatDecides`.

1862 tests pass.

### `346f420`…`53d2bef` — the user agent in the application identity

Baseline moves to `53d2bef`. Nothing to port: upstream changed only documents and the commit of
this port that its CI compares with. Three documents are copied byte for byte.

* A web application may now record the full user agent of the browser in `runtime.description`.
  `VerificationEvidencePackage.md` advised against it before. Names of devices and users and
  local paths still do not belong there. Neither side ever checked the content, only the length.
* `VerificationReport.md` names `03f70c2` as the state of this port that is compared.
* The work plan of 2026-12-16 ticks off what is done for this port.

### Siblings and small gaps

No upstream commit. The siblings move to their newest commits, and three gaps found while
comparing both implementations are closed.

**Siblings.** COSE.NET `c96aa2b`, DCC.NET `d76b5d4`, MetrologicalCBOR.NET `9ba4418`,
Hermod `001a323`, TOTP.NET `e22aef5`; Styx was current. No code had to change. What they bring:

* COSE.NET checks the DigestInfo of RSA PKCS#1 v1.5 signatures strictly.
* DCC.NET reads the deprecated D-SI uncertainties, also as list columns. They now count in the
  energy balance. Upstream did not do this until `42f39e9`, see below.
  ✅ `AbsoluteUncertainties…` runs with both notations and expects the same figures.
* MetrologicalCBOR.NET refuses decimal conversions that are not exact.

**`errors` and `warnings` of an exported record.** This port wrote them and did not read them.
A record exported and imported again lost its findings, and a report counted fewer than
upstream's. The ones of the record and of a reading are read now. A BSM reading with stored
errors does not become valid, as upstream. They are read leniently: an entry that is only a text is kept as its message.
A warning the file states does not replace the same one found by this import. Upstream counts
both, so this port does too.
✅ `CTRJSONReverificationTests`, region "What an earlier import found".

**EV pins of an approved policy.** `ApprovedPolicySha256` restores `evPublicKeys`. They are
read strictly, and the restored options have to give the archived policy again. A package
created by ChargyCore.TS with EV pins replays here with its approved digest.
✅ `DCCReportTests.EvidencePackage_ReplaysWithTheApprovedEVPins`, `ArchivedEVPins_AreReadStrictly`.

**Authorized meter keys on `secp256k1`.** The curve was missing in the list of key profiles, here and upstream.
✅ `OCMFMeterKeyVerificationTests.ChecksASessionWithAnAuthorizedKeyOnItsOwnCurve`.

**Left as it is:** in a v7 report upstream names the source files for calibration certificates and vehicle
receipts for every OCMF file. This port names them only when they decided something.

`AGENTS.md` is new: what somebody working on this repository, human or not, has to know first.

1876 tests pass.

### `53d2bef`…`42f39e9` — three deviations less

Baseline moves to `42f39e9`. No code to port: upstream took over what this port already did, so
three entries of §8 are gone. Two documents are copied byte for byte.

* `7f700d8` — **authorized meter keys on `secp256k1`** are checked upstream as well.
  ✅ `OCMFMeterKeyVerificationTests.ChecksASessionWithAnAuthorizedKeyOnItsOwnCurve`, before.
* `7f700d8` — **a BSM record keeps the errors about its snapshot types.** Upstream dropped them, and
  named the wrong snapshot. ✅ `CTRJSONReverificationTests.BSM_ReadingsThatContradictEachOther_DoNotBecomeValid`
  checks the error and its number now.
* `42f39e9` — **deprecated D-SI uncertainties** count upstream as well, with DCC.TS 0.6.0. New here is
  the test of a single value (`si:expandedUnc`); lists were tested before.
  ✅ `DCCVerificationTests.ADeprecatedUncertaintyOfASingleValue_Counts`.
* `ad30c3b` — upstream's CI compares with `bf1f767` of this port.

1882 tests pass.

### `42f39e9`…`927ac2c` — trust anchors that mislead, and negative zeros

Baseline moves to `927ac2c`. Nine documents are copied byte for byte, `Development.md` and
`Usage.md` among them are new.

* `d5795df` — **WWCP-POI 0.10.0 refuses misleading trust anchors.** Upstream only changed a
  dependency. Here the rules are ported, as `PublishedMeterEvidence` read a trust anchor by
  itself and took nothing but its name, keys and quorum from the QR code.
  `RoamingNetworkTrustAnchor` reads it as `TrustAnchor` of WWCP_POI.TS `b0bfe25` does:
  * URLs with user information, white space, an invalid host or port, or a host not in ASCII
    are refused, as are URLs that name another network. Before, this port ignored them.
  * The URL form is read as well. Before, only the QR code was.
  * Only the deterministic CBOR of a QR code is read.
  * One holder may have several keys. A key statement has to name the holders as the trust
    anchor does, otherwise one holder could count twice for the quorum (`holder-mismatch`).

  ✅ `RoamingNetworkTrustAnchorTests` with the cases of upstream's `trustAnchor.test.ts`, and
  `PublishedMeterEvidenceTests` with the URL form of the anchor of the fixture.
* `9fefab3` — **a calibration certificate with a reading of "-0.000".** DCC.NET keeps the sign
  of a zero since `a573ce6`, as DCC.TS 0.7.0 does, and converts neither such a reading nor the
  list it is in. Without this change a certificate would state 0.15 % instead of 0.17 %
  uncertainty and no systematic bias. `DCCMetrologicalProfile` drops the sign before the conversion.
  ✅ `DCCVerificationTests.ANegativeZero_IsReadLikeAZero`: lists, intervals, single readings and hybrid quantities.
* `2ff6d53` — the copyright notices extend to 2027.
* `57440a1` — upstream's CI compares with `1a97207` of this port.
* `92ec128`, `f4d9b50`, `c908743`, `036b3e2`, `8422928` — development tools, Noble post-quantum
  0.8.2, the README and `.gitignore` of upstream. Nothing to port.

**Siblings.** Styx `677bee7`, COSE.NET `81fac46`, Hermod `7c5a71f`, DCC.NET `3a72183`,
MetrologicalCBOR.NET `0337691`; TOTP.NET was current. The pins in `ci.yml` and `nightly.yml`
follow. Besides the negative zero no code had to change. The lock file names version 0.1.0 of
TOTP.NET and MetrologicalCBOR.NET, which both declare.

1994 tests pass.

### `927ac2c`…`dc8c3e3` — limits for XML and SML, and the signed text of ChargePoint

Baseline moves to `dc8c3e3`, upstream v0.28.0. Five documents and the eight files of
`VerificationReportFlow`, which contain the version number, are copied byte for byte.

* `2f5f28d` — **five corrections**, made in ChargyCore.TS, ChargyCore.RS and here at the
  same time, with the same rules:
  * XML may have 100 open elements and 128 attributes per element. Upstream reads the tokens
    with a function of its own. `XMLLimits` uses the `XmlReader` that also builds the document,
    so the check and the document cannot disagree. Calibration certificates keep their limit
    of 128 levels, which is now checked before their document is built.
  * An SML length beyond the data is refused at once. The limit of 64 nested lists, which was a
    deviation of this port, is now upstream's as well.
  * `original` of a ChargePoint session has the exact bytes the station signed. One that is not
    valid UTF-8 is refused on import. When a record is verified, it is read as Latin-1, as
    upstream stored it up to v0.27.0, and the signature is checked over the UTF-8 bytes. A
    signature over Latin-1 bytes, which this port accepted, is invalid.
  * A byte order mark counts for the signature and is no part of the JSON.
  * The OCMF details all merged records agree on remain.

  ✅ `FormatRejectionTests`, `ChargePointTests` and `OCMFBETTariffTests`.
* `aacb0ca`, `fff7349` — upstream's side of the comparable tests, and its audit matrix.
  Nothing to port.

2603 tests pass.

### `dc8c3e3`…`759c444` — why an edited reading is refused

Baseline moves to `759c444`, which is in no upstream release yet. Seven documents are copied
byte for byte.

* `759c444` — **OCMF, EDL40 and PCDF name the reason.** A reading shown that is not the signed one
  was `InvalidMeasurement` without an error, here as well. It now has
  `Verification_UnitDescriptorMismatch` when the unit or scale differs, otherwise
  `Verification_SignatureMismatch`. The results do not change.
  ✅ `TamperedRecordsTests.NamesTheReasonWhenTheValueWasChanged` and
  `NamesTheReasonWhenTheDocumentSignsAnotherReading`.
* **Only here:** an OCMF reading of a record read as JSON lost the errors of an invalid signature
  or key, which upstream keeps. ✅ `TamperedRecordsTests.KeepsTheReasonOfAnInvalidOCMFDocument`.
* `e73a102`, `f6aff19` — upstream's guides and its CI. Nothing to port.

2639 tests pass.

### `759c444`…`8308651` — which key belongs to a document

Baseline moves to `8308651`, which is in no upstream release yet. Ten documents and `i18n.json`
are copied byte for byte.

* `8308651` — **two rules about public keys**, in this port in two commits:
  * An unusable OCMF key is reported as such for every algorithm, and an empty one as missing.
    Here, the encoding stated for a key was replaced by a guess when it did not fit, and Base64
    had to be strict. Both are now as upstream.
    ✅ `OCMFPublicKeyValidationTests`.
  * Separate key files are tried, and the signature decides. `CompanionKeys` keeps the keys of a
    container, `ITextChargeTransparencyFormat.TryParseTextWithAnyOf` hands several to a format,
    and `ChargeTransparencyRecord.SeparateKeys` tells the ChargePoint verification which keys the
    record does not vouch for. This port used the only key of a container whatever its name was.
    For a PCDF document it no longer does, as upstream.
    ✅ `CompanionKeysTests`, and `ImportIsolationTests.OfTwoDetachedKeysWithTheSameNameTheFittingOneIsTaken`.

616 imports with random documents, keys, names and archives, and the records they export, were
compared with upstream and ChargyCore.RS. Three differences remained. The next commit settled
two of them, for the third see §8.

2687 tests pass.

### `8308651`…`cef8282` — a refused key stays, and a signature that cannot be checked states why

Baseline moves to `cef8282`, which is in no upstream release yet. Three documents are copied
byte for byte.

* `cef8282` — both came up in the comparison above:
  * The record keeps the refused key, also when no key was tried. Only an empty one is left out.
    An exported record then gives the same status and reason again. Here it was lost for the
    brainpool curves, for an unknown algorithm and for a signature that cannot be read.
  * An unknown algorithm or encoding is always `UnknownSignatureFormat` with
    `Verification_UnknownSignatureFormat`, and a signature that cannot be read is
    `InvalidSignature` with `Verification_SignatureMalformed`. The scanner gave no reason.
* A `null` instead of an algorithm is unknown, and no longer the default, as upstream.

  ✅ `CompanionKeysTests`.

1824 documents with broken signatures, with and without keys, and the records they export, were
compared with upstream and ChargyCore.RS. They only differed in how strictly the signature text was
read. Upstream is strict as well since its next commit.

2696 tests pass.

### `cef8282`…`df4a8aa` — signature data has to be readable completely

Baseline moves to `df4a8aa`, which is in no upstream release yet. Three documents, `i18n.json`
and one fixture (`changed-record-v0-22-2.vep`) are copied byte for byte.

* `df4a8aa`
  * `SD` is a text that is hexadecimal or Base64 from the first to the last character. This port
    already refused everything else. New here: white space around it is allowed, and an empty
    signature is unreadable for EdDSA and ML-DSA as well.
  * `Verification_NoSuppliedKeyFits` only when several keys were tried. With a single one it said
    nothing new, and packages of older versions with a changed record could not be reproduced.
    A ChargePoint payload still has it with one key, since it has no other error.
  * `Verification_SignatureMismatch` names both possible reasons in its text.
  * Not ported: the details of a reading without `expectedSignature`. This port has no
    `BuildMeasurementDetails`, see above.

  ✅ `CompanionKeysTests`, `EvidencePackageTests`.

3300 notations of a signature, and the records they export, give the same results as upstream and
ChargyCore.RS.

2699 tests pass.

### Canonical JSON is RFC 8785, not the format of Styx

No upstream change. The vectors `keys:ocmf-notation/…-no-break-space-behind` of
ChargyConformanceTests gave a session another id here. `Illias.CanonicalJSON` was taken for the
counterpart of `canonicalJSONStringify`, but it is a format of its own, specified in
`Styx/Illias/JSON/README.md`. WWCP signs and hashes with it, so Styx must not change.

| | RFC 8785, `Crypto.JCS` | Styx, `Illias.CanonicalJSON` |
|---|---|---|
| Escaped | `"`, `\` and U+0000…U+001F | also U+007F…U+009F, all space separators but the space, private use, unassigned, and everything beyond the BMP |
| Hexadecimal digits of an escape | lower case | upper case |
| Numbers | IEEE 754 doubles as ECMAScript writes them: `1.5`, `1e-7`, `0` | decimals with their scale: `1.50`; a double is written as `1E-07` and `-0` |

* `Crypto.JCS` is used wherever upstream uses `canonicalJSONStringify` or `canonicalJSONBytes`:
  signed messages, document signatures and hash chains, the JCS check of mCBOR, live session
  references, reports, evidence packages, time rounds and the id of an OCMF session.
* `PublishedMeterEvidence` keeps `Illias.CanonicalJSON`. Upstream leaves these proofs to
  `@open-charging-cloud/wwcp-poi`, which writes the format of Styx as well.
* These proofs are now read with decimals, as upstream's `parseJSONObject` does. WWCP hashes
  `0.50` as it was written. It became `0.5` here, and the valid proof was refused. No fixture
  had such a number.
* An unpaired surrogate is written as its escape, as upstream does. Styx writes U+FFFD, so two
  different texts could have the same signature.

✅ `JCSTests`: the numbers of RFC 8785 Appendix B, every kind of character, and messages signed
by upstream. `ATariffIsHashedAsWWCPDoes`, with hashes of `wwcp-poi`. 123488 random and systematic JSON texts are written alike by all three Cores.

2742 tests pass.

---

## 7c. Known limitations of this port

*(Nothing outstanding. The one entry this section used to hold was wrong; it is
kept below rather than deleted, because how a limitation gets recorded in error
is worth remembering.)*

### ~~ML-DSA context strings are not supported~~ — corrected

This section claimed that BouncyCastle 2.7.0 does not expose the FIPS 204 context
string, that there is no `ParametersWithContext`, and that `MLDSASignatureSuite`
therefore has to throw. **All three were wrong.**
`Org.BouncyCastle.Crypto.Parameters.ParametersWithContext` exists in 2.7.0 with
three constructors, `MLDsaSigner.Init` takes an `ICipherParameters` and therefore
takes it, and a probe against the real library confirms the context is genuinely
bound into the signature: the same context verifies, a different one and no
context both fail, in both directions.

The mistake was mine, not a stale note — 2.7.0 was and still is the current
version. What it cost was a feature written off as impossible for a while, and
what it shows is that "the library cannot do this" deserves the same probe that a
signature mismatch gets. The reasoning around it survived intact, though: throwing
rather than dropping a context silently was right, because a dropped context makes
a valid measurement report as invalid without saying why.

Supported since: the key is wrapped in `ParametersWithContext` when a context is
given, and a context longer than the 255 bytes FIPS 204 allows is refused up front
rather than left to the signer — verification fails closed, so an over-long
context would otherwise come back as "this signature is invalid", which is a
statement about the charging record instead of about the call that was made. OCMF
defines no context, so every fixture continues to sign and verify with none.

---

## 8. Decisions

| # | Question | Decision |
|---|---|---|
| 1 | Root namespace / assembly name | **`cloud.charging.open.chargy`** — consistent with `cloud.charging.open.API` / `.protocols` / `.utils`. Tests: `cloud.charging.open.chargy.tests` |
| 2 | Hermod/Styx referencing | **Sibling project references** `..\..\Hermod\Hermod\Hermod.csproj` and `..\..\Styx\Styx\Styx.csproj` — exactly how Hermod already references Styx |
| 3 | Test project name | **`ChargyCoreTests`** — matching `HermodTests` / `StyxTests` |
| 4 | QR code decoding & PDF/A-3 extraction | **In the core library, behind `IQRCodeDecoder` / `IPDFAttachmentExtractor`** with default implementations registered by `Chargy` — same out-of-the-box behaviour as ChargyCore.TS, still swappable |
| 5 | Measurement value type | **`System.Decimal`** — 28–29 significant digits, and full control over formatting, which matters because the values are printed raw into the golden reports |
| 6 | QR code decoding lives where? | **Revised in Phase 3.** Decision 4 put the default implementations in the core library. The PDF reader is there, and needs no dependency at all. The QR decoder is not: it pulls SkiaSharp with its native binaries, plus Svg.Skia and ZXing.Net. It therefore moved into **`ChargyCore.QRCodes`**, behind `IQRCodeDecoder`. This is closer to ChargyCore.TS than the original decision was — there the `canvas` / `pngjs` / `jpeg-js` modules are *optional* dependencies loaded at runtime, and QR reading degrades gracefully when they are absent. Without a decoder Chargy passes QR images through untouched, exactly as the TypeScript does |
| 7 | PDF/A-3 reading: hand-rolled or `PdfPig`? | **Hand-rolled**, as decision 4 preferred. Rather than parse cross-reference tables, `PDFDocument` scans the file for `N G obj` definitions directly. That treats classic tables, cross-reference streams, incremental updates and *damaged* tables all the same way — and a charge transparency record is far too important to lose to a table some invoice generator got wrong. Object streams, `FlateDecode`, `ASCIIHexDecode`, `ASCII85Decode` and the PNG predictors are supported; encrypted PDFs yield nothing |
| 8 | Where does the PDF reader live? | **Styx**, as `org.GraphDefined.Vanaheimr.Illias.PDFDocument` / `PDFParser` / `PDFObject` / `PDFEmbeddedFile`, next to the existing CBOR, COSE, CSV and JSON readers. Reading embedded files out of a PDF/A-3 is not a Chargy concern — ZUGFeRD and Factur-X invoices work the same way. The code was written from scratch against the PDF specification rather than derived from ChargyCore.TS, which uses `pdfjs-dist`, so it carries Styx's Apache-2.0 header. What stays in ChargyCore is `PDFAttachmentExtractor`: the closed list of attachment types worth looking at, behind `IPDFAttachmentExtractor` |
| 9 | The OCMF secp192 curves | **Verified, as in ChargyCore.TS since `abfdc36`.** Stations in the field sign with `ECDSA-secp192k1-SHA256` and `ECDSA-secp192r1-SHA256`, so both implementations verify them and add the warning `Verification_OutdatedCryptography` to the session. This decision changed twice: the port first verified them because BouncyCastle carries the curves, then stopped because ChargyCore.TS answered `UnknownSignatureFormat`, and an EV driver has to get the same answer whichever Chargy they use. That rule still holds and is why upstream was changed first |
| 10 | The OCMF brainpool curves | **The same decision, reversed the same way.** `ECDSA-brainpool256r1-SHA256`, `ECDSA-brainpool384r1-SHA256` and `ECDSA-brainpool384r1-SHA384` are recognised and reported as `UnknownSignatureFormat`, as in ChargyCore.TS. `ECCurveVerifier` still reads both spellings of the curve — OCMF writes `brainpool256r1`, RFC 5639 `brainpoolP256r1` — for the formats and live link keys that use it; only the OCMF algorithm table no longer names it. `EveryECDSAAlgorithm_IsVerifiedExactlyWhereChargyCoreTSVerifiesIt` states the rule, so the next curve added to either side cannot quietly drift apart |
| 11 | The public keys of a live link that are not hexadecimal, and COSE keys in particular | **Read where they can be, reported where they cannot — never dropped.** A DER `SubjectPublicKeyInfo` stays the canonical form of a key, because it names its curve by object identifier and every curve has one. A COSE key can only name a curve of the IANA "COSE Elliptic Curves" registry: P-256, P-384, P-521, X25519, X448, Ed25519, Ed448, secp256k1 (RFC 8812) and brainpoolP256r1 to brainpoolP512r1. **secp192r1, secp192k1 and secp224k1 are not in it** — exactly the curves of the EMH, GDF, Alfen and legacy ChargePoint meters and of the OCMF secp192 algorithms. That gap is in the registry, not in an implementation: Styx's `COSECurve` covers the registry completely, and `TheGapIsInTheRegistry` pins that no COSE key on those curves can be written. A private-use `crv` (below −65536) would only move the problem, since nobody but its author can read it, so it is refused rather than offered. `LiveLinkPublicKey` reads the `encodings` pipeline of a key: `hex`, `base64`, `base64url` and `PEM` text; a `SubjectPublicKeyInfo` or raw key as it is (an EdDSA or ML-DSA `SubjectPublicKeyInfo` unwrapped to the raw octets its verifier takes); a `COSE_Key` through Styx's `COSEKey`, an EC2 key becoming the `SubjectPublicKeyInfo` of its curve and an OKP or AKP key its raw octets; an `ECPoint` wrapped with the curve its `algorithm` names. A hexadecimal key reaches the verifier byte for byte as before. A key that cannot be read used to be skipped without a word, and the readings it signed then failed against the remaining keys as if their signatures did not match. It is now kept with its reason: such a reading takes that key's verdict — `UnknownPublicKeyFormat`, or `InvalidPublicKey` for a value that does not decode — together with the reason, unless it failed for a reason of its own that no key would have changed, and the record carries one error per unreadable key. A COSE key whose curve is missing, unregistered or private-use says so with its own message, `Verification_COSEKeyCurveNotExpressible`, under `UnknownPublicKeyFormat`: no new `VerificationResult` member, because those names are the wire format of the golden reports. Key ids are unaffected: `keyIdGeneration` hashes the `SubjectPublicKeyInfo` whatever form a key is stored in, so an id is defined for every curve. The format README under `ChargyCoreTests/TestData/ChargeTransparencyLive/` lists `["COSE_Key", "CBOR", "base64url"]` without this restriction, but it is one of the fixtures shared with ChargyCore.TS byte for byte, so the note went upstream first: ChargyCore.TS `29d1d01` carries it, together with the same reading of live link keys, and it arrived here with the sync of that commit, §7b |
| 12 | How this port names itself | **`ChargyCore.NET`, with its own version — decided by the user, 2026-12-18.** `software.name` of its reports, the implementation component of the application identity in its evidence packages, and `implementation` (also listed as a component of `application`) of its endorsements. It used to borrow upstream's `@open-charging-cloud/chargy-core` with a `-dotnet` version, because the report schema allowed no other name; upstream now accepts both names, since `1d8c462` also `ChargyCore.RS`, and no others (`verificationImplementations`). The version is this port's own SemVer, `VerificationReport.SoftwareVersion`: `0.1.0` until the first release, then raised with each release like any package version. It does not encode the upstream version it follows; that is the baseline line in CHANGELOG.md and the §7b register. Reports of different implementations never match byte for byte; they compare by `findingsMatch` |

### Deviations from ChargyCore.TS

Behaviour where this port deliberately differs. Kept together so the list stays
short and reviewable, because every entry weakens the golden-file parity contract.

| Where | Difference | Why |
|---|---|---|
| `PublicKeyParser.TryParseDER` with explicit curve parameters | Read as the curve they describe here, refused in ChargyCore.TS | Upstream's ASN.1 schema expects the curve's object identifier and cannot decode anything else. The parameters are taken only for a curve this port verifies on, and only when field, coefficients, generator, order and cofactor all match, so a well-known curve with a generator of its own still yields no key (CVE-2020-0601). Same direction as decisions 9 and 10: a key that upstream reads, this port reads the same. `PublicKeyParserTests` |
| OCMF `ocmf.lossCompensation` | Carried only when it is one: `LR` and `LU` both present | ChargyCore.TS keeps the raw `LC` object whatever it holds and separately checks the two fields before building a cable. A typed model cannot hold a malformed one, and a resistance without a unit is not a resistance — carrying it as if it were would put a number into the record that means nothing. The cable is built under exactly the same condition in both. |
| Merging a single record | Returned as it is; upstream merges it into a fresh record | Nothing to merge, and the copy can only lose what the format put on the record (§7a). Two records or more merge exactly as upstream merges them |
| ZIP limits | The declared uncompressed size of each entry counts, and an entry that cannot be read is skipped | `System.IO.Compression` reads the central directory and enforces the declared size while inflating; upstream also compares a STORED entry's compressed size and gives up on the whole archive. Every limit still holds: nothing beyond 50 MiB or 1000 entries is ever produced |
| A gzip file that decompresses to nothing | No entry here, an empty one upstream | An empty file carries no record either way |
| Energy plausibility arithmetic | `decimal`: 28 significant digits, saturating | Upstream uses `Decimal.js` with arbitrary exponents. No meter reading comes near the limit; a threshold beyond it compares as the largest decimal instead of overflowing |
| BSM reading without `RCR` | Scale 0 here, the phenomenon's scale upstream | A BSM snapshot without `RCR` does not verify, so the plausibility of its energy is moot |
| Key file without a valid `algorithm` | Read, but fits no session | Upstream refuses the file (`InvalidPublicKey`). The session is `PublicKeyNotFound` in both, here `UnknownSessionFormat` when the exported record is read again. Older than `8308651` |
| Meters of a record | Also the station meters below operators and pools are indexed; upstream also indexes operator-level EVSEs | Both look in every place their own record model has; no fixture declares a meter where only one of them looks |
| Merge instants | `DateTimeOffset.TryParse` with `AssumeUniversal`, after replacing the first `,` | Upstream uses `Date.parse`. Both read ISO 8601 alike, a bare date-time as UTC; they may disagree on non-ISO text, which no format writes |
| Alfen verification of a measurement without a signing adapter | `InvalidMeasurement` with an error | Upstream reads whatever fields the plain object has. Without the three adapter fields it is no Alfen measurement |
| ~~Alfen records as CTR JSON~~ **resolved**, §7b "readings shown must be the signed ones" | The adapter identification is not written, and readings travel as JSON numbers | Upstream's record is the JSON. A re-imported Alfen record does not verify here, while upstream's does — found by the negative-delta test of `0946b61`, which takes another route here (§7b). Pre-existing, not introduced by this sync |
| Counters of a record JSON written as text | Accepted for EDL40, OCMF and Mennekes | This port wrote the pagination of an EDL40 reading as text, and its records have to stay readable. The value shown is the same. Upstream refuses them |
| `statusMeter` beside the signed status of an EMH or OCMF reading | Must not contradict it | Only this port writes and shows the field. Upstream ignores it |
| CTR-EV finding details | Same codes and severities, own wording | The codes are the contract; the sentences are for people, and are written the way the rest of this port writes them. No golden report contains a CTR-EV finding. |
| CTR-EV quantities beyond 28 significant digits | Read only without an uncertainty | Styx's `MetrologicalValue` holds a `System.Decimal`, decision 5. A plain magnitude that does not fit is read exactly from its text (only its unit goes through Styx), so a 30-digit energy register still balances, as upstream's EVExtensionsM1 energy register test requires (`EVExtensionsM1Tests.ChecksTheEnergyRegister`). |
| CTR-EV records merged from several files | The merged record lists no `electricVehicles` | The vehicles of a CTR-EV record are read from the JSON as it arrived (`ChargeTransparencyRecord.ElectricVehicles`), not modelled as entities, so the merge of several records, which works on entities, cannot carry them. Every session keeps its EV evidence and the verification that was done on its own record before the merge; upstream additionally lists the vehicles. `EVDualCTRMerge.ReconcileDualCTRs` is the way to join a station's and a vehicle's record of one session. |
| `Authorization.IdentificationStatusText` | New field, alongside the boolean | OCMF 1.x writes a boolean in `IS`; the 0.1 reference data of the SAFE transparency software wrote `"VERIFIED"`. ChargyCore.TS keeps whichever arrived in one loosely typed field. Reducing the word to `true` would claim the meter said something simpler than it did, and dropping it lost the only thing it said at all. |
| Replay with `ApprovedPolicySha256` | Rules, energy balance and direct meter-key bindings and a portable WWCP verifier and EV pins are restored; revocations are refused | Upstream rebuilds every option from the archived policy. This port has no revocation list; refusing is safer than replaying with options that differ from the approved ones. §7b, 0.24 |
| `laboratoryCode` of a pinned DCC key | The key counts only for certificates of that laboratory | Upstream 0.27.0 records the code but does not compare it. A caller who names a laboratory means it; without the code both decide alike. `SignaturesPoliciesAndHashesFailClosed`. §7b, 0.27 |
| Reports v7 | A native `PublicationPolicy` and `DCCTrustPolicy.Disabled` are refused | A v7 report identifies its trust anchors and always states the certificate policy. The first cannot be serialised, the second has no counterpart upstream. `WhatAV7ReportCannotState_IsRefused`. §7b, native v7 |
| Reason of a rejected WWCP proof | The check that failed, e.g. "trust-anchor" or "attestation-quorum" | Upstream summarises these as "trust-rejected" or "proof-rejected". Status and key trust are equal; only a package with a rejected proof is not replayed by the other side. §7b, native v7 |
| https reference of an application check | A conservative subset of the WHATWG URL serialisation | .NET has no WHATWG URL parser. Every URL of upstream's tests is decided alike; an exotic URL that upstream would accept may be refused here, never the other way round. §7b, 0.24 |
| JSON text with an unpaired surrogate | A signed document with one is not valid | The JSON reader makes U+FFFD of it, so the signed text is not known any more. RFC 8785 does not allow such a text, and ChargyCore.RS cannot read it. Upstream signs and accepts it. `AMessageWithAnUnpairedSurrogate_IsNotValid` |

No golden file is affected.

Everything else that looked like a bug was reported upstream and fixed there rather
than worked around here — the `secp512r1` typo, the host-timezone dependency in the
signed timestamps, and the hardcoded OCMF session id. That is the preferred route:
a deviation has to be maintained forever, an upstream fix does not.

### Still to settle (not blocking)

* ~~**An unfinished ISA transaction is reported simply as verified.**~~ — **done**, in both
  implementations. The fixtures `isa-edl-40p-begin-fail` and `isa-edl-40p-update-fail`, which
  the SAFE reference software calls "Ungültig", keep their valid signatures and get a
  warning, see §7b.

* ~~**Only the first group of OCMF documents is returned.**~~ — **done**, upstream first
  (`e601b37`). Every session of a file is shown, see §7b.

* ~~**`PublicKeyParser.TryParseDER` handles named curves only.**~~ — **done.** A
  SubjectPublicKeyInfo that spells its curve out as explicit domain parameters is now
  read as the curve they describe, when that is a curve this port verifies on and
  every parameter but the seed matches. Anything else still yields null rather than a
  guess — in particular a well-known curve with a generator of its own. See the
  deviations table above.

* ~~**No `CHANGELOG.md`.**~~ — **done.** [CHANGELOG.md](CHANGELOG.md) follows upstream's
  Keep a Changelog layout. Nothing has been released yet, so its single `Unreleased`
  section describes the first release as a whole rather than beginning in the middle
  of a history. (The other half of this point, the missing Windows CI leg, is done —
  see §7b.)

* **Existing prior art** — `VanaheimrElectric/libs/WWCP_OCPP/WWCP_OCPP_Common/Chargy/`
  holds a small (~700 LOC) partial Chargy port (`ChargyLib`, `ACrypt`, `EMHCrypt01`,
  `Signature`, `Ids`) under `cloud.charging.open.protocols.GermanCalibrationLaw`.
  Its `SetHex` / `SetTimestamp` / `SetUInt32` helper signatures are a good starting point
  for `ChargyLib.cs`. Whether WWCP_OCPP later drops its copy in favour of a reference to
  ChargyCore.NET is a separate decision, taken once ChargyCore.NET is published.
