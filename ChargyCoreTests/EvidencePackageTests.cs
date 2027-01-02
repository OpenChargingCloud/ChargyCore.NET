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

using System.Security.Cryptography;
using System.Text;

using Newtonsoft.Json.Linq;

using NUnit.Framework;

using cloud.charging.open.chargy.Audit;

using Report = cloud.charging.open.chargy.Audit.VerificationReport;

#endregion

namespace cloud.charging.open.chargy.tests
{

    /// <summary>
    /// An evidence package holds the original files, the policy, the report and its
    /// decisions. Nobody may exchange, add or leave out a part of it, not even with a
    /// ZIP writer that recalculates every checksum.
    ///
    /// Ported from upstream's VerificationEvidencePackage.tests.ts and
    /// VerificationDecisionLog.tests.ts, and from audit/archive.rs of ChargyCore.RS.
    /// </summary>
    [TestFixture]
    public class EvidencePackageTests : AChargyTests
    {

        #region (private) Data and helpers

        private const String Name = "historical-session.chargy";

        private static readonly EvidencePackageTrust unsigned = new (AllowUnsigned: true);

        private static Byte[] Data => ReadBinaryFixture("POISession/" + Name);

        private static FileInfo File(String FileName, Byte[] Data)
            => new (FileName, Data, "application/json");

        private static ECDsa NewKey()
            => ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP384);

        private static Task<Byte[]> Unsigned(params FileInfo[] Files)
            => VerificationEvidencePackage.Create(Files.Length > 0 ? Files : [ File(Name, Data) ], new EvidencePackageOptions());

        private static async Task<(Byte[] Archive, EvidencePackageTrust Trust)> Signed()
        {

            using var manifestKey  = NewKey();
            using var reportKey    = NewKey();

            return (await VerificationEvidencePackage.Create([ File(Name, Data) ], new EvidencePackageOptions { ManifestKey = manifestKey, ReportKey = reportKey }),
                    new EvidencePackageTrust(EvidenceCose.PublicKey(manifestKey), EvidenceCose.PublicKey(reportKey)));

        }

        private static Dictionary<String, Byte[]> Entries(Byte[] Archive)
            => EvidenceArchive.Read(Archive);

        private static void Refused(Dictionary<String, Byte[]> Entries, EvidencePackageTrust Trust, String Because)
            => Assert.That(() => VerificationEvidencePackage.Open(EvidenceArchive.Write(Entries), Trust), Throws.InstanceOf<Exception>(), Because);

        /// <summary>
        /// Exchange or add one file and write a manifest that agrees with it.
        /// </summary>
        private static void Rewrite(Dictionary<String, Byte[]> Entries, String Path, Byte[] Bytes, String? NewRole = null)
        {

            Entries[Path]  = Bytes;

            var manifest   = ChargyLib.ParseJSON(Encoding.UTF8.GetString(Entries["manifest.json"]));
            var artifacts  = (JArray) manifest["artifacts"]!;
            var artifact   = artifacts.SingleOrDefault(item => (String?) item["path"] == Path);

            if (artifact is null)
                artifacts.Add(artifact = new JObject { ["path"] = Path, ["role"] = NewRole });

            artifact["length"]         = Bytes.Length;
            artifact["sha384"]         = Convert.ToHexStringLower(SHA384.HashData(Bytes));
            Entries["manifest.json"]   = AuditEncoding.Json (manifest);
            Entries["manifest.mcbor"]  = AuditEncoding.Mcbor(manifest);

        }

        #endregion


        #region The inventory is complete, whatever the checksums say

        [TestCase("inputs/0001.bin")]
        [TestCase("manifest.json")]
        [TestCase("manifest.mcbor")]
        [TestCase("manifest.cose")]
        [TestCase("policies/verification.json")]
        [TestCase("reports/verification.json")]
        [TestCase("reports/verification.mcbor")]
        [TestCase("reports/verification.cose")]
        [TestCase("reports/decisions.json")]
        public async Task AChangedOrMissingEntryIsRefused(String Path)
        {

            var (archive, trust) = await Signed();

            Assert.That(VerificationEvidencePackage.Open(EvidenceArchive.Write(Entries(archive)), trust).ManifestSignature, Is.EqualTo("verified"));

            var replaced = Entries(archive);
            Assert.That(replaced, Contains.Key(Path));
            replaced[Path] = [ 0 ];
            Refused(replaced, trust, "replaced");

            // The smallest possible change: one bit of the last byte.
            var changed = Entries(archive);
            changed[Path][^1] ^= 1;
            Refused(changed, trust, "one bit");

            var missing = Entries(archive);
            missing.Remove(Path);
            Refused(missing, trust, "missing");

        }

