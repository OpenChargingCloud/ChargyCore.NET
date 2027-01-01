# ChargyCore for C# / .NET

[![CI](https://github.com/OpenChargingCloud/ChargyCore.NET/actions/workflows/ci.yml/badge.svg)](https://github.com/OpenChargingCloud/ChargyCore.NET/actions/workflows/ci.yml)
[![Nightly](https://github.com/OpenChargingCloud/ChargyCore.NET/actions/workflows/nightly.yml/badge.svg)](https://github.com/OpenChargingCloud/ChargyCore.NET/actions/workflows/nightly.yml)

Chargy Core is a transparency software library for the validation of secure and transparent e-mobility charging processes, as defined by the *German Calibration Law ("Eichrecht")* in combination with the [Alternative Fuels Infrastructure Regulation (AFIR)](https://transport.ec.europa.eu/transport-themes/clean-transport/alternative-fuels-sustainable-mobility-europe/alternative-fuels-infrastructure_en) and the new [Measuring instruments (MID)](https://single-market-economy.ec.europa.eu/single-market/goods/european-standards/harmonised-standards/measuring-instruments-mid_en) of the European Commission and the [European Digital Quality Infrastructure](https://www.qi-digital.de/en/). The software allows you to verify the cryptographic signatures of energy measurements within charge detail records and comes with a couple of useful extentions to simplify the entire process for endusers and operators.

ChargyCore.NET is the C# / .NET 10 port of [ChargyCore.TS](https://github.com/OpenChargingCloud/ChargyCore.TS), for server-side verification, backend integrations and .NET-based applications.


## Benefits of Chargy

1. Chargy comes with __*meta data*__. True charging transparency is more than just signed smart meter values. Chargy allows you to group multiple signed smart meter values to entire charging sessions and to add additional meta data like EVSE information, geo coordinates, tariffs, ... within your backend in order to improve the user experience for the ev drivers.
2. Chargy is __*secure*__. Chargy implements a public key infrastructure for managing certificates of smart meters, EVSEs, charging stations, charging station operators and e-mobility providers. By this the ev driver will always retrieve the correct public key to verify a charging process automatically and without complicated manual lookups in external databases.
3. Chargy is __*Open Source*__. In contrast to other vendors in e-mobility, we belief that true transparency is only trustworthy if the entire process and the required software is open and reusable under a fair copyleft license (AGPL).
4. Chargy is __*open for your contributions*__. We currently support adapters for the protocols of different charging station vendors like chargeIT mobility, ABL (OCMF), chargepoint. The certification at the Physikalisch-Technische Bundesanstalt (PTB) is provided by chargeIT mobility. If you want to add your protocol or a protocol adapter feel free to read the contributor license agreement and to send us a pull request.


## Supported Charge Transparency Data Formats

ChargyCore supports a broad range of charge transparency data formats used by charging stations, energy meters, backend systems, and invoice-related exports.

Currently supported formats include:
- **Alfen** charge transparency data
- **Bauer** energy meter data (2 format variants)
- **ChargePoint** transparency data (2 format variants)
- **EDL40** and **ISA-EDL40 SML** data
- **EMH** energy meter data
- **Mennekes** XML
- **OCMF**, versions v1.1 to v1.4
  - Bonner Eichrechtstage **Tariff Text** Extensions
  - EdDSA support: Ed25519 and Ed448
  - Post-Quantum Cryptography support: ML-DSA-44, ML-DSA-65, ML-DSA-87
- **Porsche Charging Data Format (PCDF)**

Detailed per-format documentation (data structures, signed payloads and signature verification) is available in [`documentation/`](documentation/README.md).

The long-standing, consumer-oriented CTR data model is described in the draft
[Charge Transparency Record format specification](documentation/CTR_Format.md).
CTR connects signed technical evidence with charging sessions, tariffs, costs,
and PDF/A-3 invoices so EV drivers can assess a bill without having to understand
each meter vendor's cryptographic format.
Additional draft CTR extension specifications are available for
[legally relevant log messages](documentation/CTR_Legally_Relevant_Log_Messages.md)
and [time synchronization sources](documentation/CTR_Time_Synchronization_Sources.md),
including event pagination, hash chaining, NTS source information, clock
quality, and significant time-source changes.


## Supported Data Representations

ChargyCore accepts multiple data representations in order to simplify the validation of individual charge transparency files as well as larger collections of transparency data, for example data sets attached to monthly invoices or exported from backend systems.

Supported representations include:
- **Plain Files** containing a single charge transparency data set.
- **chargeIT Container Format**, a JSON-based container format for a single charging session (2 format variants).
- **Chargy Container Format**, a JSON-based container format for multiple charging sessions.
- **SAFE XML Container Format**, an XML-based container format for a single charging session, optionally enriched with additional Chargy metadata about the charging session.
- **PTB Container Format**, a JSON-based container format for a single charging session.
- **Archive formats** such as ***tar, ZIP, tar.gz***, and similar formats that combine or compress multiple charge transparency files.
- **QR-Code images**, such as ***PNG, JPG, JPEG or SVG files***, where the QR-Code represents a charge transparency data set.
- **PDF/A-3** files transporting a charge transparency file as an embedded additional data stream.

This allows applications to pass transparency data to ChargyCore in the form in which it was originally received, without having to manually unpack, decode, or normalize every file beforehand.


## Usage

Everything starts at `ContentFormatDetector`. Hand it the files as they arrived —
whatever they are — and it works out the rest: PDF attachments out, archives
unpacked (repeatedly, because they nest), QR codes read, public keys paired with the
records they belong to, and each remaining file given to the format it looks like.

```csharp
using cloud.charging.open.chargy;
using cloud.charging.open.chargy.IO;
using cloud.charging.open.chargy.qrcodes;

var i18n     = I18NDictionary.Default();

var detector = new ContentFormatDetector(
                   i18n,
                   ChargeTransparencyFormats.All(i18n),
                   new PDFAttachmentExtractor(),   // optional: PDF/A-3 invoices
                   new QRCodeDecoder()             // optional: photographed QR codes
               );

var result   = await detector.DetectAndConvertContentFormat([
                   new FileInfo("OCMF-Testdata-01.ocmf",
                                await File.ReadAllBytesAsync("OCMF-Testdata-01.ocmf")),
                   new FileInfo("OCMF-Testdata-01_publicKey.txt",
                                await File.ReadAllBytesAsync("OCMF-Testdata-01_publicKey.txt"))
               ]);
```

The file **name** is handed over alongside the bytes on purpose: a public key file is
paired with its record by name, and some formats are recognised by theirs.

What comes back is one of a handful of things, and which one is itself information —
a QR code that turns out to hold a link is a different answer from a charging session
that failed to verify:

```csharp
switch (result)
{

    case ChargeTransparencyRecord record:
        foreach (var session in record.ChargingSessions)
            Console.WriteLine($"{session.Id}: {session.VerificationResult?.Status}");
        break;

    // A pointer to charging data, not the data itself. Nothing was fetched:
    // following the link would tell the operator who is looking.
    case SimpleURL url:
        Console.WriteLine(url.URL);
        break;

    case ChargeTransparencyLiveLink liveLink:
        Console.WriteLine($"{liveLink.LiveTransports.Count} way(s) to reach the station");
        break;

    case PublicKeyLookup keys:
        Console.WriteLine($"{keys.PublicKeys.Count} public key(s) and no charging data");
        break;

    // Not charge transparency data at all — and this says why, in the
    // languages the dictionary was built with.
    case SessionCryptoResult failure:
        Console.WriteLine(i18n.GetLocalizedText(failure.Message));
        break;

}
```

A signature that verifies says the meter really reported these numbers. What the
numbers **are** is the other half:

```csharp
foreach (var measurement in record.ChargingSessions[0].Measurements)
    foreach (var value in measurement.Values)
        Console.WriteLine($"{value.Timestamp}  {value.Value} {measurement.Unit}  " +
                          $"{value.Result?.Status}");
```

Each reading carries its own verdict, and where a verification failed it carries the
reason as well — a stable `Code` an application can switch on, the sentence to show a
driver in their own language, and a technical detail where there is one. That
distinction matters: "the signature does not match the signed data" says something
about the charging session, while "this curve is not implemented" says something about
Chargy.

When the format is already known and the file has already been unpacked, a format can
be used on its own:

```csharp
var record = new OCMFFormat(i18n).TryParseText(ocmfDocument, publicKeyHEX);
```


## Command line

`ChargyVerify` is a small worked example of the API — read the files, hand them to the
detector, print what came back:

```bash
dotnet run --project ChargyVerify -- <file>...
```

```
Charging session 1: verified
  identification:   1546961267168:463645022654661183:1
  measured:         2019-01-08T15:27:50.000Z .. 2019-01-08T15:50:02.000Z
  EVSE:             DE*BDO*74778874*1
  energy meter:     0901454D4800007F9F3E
  authorized by:    235DD5BB
  ENERGY_TOTAL: 2 reading(s), 2 with a valid signature
    6484 WATT_HOUR (110281 .. 116765)
```

It exits `0` when everything read verified, `1` when something did not, `2` when the
input was not charge transparency data at all and `64` when the command line made no
sense — so it can be used from a script as well as read by a person. `--help` lists
the options; `--json` prints the charge transparency record itself instead of a
report.


## Project Status

ChargyCore.NET has been ported from ChargyCore.TS. The porting strategy, the phase
plan and every deliberate deviation are documented in
[`PORTING_PLAN.md`](PORTING_PLAN.md).

| Phase | Scope | Status |
|---|---|---|
| 0 | Repository, solution, projects, test fixtures | ✅ **done** |
| 1 | ChargyLib, data structures, i18n, validation rules | ✅ **done** |
| 2 | Cryptography (ECDSA, EdDSA, ML-DSA), ACrypt, signed JSON | ✅ **done** |
| 3 | Content format detection, archives, PDF/A-3, QR codes | ✅ **done** |
| 4 | The charge transparency data formats | ✅ **done** |
| 5 | Charge Transparency Live Link, URL resolution | ✅ **done** |
| 6 | Documentation, samples, packaging | ✅ **done** |

Phase 4 in detail:

| Format | Status |
|---|---|
| SAFE XML container | ✅ **done** |
| Alfen | ✅ **done** |
| OCMF, incl. the BET tariff text extension and the modern signatures | ✅ **done** |
| EMH, EDL40 (SML) | ✅ **done** |
| chargeIT, BSM, GDF | ✅ **done** |
| Mennekes, ChargePoint, PCDF | ✅ **done** |
| PTB, XMLContainer, KEBA | ✅ **done** |
| QIDigital (DCC / DCoA / DCoC), OCPI | ✅ **done** |
| Digital calibration certificates (PTB DCC 3.4.0: XML, mCBOR-DCC) | ✅ **done** |

The verification reports of all 23 shared golden files match ChargyCore.TS
byte-for-byte. Two formats are worth naming explicitly: **GDF** is ported and
exercised by no fixture in either implementation, and **QIDigital** is a data model
only — upstream declares 34 TypeScript interfaces and no parser, so the round trip is
the only claim available for it. Real certificates are read by `EV.DCCVerification`.

ChargyCore.TS **declares** the three live-link transports (`https`, `httpSSE`,
`websocket`) and a TOTP configuration and implements neither, so there was nothing to
port. ChargyCore.NET implements them as new functionality — see below.


## Watching a charging session while it happens

A charge transparency file is written after the fact. A *live link* — the QR code on
the station's display — is the same evidence while the car is still plugged in.

```csharp
using cloud.charging.open.chargy.LiveLink;

var client = new ChargeTransparencyLiveLinkClient(detector);

await foreach (var update in client.Connect(liveLink, cancellationToken: token))
    if (update.Result is ChargeTransparencyRecord record)
        Console.WriteLine($"{update.Endpoint}: {record.ChargingSessions[0].VerificationResult?.Status}");
```

Every update goes through the same pipeline as a file: what arrives over a WebSocket is
not more trustworthy for having arrived quickly, so it is verified the same way.
Nothing happens unless an application asks for it — this is the only part of Chargy
that opens a network connection on an EV driver's behalf.

The transports are tried in the order the live link states them, or in the order the
application prefers. Within a transport, addresses are chosen the way DNS chooses
service records — lower `priority` first, equal priorities drawn in proportion to their
`weight` — and an address that never answers is passed over for the next. An `https`
transport may state a `refresh` period, which is how often the station itself thinks it
is worth asking again; the client's own interval, ten seconds unless configured, applies
only where a document says nothing. A transport may also name `customHeaders` its
endpoint expects; the literal ones are sent with every request to it.

A live link read through the detector says whether it is signed. The operator may sign
the document as a whole, which is what ties the addresses and the listed keys to whoever
signed them, and a grid operator signs the power constraints it sends.
`SignatureVerification` holds the outcome per signature, and `Warnings` what did not
verify — never a reason to refuse the document, since its transports still work and its
meter values carry signatures of their own.

A live link may also carry the signed meter values measured so far, and those are
evidence like any other — no request, no observation, they are in the document already:

```csharp
var meterValues = detector.TryToParseLiveLinkMeterValues(liveLink);

if (meterValues is not null)
    Console.WriteLine($"{meterValues.ChargingSessions[0].Measurements[0].Values.Count} readings so far");
```

They come back as an ordinary charge transparency record, verified through the same
pipeline, using the public keys the very same document carries — regularly more than
one of them, because a session's start and end value are often signed by the meter while
the readings in between are signed by the operator. The live link stays a live link: it
describes a charging session that is still running, a record a collection of finished
ones, and an application shows the two differently. A link that has measured nothing yet
yields `null`.

Where a transport is protected by a time-based one-time password, the current one is
sent in the `TOTP` header of every request. The scheme is the one of the
[Dynamic QR-Codes](https://github.com/OpenChargingCloud/DynamicQRCodes) reference
implementations, built for the EU AFIR and adopted into OCPP v2.1, and it is
implemented in Hermod rather than here: two implementations of one algorithm would
drift, and a password that the station and the phone derive differently locks a driver
out of their own charging session. ChargyCore's tests check Hermod against the
reference implementation's own vectors.


## Readings checked with a key someone vouches for

A charge transparency file brings the meter's key along, which proves only that whoever
wrote the file had it. Where a roaming network vouches for the key of an EVSE's meter, the
caller verifies that evidence itself and hands the key over as a `MeterKeyBinding` — no
file can make one, whatever fields it carries:

```csharp
using cloud.charging.open.chargy.Formats.OCMF;

var result = MeterKeyVerification.VerifyOCMFSessionWithMeterKey(session, binding);

if (result.Status == MeterKeyVerificationStatus.Verified)
    Console.WriteLine($"{result.SignatureCount} original documents verified with the EVSE's key");
```

Every original OCMF document is read anew with exactly that key; its signed meter and
EVSE are compared with the binding, and what the session displays with what the documents
say. A key in the container that differs is reported as `KeyConflict`, never replaced.
`VerifyHistoricalOCMFSession` checks each document with the key that was the meter's at
the times of its readings, `OCMFSessionPriceContext` binds a price to the one signed
start of a session and compares its rates with the signed tariff texts in exact cents,
and `LiveLink.LiveSessionContinuity` accepts a live session document only as the next one
after the one before — and as the operator's own only by keys obtained independently.


## Related projects

- [Chargy Core TS](https://github.com/OpenChargingCloud/ChargyCore.TS), the TypeScript implementation this port is derived from
- [Chargy Web App](https://github.com/OpenChargingCloud/ChargyWebApp/) (node.js), live demo at [https://chargy.charging.cloud](https://chargy.charging.cloud)
- [Chargy Desktop App](https://github.com/OpenChargingCloud/ChargyDesktopApp/) (Electron)
- [Chargy Mobile Apps](https://github.com/OpenChargingCloud/ChargyMobileApp/) (Android/iOS)


## Solution layout

```
ChargyCore.slnx
├── ChargyCore/            The library, assembly "cloud.charging.open.chargy"
├── ChargyCore.QRCodes/    QR code reading, assembly "cloud.charging.open.chargy.qrcodes"
├── ChargyVerify/          Command line verifier, a worked example of the API
└── ChargyCoreTests/       NUnit test project incl. all charge transparency test fixtures
```

Reading a QR code means decoding PNG, JPEG, GIF, WEBP, BMP and SVG, which is by far the
heaviest dependency in this project. It therefore lives in its own assembly behind
`IQRCodeDecoder`, so that a consumer who only ever verifies OCMF strings on a server does
not have to carry an image stack. This mirrors ChargyCore.TS, where the image modules are
optional dependencies and QR code reading simply degrades when they are absent.

Use sibling checkouts for the .NET projects. Styx, COSE and DCC must
use one MetrologicalCBOR project. [`ci.yml`](.github/workflows/ci.yml) pins the
tested revision of every one of them.

```bash
git clone https://github.com/Vanaheimr/Styx.git
git clone https://github.com/Vanaheimr/COSE.NET.git
git clone https://github.com/Vanaheimr/Hermod.git
git clone https://github.com/Vanaheimr/TOTP.NET.git
git clone https://github.com/Vanaheimr/MetrologicalCBOR.NET.git
git clone https://github.com/Vanaheimr/DCC.NET.git
git clone https://github.com/OpenChargingCloud/ChargyCore.NET.git
export MetrologicalCBORProject="$PWD/MetrologicalCBOR.NET/MetrologicalCBOR/MetrologicalCBOR.csproj"
```

In PowerShell set `$env:MetrologicalCBORProject` to the absolute path
of the same project before building.

### Cross-implementation verification

Run `dotnet test ChargyCoreTests --filter FullyQualifiedName~ReportParityTests`.
The portable cases derive from ChargyCore.TS revision `6df9d69`, corpus
SHA-256 `c34c0b3c7e426637421971c7ab23050659aed9036d197659cd7e901e4bf0ce04`.
VerificationReport.Read and FromMcbor support v6 and v7. Decision logs
v2 and v3 bind each original producer's bytes. Reports read from storage
remain non-fresh. EvaluateV7Findings recomputes the non-software fields of a
v7 report that another implementation or another build created.

### Audit reports (v7)

A v7 report also identifies the policy with its trust anchors, the billing
data, and the software that computed it. It is only created on request:

```csharp
var report = await VerificationReport.Create(files, rules, reportVersion: 7);
```

`software.components` states the digests of all sources, those of the sibling
repositories included, and the NuGet packages. To check it, keep the inventory
of a build you trust, `VerificationInventory.Build.ToJSON()`, and authenticate
it independently of the report:

```csharp
var trusted = VerificationInventory.Parse(inventoryJSON);
var matches = trusted.Describes(report);
```

A report can claim any build. Only its signature says who claims it, and
nothing in it proves which software ran. Source paths begin with the name of
the directory a sibling repository was cloned into, so keep the names above.
After changing a package, commit the updated `ChargyCore/packages.lock.json`.
Building for one runtime (`dotnet publish -r linux-x64`) does not change it. NuGet
then writes a lock file of its own below `obj/` and does not compare the two.

### Digital calibration certificates

Hand the certificates (XML or mCBOR-DCC) over together with the record, and
say which laboratories you trust:

```csharp
var report = await VerificationReport.Create(files,
                                             new ValidationRules(EnergyBalance: new BalancePolicy("1.2 kWh", "2", "independent")),
                                             dccTrust: DCCTrustPolicy.Parse(policyJSON));
```

The policy pins public keys, and optionally a laboratory code, a signature
policy (`RequireHybrid`, `RequirePostQuantum`) and a maximum calibration age.
An intact embedded signature alone does not authorize a laboratory. Without a
policy the certificates are read and reported as untrusted, and no balance is
decided with them. `DCCTrustPolicy.Disabled` ignores certificates altogether.
EvidencePackageOptions.DCCTrust archives the policy, so that the package can be
replayed with the same laboratories, here and by ChargyCore.TS.

MeterTrustPolicy.HistoricalWWCP accepts the external WWCP anchor, identity
key IDs and optional witness policy. The signed publication binds the tree.
The native PublicationPolicy API continues to require exact caller pins for
both tree and checkpoint.

## Development

```bash
dotnet build ChargyCore.slnx
```

```bash
dotnet test ChargyCore.slnx
```

```bash
dotnet run --project ChargyVerify -- --help
```

The build settings and the package metadata shared by every project live in
[`Directory.Build.props`](Directory.Build.props). `GenerateDocumentationFile` is on, so
an undocumented public member is a warning, and the build runs warning-free.

CI builds and tests on **Debian 13** and **Windows**, the same two legs as
[Styx](https://github.com/Vanaheimr/Styx) and [Hermod](https://github.com/Vanaheimr/Hermod)
— Debian because that is what this code runs on in production, in a `debian:13` container
since GitHub offers no Debian runner image.

Windows is there for a specific reason: the test fixtures are signed charge transparency
records, so their bytes are what is under test, and a Windows checkout rewrites line
endings by default. [`.gitattributes`](.gitattributes) prevents that, and the Windows leg
is what proves it — before building, every tracked file on disk is compared against the
bytes the repository holds. The GitHub Windows image runs with `core.autocrlf=true` and
does rewrite the repository's other files — 199 of them the last time the leg reported a
count; all 265 fixtures come through untouched.

A [nightly workflow](.github/workflows/nightly.yml) runs the same suite again when nobody
pushed, with the newest commits of Styx, COSE.NET, Hermod and TOTP.NET. CI pins them, so a
breaking change there is a red night and not a red pull request. Each night prints the
commits it used; after a green one they can become the new pins. It also
compares all 265 fixtures with `ChargyCore.TS` byte for byte, which is the one half of the
parity contract neither test suite can check on its own: each only ever sees its own copy.

All cryptography is provided by [BouncyCastle](https://www.bouncycastle.org/) — ECDSA over
secp192k1, secp192r1, secp224k1, secp256k1, secp256r1, secp384r1 and secp521r1, plus the
RFC 5639 curves brainpoolP256r1 and brainpoolP384r1 — which OCMF names without their "P";
Ed25519, Ed25519ctx, Ed25519ph, Ed448 and Ed448ph; and the FIPS 204 parameter sets
ML-DSA-44, ML-DSA-65 and ML-DSA-87.

OCMF, however, is verified on exactly the curves ChargyCore.TS verifies it on, because
Chargy Web, Desktop and Mobile run ChargyCore.TS and a charging session has to get the
same verdict whichever Chargy checks it. A document signed on `brainpool256r1` or
`brainpool384r1` is recognised and reported as `UnknownSignatureFormat`, as it is there.
In every format, a session with valid signatures on a 192 or 224 bit curve stays valid and
gets the warning `Verification_OutdatedCryptography`: older meters in the field use them,
but they are below the security level recommended today. Of the algorithms that are verified, `secp384r1` paired with SHA-256 uses a
digest that does not match its curve — but meters were built that way and signed real
charging sessions with it, so Chargy verifies them exactly as they were signed rather than
"correcting" anything.

That every one of these curves is checkable rests on the public keys arriving as a DER
`SubjectPublicKeyInfo`, which names its curve by object identifier — and every curve has
one. COSE cannot do the same for three of them: a COSE key names its curve through the
IANA "COSE Elliptic Curves" registry, which has entries for P-256, P-384, P-521, secp256k1
and the brainpool curves, but none for secp192r1, secp192k1 and secp224k1 — the curves of
the EMH, GDF, Alfen and legacy ChargePoint meters. A live link may still list a key as a
COSE key on a registered curve; a key on one of the other three has to be a
`SubjectPublicKeyInfo`, and a COSE key that names no registered curve is reported as such
rather than taken for a broken one.


### Packaging

`dotnet pack` on the two library projects produces `cloud.charging.open.chargy` and
`cloud.charging.open.chargy.qrcodes`, each with the XML documentation, this README and
a `.snupkg` of debug symbols. Project by project rather than solution-wide, because
Styx, COSE.NET and Hermod are in the solution as well.

ChargyCore.NET is consumed as a project reference, exactly as this repository's own CI
does, and as Hermod itself consumes Styx.


### Verification report parity

The `*.expected.txt` files under `ChargyCoreTests/TestData/` are shared byte-for-byte with
ChargyCore.TS. Both implementations render every parsed Charge Transparency Record into the
same implementation-independent plain text report and compare it line by line. This makes
semantic equivalence of the two implementations an automatically verified property rather
than an assumption.


## Funding

This Open Source project is partially funded by the [NGI Zero Commons Fund](https://nlnet.nl/commonsfund/) as part of our [EVQI project](https://nlnet.nl/project/EVQI/).

We also appreciate any additional funding and long-term support for the Chargy family, for example via [GitHub Sponsors](https://github.com/sponsors/GraphDefined), as it helps us keep the project sustainable, independent and useful for the entire e-mobility community.

<center>
  <img src="images/NGI0_tag.svg" height="30">
</center>
