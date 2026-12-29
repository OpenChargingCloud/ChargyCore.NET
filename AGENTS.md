# Working on ChargyCore.NET

This library verifies signed charging sessions for the German calibration law
("Eichrecht"), offline. It is the .NET port of
[ChargyCore.TS](https://github.com/OpenChargingCloud/ChargyCore.TS), and both have
to reach the same verdict about the same file. Use English for code, comments,
documentation and commit messages.

## Start here

- Check `git status` and `git diff` before editing. Keep changes you did not make.
- Read the part of [PORTING_PLAN.md](PORTING_PLAN.md) that covers your topic: §4 design
  decisions, §7b what was taken over from upstream and when, §8 decisions and the table
  of deliberate deviations.
- Look at the same place in ChargyCore.TS before you change a verdict, a report or a
  file format. Its own [AGENTS.md](https://github.com/OpenChargingCloud/ChargyCore.TS/blob/master/AGENTS.md)
  applies there.

## Find the right file

| Area | Where |
| --- | --- |
| Charge transparency formats and containers | `ChargyCore/Formats/`, one folder per format |
| What applies to every record after parsing (merging, plausibility, warnings) | `ChargyCore/Formats/ChargeTransparencyRecordProcessor.cs`, `SignedReadings.cs` |
| Recognising a file, archives, PDF attachments | `ChargyCore/IO/` |
| Records, sessions, measurements, results | `ChargyCore/DataStructures/` |
| Signatures, curves, public keys | `ChargyCore/Crypto/` |
| Vehicle receipts (CTR-EV), calibration certificates (DCC), uncertainties | `ChargyCore/EV/` |
| Verification reports, evidence packages, long-term verification | `ChargyCore/Audit/` |
| Live links | `ChargyCore/LiveLink/` |
| QR codes, the only project with an image stack | `ChargyCore.QRCodes/` |
| Command line verifier | `ChargyVerify/` |
| Tests and fixtures | `ChargyCoreTests/`, `ChargyCoreTests/TestData/` |

## Rules to keep

**Verification**

- A valid signature and a trusted key are two different statements. Never trust a key or
  a certificate because the file under test contains it.
- Never take over a verification result that a file states. Compute it again.
- Every reading that is shown must be the signed one. Compare value, unit, scale, time
  and meter with the signed data.
- The library makes no network calls unless the caller passes a resolver.
- Do not use `Double` for energies, times or uncertainties. Use `Decimal`,
  `MetrologicalValue`, or the exact arithmetic in `EV/`.
- Input is untrusted. Keep the limits on size and depth, and check a declared length
  before allocating memory for it.
- Use the time zone and offset of the record, never those of the host. Format and parse
  with `CultureInfo.InvariantCulture`.

**Parity with ChargyCore.TS**

- These files are byte-identical with upstream. Do not edit them here. Change them there
  first, then copy them: `ChargyCoreTests/TestData/`, `ChargyCore/Audit/*.schema.json`,
  `ChargyCore/Resources/` and `documentation/`. The exceptions are
  `documentation/Port-c96b5c0.md` and six report vectors in `TestData/VerificationReport/`.
- Never change an `*.expected.txt` file to make a test pass.
- Published schemas are frozen. A new report field needs a new version, upstream first.
- Fix a bug that upstream has too in both repositories. If this port has to differ, add
  the reason to the table in PORTING_PLAN.md §8 and a test that shows the difference.
- When you take over upstream commits, compare the whole range of commits and record it in
  PORTING_PLAN.md §7b, including what needed no change.

## Build and test

You need the .NET 11 SDK and sibling checkouts of Styx, COSE.NET, Hermod, TOTP.NET,
DCC.NET and MetrologicalCBOR.NET next to this repository.
[README.md](README.md#solution-layout) lists the clone commands, and
[ci.yml](.github/workflows/ci.yml) the commit of each that is tested. Keep the directory
names, because v7 reports state them.

Set `MetrologicalCBORProject` to the absolute path of
`MetrologicalCBOR.NET/MetrologicalCBOR/MetrologicalCBOR.csproj` first. Otherwise two copies
of that library end up in one build.

```sh
dotnet build ChargyCore.slnx --configuration Release
dotnet test ChargyCore.slnx --configuration Release --no-build
```

- The build has to stay free of warnings. An undocumented public member is one.
- Run one test class with `--filter FullyQualifiedName~ReportParityTests`.
- After changing a package, or a sibling's packages, commit the updated
  `ChargyCore/packages.lock.json`. CI fails if it is out of date.
- Raise the pins in `ci.yml` together. `nightly.yml` builds with the newest commits of the
  siblings, except DCC.NET and MetrologicalCBOR.NET, which it pins as well.
- ChargyCore.TS compares the reports of both implementations with
  `npm run test:differential`. Set `CHARGY_NET_ROOT` to the directory that holds this
  repository and its siblings. Run it for changes to reports, evidence packages or the
  verdict of a session.

## Style

Follow the code around you: block-scoped namespaces, `#region` sections, framework type
names (`String`, `Byte`, `Boolean`), aligned declarations, parameters in PascalCase, and XML
documentation on public members. New source files start with the AGPL header of the
existing ones. A comment says why, not what.

Keep line endings as git delivers them. `.gitattributes` protects the fixtures, whose
bytes are signed. Do not let an editor or a script rewrite them.

## Prepare the change

- Add a test that fails without the change.
- Update [CHANGELOG.md](CHANGELOG.md), and [README.md](README.md) if its examples or
  statements are affected.
- Do not commit, tag, push or open a pull request unless you are asked to. Do not work on
  `master`, and do not bypass commit signing.
- Follow [SECURITY.md](SECURITY.md) for vulnerabilities. Ask before a commit, a changelog
  entry or a fixture reveals one that is not fixed yet.
- State which checks you ran and which you left out.