        [Test]
        public async Task AnAdditionalEntryIsRefused()
        {

            var (archive, trust) = await Signed();

            foreach (var path in new[] { "extra.bin", "inputs/0002.bin", "software/build.json", "software/application.json" })
            {
                var entries = Entries(archive);
                entries.Add(path, [ 0 ]);
                Refused(entries, trust, path);
            }

        }

        #endregion

        #region Who signed it is decided by the keys of the reader

        [Test]
        public async Task AnUnknownSignerIsRefusedAndNeverTreatedAsUnsigned()
        {

            var (archive, trust)  = await Signed();
            using var foreign     = NewKey();
            var foreignKey        = EvidenceCose.PublicKey(foreign);

            foreach (var (wrong, because) in new (EvidencePackageTrust?, String)[] {
                         (null,                                                                     "no key at all"),
                         (unsigned,                                                                 "unsigned allowed, but it is signed"),
                         (trust with { ManifestKey = foreignKey },                                  "a foreign manifest key"),
                         (trust with { ManifestKey = foreignKey, AllowUnsigned = true },            "a foreign manifest key, unsigned allowed"),
                         (trust with { ReportKey   = foreignKey },                                  "a foreign report key"),
                         (trust with { ReportKey   = null },                                        "no report key"),
                         (trust with { ManifestKey = null },                                        "no manifest key"),
                         (new EvidencePackageTrust(trust.ReportKey, trust.ManifestKey),             "both keys exchanged")
                     })
                Assert.That(() => VerificationEvidencePackage.Open(archive, wrong), Throws.InstanceOf<Exception>(), because);

        }

        [Test]
        public async Task AnUnsignedPackageIsOpenedOnlyOnRequest()
        {

            var archive     = await Unsigned();
            var (_, trust)  = await Signed();

            Assert.That(VerificationEvidencePackage.Open(archive, unsigned).ManifestSignature, Is.EqualTo("unsigned"));
            Assert.Catch(() => VerificationEvidencePackage.Open(archive));
            Assert.Catch(() => VerificationEvidencePackage.Open(archive, trust));
            Assert.Catch(() => VerificationEvidencePackage.Open(archive, trust with { AllowUnsigned = true }));

            // Whoever removes the signatures of a package gets no unsigned one for a reader that has keys.
            var (signed, signedTrust)  = await Signed();
            var stripped               = Entries(signed);
            stripped.Remove("manifest.cose");
            stripped.Remove("reports/verification.cose");
            Refused(stripped, signedTrust with { AllowUnsigned = true }, "stripped");

        }

        #endregion

        #region The decisions are derived from the report again

        /// <summary>
        /// Manifest, lengths and digests agree with the exchanged decisions.
        /// </summary>
        [Test]
        public async Task AnotherDecisionLogIsRefusedEvenWithARewrittenManifest()
        {

            var entries = Entries(await Unsigned());
            Rewrite(entries, "reports/decisions.json", AuditEncoding.Json(new JObject { ["decisions"] = new JArray() }));

            Assert.That(Assert.Catch(() => VerificationEvidencePackage.Open(EvidenceArchive.Write(entries), unsigned))!.Message,
                        Does.Contain("decision log"));

        }

        #endregion

        #region What was handed over is kept byte for byte

        [Test]
        public async Task TheOrderEqualNamesAndUnreadableFilesAreKept()
        {

            var first    = Data;
            var pending  = Unsigned(File("private/" + Name, first), File(Name, [ 0xff ]));
            Array.Clear(first);

            var archive  = await pending;
            var opened   = VerificationEvidencePackage.Open(archive, unsigned);

            Assert.Multiple(() => {
                Assert.That(opened.Files.Select(file => file.Name),  Is.EqualTo(new[] { Name, Name }));
                Assert.That(opened.Files[0].Data.ToArray(),          Is.EqualTo(Data));
                Assert.That(opened.Files[1].Data.ToArray(),          Is.EqualTo(new Byte[] { 0xff }));
                Assert.That(Encoding.Latin1.GetString(archive),      Does.Not.Contain("private/"));
            });

            Assert.That((await VerificationEvidencePackage.Reproduce(archive, unsigned)).Reproduced,  Is.True);
            Assert.That(await Unsigned([.. opened.Files]),                                            Is.EqualTo(archive));

        }

        [Test]
        public async Task AnArchiveIsKeptAsItWasAndReplayedFromItsBytes()
        {

            var original  = ReadBinaryFixture("chargeIT/chargeIT-Testdata-02.zip");
            var archive   = await Unsigned(new FileInfo("original.zip", original));
            var opened    = VerificationEvidencePackage.Open(archive, unsigned);

            Assert.That(opened.Files.Single().Data.ToArray(),                                         Is.EqualTo(original));
            Assert.That(opened.Report.ToJSON()["sessions"]!.Count(),                                  Is.GreaterThan(0));
            Assert.That((await VerificationEvidencePackage.Reproduce(archive, unsigned)).Reproduced,  Is.True);

        }

        /// <summary>
        /// A package of ChargyCore.TS 0.22.2 with a changed record and its key file has
        /// the same findings today.
        /// </summary>
        [Test]
        public async Task TheFindingsOnAChangedRecordOfAnOlderVersionAreRepeated()
        {

            var trust   = new EvidencePackageTrust(
                              Convert.FromHexString("a501020338222002215830c41da4a2af8dccb4d454d2ee04ed9f7a160cd7d8e7304a711e390a3784c535d51ac0d4ac94de9746750e1147184c4a312258306995f590ae51e54cc423a6c0d63d41b67504038a8f804e67bb076d2d31a5264bc4035899bd3f8529746d5ece9db828c9"),
                              Convert.FromHexString("a501020338222002215830e5144d40fd1eb3c01a48b64f0d1f9567609988efee351080b8cfd582bc6d3fd223d7e691eff5e3d456beb0d25473274c225830e28505c985677cb152f9f2dcafec4380129c6df067aad57dd80b7e622110de1ee94b1194375c1169af245d4c2fc6d52f")
                          );
            var replay  = await VerificationEvidencePackage.Reproduce(
                              ReadBinaryFixture("VerificationReport/changed-record-v0-22-2.vep"),
                              trust,
                              new EvidenceReplayOptions { ApprovedPolicySha256 = "84742f62a70f47a89e65c4220e66d8c660c76d1c8bbe054abea7505077797d6e" }
                          );

            Assert.Multiple(() => {
                Assert.That(replay.FindingsMatch,  Is.True);
                Assert.That(replay.PolicyMatches,  Is.True);
                Assert.That(replay.Differences,    Is.EqualTo(new[] { "/software/name", "/software/version" }));
                Assert.That(replay.ActualReport.ToJSON().SelectToken("sessions[0].measurements[0].readings[0].errorCodes")!.Values<String>(),
                                                   Is.EqualTo(new[] { "Verification_SignatureMismatch" }));
            });

        }

        /// <summary>
        /// The records within a package are evidence and no import.
        /// </summary>
        [Test]
        public async Task APackageIsNoOrdinaryArchiveOfRecords()
        {

            var report = await Report.Create([ new FileInfo("archive.zip", await Unsigned()) ], ValidationRules.Default);

            Assert.That(report.ToJSON()["sessions"], Is.Empty);

        }

        #endregion

        #region The archive has one possible form

        [Test]
        public async Task ChangedDataMissingAndAdditionalBytesAreRefused()
        {

            var archive  = await Unsigned();
            var offset   = archive.AsSpan().IndexOf(Data);

            Assert.That(offset, Is.GreaterThan(0));

            var changed  = archive.ToArray();
            changed[offset] = 0;

            foreach (var invalid in new Byte[][] { changed, archive[..^1], [.. archive, 0], [ 0, .. archive ], [] })
                Assert.Catch(() => VerificationEvidencePackage.Open(invalid, unsigned));

        }

        /// <summary>
        /// There is no byte without a meaning: neither in the data nor in the headers
        /// of the archive, where readers of ZIP files differ.
        /// </summary>
        [Test]
        public void EveryChangedByteAndEveryTruncationIsRefused()
        {

            var archive = EvidenceArchive.Write(new Dictionary<String, Byte[]> {
                              { "a/1.bin",  [ 1, 2, 3 ] },
                              { "b.json",   Encoding.UTF8.GetBytes("{}") }
                          });

            Assert.That(EvidenceArchive.Read(archive), Has.Count.EqualTo(2));

            for (var i = 0; i < archive.Length; i++)
            {

                var changed = archive.ToArray();
                changed[i] ^= 1;

                Assert.That(() => {
                    var read = EvidenceArchive.Read(changed);
                    // A changed name can be a valid one. The manifest has to notice that.
                    if (read.Keys.Order(StringComparer.Ordinal).SequenceEqual([ "a/1.bin", "b.json" ]))
                        return;
                    throw new InvalidDataException("another name");
                }, Throws.InstanceOf<Exception>(), $"byte {i}");

                Assert.That(() => EvidenceArchive.Read(archive[..i]), Throws.InstanceOf<Exception>(), $"length {i}");

            }

        }

        [TestCase("../secret")]
        [TestCase("/secret")]
        [TestCase("C:/secret")]
        [TestCase("a\\b.bin")]
        [TestCase("inputs/0001..bin")]
        [TestCase("inputs/0001.")]
        [TestCase("inputs/.bin")]
        [TestCase("inputs//0001.bin")]
        [TestCase("Inputs/0001.bin")]
        [TestCase("inputs/0001.bin\n")]
        [TestCase("")]
        public void APathOutsideTheLayoutIsRefused(String Path)

            => Assert.That(() => EvidenceArchive.Write(new Dictionary<String, Byte[]> { { Path, [ 1 ] } }),
                           Throws.TypeOf<InvalidDataException>().With.Message.Contains("path"));

        #endregion

        #region Build evidence

        /// <summary>
        /// Packages of ChargyCore.TS can carry the software they were made with. Such
        /// a file is handed out, but only when the manifest lists it.
        /// </summary>
        [TestCase("software/build.json",     "buildManifest")]
        [TestCase("software/sbom.cdx.json",  "cyclonedxSBOM")]
        [TestCase("software/sbom.spdx.json", "spdxSBOM")]
        public async Task SoftwareEvidenceIsReadWhenTheManifestListsIt(String Path, String Role)
        {

            var entries = Entries(await Unsigned());
            entries.Add(Path, [ 1 ]);
            Refused(entries, unsigned, "not listed");

            Rewrite(entries, Path, [ 1, 2 ], Role);
            Assert.That(VerificationEvidencePackage.Open(EvidenceArchive.Write(entries), unsigned).SoftwareEvidence[Role], Is.EqualTo(new Byte[] { 1, 2 }));

        }

        #endregion


        #region The decision log

        private const String Limited = "chargeIT/chargeIT-Testdata-02.chargy";

        private static Task<Report> LimitedReport(ValidationRules Rules, String? Text = null)
            => Report.Create([ new FileInfo("chargeIT-Testdata-02.chargy", Text is null ? ReadBinaryFixture(Limited) : Encoding.UTF8.GetBytes(Text)) ], Rules);

        private static JArray Decisions(Report Report)
            => (JArray) ChargyLib.ParseJSON(Encoding.UTF8.GetString(VerificationDecisionLog.Create(Report)))["decisions"]!;

        private static JObject Decision(Report Report, String Rule)
            => (JObject) Decisions(Report).Single(decision => (String?) decision["ruleId"] == Rule);

        /// <summary>
        /// VerificationDecisionLog.tests.ts:33.
        /// </summary>
        [Test]
        public async Task AValidSignatureIsDifferentFromATriggeredEnergyRule()
        {

            var report  = await LimitedReport(TotalEnergyRule(">=", "648.4", "Wh"));
            var log     = VerificationDecisionLog.Create(report);
            var text    = Encoding.UTF8.GetString(log);
            var limit   = Decision(report, "Energy.ImportLimit");

            Assert.Multiple(() => {
                Assert.That((String?) ChargyLib.ParseJSON(text)["reportSha256"],  Is.EqualTo(Convert.ToHexStringLower(SHA256.HashData(report.Serialize()))));
                Assert.That((String?) Decision(report, "Session.Signature")["result"],  Is.EqualTo("valid"));
                Assert.That((String?) limit["result"],                            Is.EqualTo("implausible"));
                Assert.That((String?) limit["reason"],                            Is.EqualTo("ENERGY_RULE_MATCHED"));
                Assert.That((String?) limit["operands"]!["delta"],                Is.EqualTo("2334240 J"));
                Assert.That((String?) limit["operands"]!["operator"],             Is.EqualTo(">="));
                Assert.That((String?) limit["operands"]!["threshold"],            Is.EqualTo("2334240 J"));
                Assert.That(VerificationDecisionLog.Verify(report, log),          Is.True);
            });

            foreach (var (from, to) in new[] {
                         ("\"ruleVersion\":1",  "\"ruleVersion\":2"),
                         ("\"ruleVersion\":1",  "\"ruleVersion\":1,\"ruleVersion\":1"),
                         ("2334240 J",          "0 J")
                     })
            {
                Assert.That(text, Does.Contain(from));
                Assert.That(VerificationDecisionLog.Verify(report, Encoding.UTF8.GetBytes(text.Replace(from, to))), Is.False, to);
            }

            Assert.That(VerificationDecisionLog.Verify(await LimitedReport(ValidationRules.Default), log), Is.False);
            Assert.That(VerificationDecisionLog.Verify(report, Encoding.UTF8.GetBytes("{}")),              Is.False);

        }

        /// <summary>
        /// VerificationDecisionLog.tests.ts:53.
        /// </summary>
        [Test]
        public async Task AMissingLimitIsDifferentFromAFailedSignature()
        {

            var without  = Decision(await LimitedReport(ValidationRules.Parse(new JObject())), "Energy.ImportLimit");
            var text     = ReadTextFixture(Limited);
            Assert.That(text, Does.Contain("116765"));
            var invalid  = Decision(await LimitedReport(ValidationRules.Default, text.Replace("116765", "116766")), "Energy.ImportLimit");

            Assert.Multiple(() => {
                Assert.That((String?) without["result"],  Is.EqualTo("not-evaluated"));
                Assert.That((String?) without["reason"],  Is.EqualTo("ENERGY_RULE_UNAVAILABLE"));
                Assert.That((String?) invalid["result"],  Is.EqualTo("not-evaluated"));
                Assert.That((String?) invalid["reason"],  Is.EqualTo("VERIFIER_NOT_VALID"));
            });

        }

        /// <summary>
        /// VerificationDecisionLog.tests.ts:68.
        /// </summary>
        [Test]
        public async Task EVFindingsAndBothEnergyDirectionsAreDecisionsOfTheirOwn()
        {

            var report   = await Report.Create([ new FileInfo("ev.json", ReadBinaryFixture("CTR-EV/full-session-ctr-ev.json")) ], ValidationRules.Default);
            var session  = report.ToJSON()["sessions"]![0]!;
            var codes    = Decisions(report).Where(decision => (String?) decision["ruleId"] == "EV.Finding").Select(decision => (String?) decision["reason"]).ToArray();

            Assert.Multiple(() => {
                Assert.That(codes,                                                                  Is.Not.Empty);
                Assert.That(codes,                                                                  Is.EqualTo(session["evFindingCodes"]!.Values<String>()));
                Assert.That((String?) Decision(report, "EV.Reconciliation.Charge")   ["result"],    Is.EqualTo((String?) session["dimensions"]!["evReconciliation"]!["charge"]));
                Assert.That((String?) Decision(report, "EV.Reconciliation.Discharge")["result"],    Is.EqualTo((String?) session["dimensions"]!["evReconciliation"]!["discharge"]));
            });

        }

        /// <summary>
        /// VerificationDecisionLog.tests.ts:81: a decision names what it was based on,
        /// so that every one of its pointers leads somewhere.
        /// </summary>
        [TestCase("historical.embedded.report.json")]
        [TestCase("historical.report.json")]
        [TestCase("ptb.json")]
        public void EveryDecisionPointsToItsEvidence(String Fixture)
        {

            var report     = Report.Read(ReadBinaryFixture("VerificationReport/" + Fixture));
            var json       = report.ToJSON();
            var decisions  = Decisions(report);
            var pointers   = decisions.SelectMany(decision => decision["evidence"]!.Values<String>()).OfType<String>().ToArray();

            Assert.That(pointers, Is.Not.Empty);

            foreach (var pointer in pointers)
            {

                JToken? item = json;

                foreach (var field in pointer[1..].Split('/'))
                {
                    item = item is JArray list ? list[Int32.Parse(field, System.Globalization.CultureInfo.InvariantCulture)] : ((JObject) item!).Property(field)?.Value;
                    Assert.That(item, Is.Not.Null, pointer);
                }

            }

            if (Fixture == "historical.embedded.report.json")
            {

                Assert.That(decisions.Count(decision => (String?) decision["ruleId"] == "OCMF.MeterKey.HistoricalBinding"),  Is.EqualTo(2));
                Assert.That((String?) Decision(report, "MeterKey.InclusionProof")["result"],                                  Is.EqualTo("verified"));

                var log = Encoding.UTF8.GetString(VerificationDecisionLog.Create(report));
                Assert.That(VerificationDecisionLog.Verify(report, Encoding.UTF8.GetBytes(log.Replace("HistoricalBinding", "Snapshot"))), Is.False);

            }

        }

        #endregion

    }

}
