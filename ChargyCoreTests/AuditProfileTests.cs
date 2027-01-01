using System.Reflection;
using System.Security.Cryptography;
using System.Text;

using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.Audit;
using cloud.charging.open.chargy.EV;
using cloud.charging.open.chargy.Formats.OCMF;

using Report = cloud.charging.open.chargy.Audit.VerificationReport;

namespace cloud.charging.open.chargy.tests;

/// <summary>
/// Reports v7 of this port: ChargyCore.TS "Audit profile v7", and the inventory of the build that only .NET has to
/// collect from several repositories.
/// </summary>
[TestFixture]
public class AuditProfileTests : AChargyTests
{

    private const String Record  = "completed-session-with-evse-proof.chargy";
    private const String Core    = "ChargyCore.NET/ChargyCore/";
    private static readonly DateTimeOffset At = DateTimeOffset.FromUnixTimeMilliseconds(1793492181000);

    private static FileInfo Input(String path)  => new(Path.GetFileName(path), ReadBinaryFixture(path));
    private static FileInfo Input()             => Input("POISession/"+Record);
    private static JObject  JSON (String path)  => ChargyLib.ParseJSON(ReadTextFixture(path));
    private static String   Sha  (Byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static String   Sha  (JToken value) => Sha(AuditEncoding.Json(value));

    private static Task<Report> V7(params FileInfo[] files)
        => Report.Create(files, ValidationRules.Default, reportVersion: 7);

    private static MeterTrustPolicy WWCP()
    {
        var policy = JSON("VerificationReport/poi-trust.json");
        policy["historical"] = new JObject { ["requirePublication"] = true };
        return MeterTrustPolicy.HistoricalWWCP(policy, At);
    }

    private static String[] Paths(Report report, Int32 session)
        => report.ToJSON()["software"]!["components"]!["bySession"]![session]!.Values<String>().OfType<String>().ToArray();

    // The tests run below the repository they were built from.
    private static String Repository
    {
        get
        {
            var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ChargyCore.slnx"))) directory = directory.Parent;
            return directory?.FullName ?? throw new InvalidOperationException("The tests are not below their repository");
        }
    }

    private static String SourceDigest(String path)
        => Sha(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(Repository, path))).Replace("\r\n", "\n", StringComparison.Ordinal)));


    #region The inventory of the build

    [Test]
    public void TheBuild_KnowsItsSourcesInEveryRepository()
    {

        var build   = VerificationInventory.Build.ToJSON();
        var sources = build["sources"]!.ToDictionary(source => (String) source["path"]!, source => (String) source["sha256"]!);

        Assert.That(sources.Keys, Is.EqualTo(sources.Keys.Order(StringComparer.Ordinal)));
        Assert.That((String?) build["sourceTreeSha256"], Is.EqualTo(Sha(build["sources"]!)));
        Assert.That(sources.Keys.Select(path => path.Split('/')[0]).Distinct(), Is.EquivalentTo(new[] {
            "ChargyCore.NET", "Styx", "Hermod", "TOTP.NET", "COSE.NET", "DCC.NET", "MetrologicalCBOR.NET"
        }));
        // Nothing generated: the commit an assembly is stamped with would change the digest without a change of the code.
        Assert.That(sources.Keys.Where(path => path.Contains("/obj/") || path.Contains("/bin/")), Is.Empty);

        // Every source of the library is in it, exactly as it is in the repository.
        var library = Path.Combine(Repository, "ChargyCore");
        var files   = Directory.EnumerateFiles(library, "*.cs", SearchOption.AllDirectories).
                                Select(file => Path.GetRelativePath(library, file).Replace('\\', '/')).
                                Where (file => !file.StartsWith("obj/", StringComparison.Ordinal) && !file.StartsWith("bin/", StringComparison.Ordinal)).
                                ToArray();
        Assert.That(sources.Keys.Where(path => path.StartsWith(Core, StringComparison.Ordinal) && path.EndsWith(".cs", StringComparison.Ordinal)),
                    Is.EquivalentTo(files.Select(file => Core+file)));
        foreach (var file in files.Concat([ "ChargyCore.csproj", "VerificationInventory.targets", "Resources/validationRules.json" ]))
            Assert.That(sources[Core+file], Is.EqualTo(SourceDigest("ChargyCore/"+file)), file);

    }

    [Test]
    public void TheBuild_KnowsItsPackages()
    {
        var build    = VerificationInventory.Build.ToJSON();
        var packages = build["dependencies"]!.ToDictionary(package => (String) package["purl"]!, package => (String) package["integrity"]!);
        Assert.That((String?) build["packageLockSha256"], Is.EqualTo(SourceDigest("ChargyCore/packages.lock.json")));
        Assert.That(packages.Keys, Is.EqualTo(packages.Keys.Order(StringComparer.Ordinal)));
        var project = File.ReadAllText(Path.Combine(Repository, "ChargyCore", "ChargyCore.csproj"));
        foreach (System.Text.RegularExpressions.Match package in System.Text.RegularExpressions.Regex.Matches(
                     project, "<PackageReference Include=\"([^\"]+)\" Version=\"([^\"]+)\""))
            Assert.That(packages, Does.ContainKey($"pkg:nuget/{package.Groups[1].Value}@{package.Groups[2].Value}"));
        // The siblings are compiled from source, so they are no packages.
        Assert.That(packages.Keys.Where(purl => purl.Contains("Vanaheimr", StringComparison.OrdinalIgnoreCase) || purl.Contains("Styx")), Is.Empty);
    }

    /// <summary>A renamed or moved source must be noticed here and not by whoever asks for a report.</summary>
    [Test]
    public void EveryVerifierSource_IsPartOfTheBuild()
    {
        var known = VerificationInventory.Build.ToJSON()["sources"]!.Select(source => (String?) source["path"]).ToHashSet();
        var named = typeof(VerifierSource).GetFields(BindingFlags.Static | BindingFlags.NonPublic).
                        Where (field => field.IsLiteral && field.Name != "Core").
                        Select(field => (String?) field.GetRawConstantValue()).ToArray();
        Assert.That(named, Has.Length.EqualTo(26).And.All.Matches<String?>(known.Contains));
    }

    [Test]
    public async Task AReport_IsComparedWithATrustedInventory()
    {

        var report    = await V7(Input());
        var build     = VerificationInventory.Build;
        var published = VerificationInventory.Parse(ChargyLib.ParseJSON(build.ToJSON().ToString()));
        Assert.That(published.Describes(report));
        Assert.That(published.Describes(Report.Read(report.Serialize())));
        Assert.That(published.Describes(await Report.Create([ Input() ], ValidationRules.Default)), Is.False);

        VerificationInventory With(Action<JObject> change)
        {
            var manifest = build.ToJSON();
            change(manifest);
            manifest["sourceTreeSha256"] = Sha(manifest["sources"]!);
            return VerificationInventory.Parse(manifest);
        }
        Assert.That(With(_ => { }).Describes(report));
        Assert.That(With(manifest => manifest["sources"]![0]!.Remove()).Describes(report),                                Is.False);
        Assert.That(With(manifest => manifest["sources"]!.Last!["sha256"] = new String('0', 64)).Describes(report),       Is.False);
        Assert.That(With(manifest => manifest["dependencies"]![0]!.Remove()).Describes(report),                           Is.False);
        Assert.That(With(manifest => manifest["packageLockSha256"] = new String('0', 64)).Describes(report),              Is.False);

        // An inventory that contradicts itself is no answer to the question.
        foreach (var change in new Action<JObject>[] {
            manifest => manifest["sources"]![0]!.Remove(),
            manifest => ((JArray) manifest["sources"]!).Add(manifest["sources"]![0]!.DeepClone()),
            manifest => manifest["sources"]![0]!["sha256"] = 1,
            manifest => manifest.Remove("dependencies"),
            manifest => manifest["packageLockSha256"] = JValue.CreateNull()
        })
        {
            var manifest = build.ToJSON();
            change(manifest);
            Assert.Throws<InvalidDataException>(() => VerificationInventory.Parse(manifest));
        }

        // The frozen v7 reports of ChargyCore.TS come from another build.
        var other = Report.Read(Encoding.UTF8.GetBytes((String) JSON("VerificationReport/v7-billing.json")["reportJson"]!));
        Assert.That(build.Describes(other), Is.False);

    }

    #endregion

    #region The verifier sources of a session

    [TestCase("ALFEN/signed-negative-scale.alfen",             "Formats/Alfen/AlfenCrypt01.cs")]
    [TestCase("POISession/"+Record,                            "Formats/OCMF/OCMFCrypt01.cs")]
    [TestCase("format-audit/edl.xml",                          "Formats/EMH/EMHCrypt01.cs")]
    [TestCase("chargeIT/chargeIT-Testdata-02.chargy",          "Formats/EMH/EMHCrypt01.cs")]
    public async Task ASession_NamesTheSourceThatVerifiedIt(String fixture, String source)
    {
        var report  = await V7(Input(fixture));
        var paths   = Paths(report, 0);
        Assert.That(paths.Where(path => path.EndsWith("Crypt01.cs", StringComparison.Ordinal)), Is.EqualTo(new[] { Core+source }));
        Assert.That(paths, Is.SupersetOf(new[] { VerifierSource.RecordProcessor, VerifierSource.SessionDimensions, VerifierSource.EnergyQuantities }));
        Assert.That(paths, Does.Not.Contain(VerifierSource.MeterTrust));
        var modules = report.ToJSON()["software"]!["components"]!["modules"]!;
        Assert.That(modules.Select(module => (String?) module["path"]), Is.SupersetOf(paths));
        foreach (var module in modules)
            Assert.That((String?) module["sha256"], Is.EqualTo(SourceDigest(((String) module["path"]!)["ChargyCore.NET/".Length..])));
    }

    [Test]
    public async Task SeveralSessions_KeepTheirSourcesApart()
    {
        var alone    = await V7(Input());
        var combined = await V7(Input("ALFEN/signed-negative-scale.alfen"), Input());
        Assert.That(Paths(combined, 0), Does.Contain(VerifierSource.Alfen).And.Not.Contain(VerifierSource.OCMF));
        Assert.That(Paths(combined, 1), Is.EqualTo(Paths(alone, 0)));
        Assert.That(Paths(alone,    0), Does.Contain(VerifierSource.OCMF). And.Not.Contain(VerifierSource.Alfen));
        // A record cannot name its verifiers.
        var forged = ChargyLib.ParseJSON(ReadTextFixture("DCC/dc-overbilling-60kwh/session.json"));
        forged["chargingSessions"]![0]!["verifiedBy"] = new JArray(VerifierSource.PCDF);
        var report = await V7(new FileInfo("forged.json", Encoding.UTF8.GetBytes(forged.ToString())));
        Assert.That(Paths(report, 0), Does.Not.Contain(VerifierSource.PCDF).And.Contain(VerifierSource.Certificates));
        // Nothing verified, nothing named. The packages are stated anyway.
        var empty = (await V7()).ToJSON()["software"]!["components"]!;
        Assert.That(empty["modules"],      Is.Empty);
        Assert.That(empty["bySession"],    Is.Empty);
        Assert.That(empty["dependencies"], Is.Not.Empty);
    }

    /// <summary>
    /// ChargyCore.TS names six files for OCMF and four for calibration certificates (1d8c462). Both lists are spelled
    /// out here, so that a file added to or missing in <see cref="VerifierSource"/> is noticed.
    /// </summary>
    [Test]
    public async Task OCMFAndCertificates_NameEveryFileThatDecides()
    {

        String[] ocmf         = [ "Formats/OCMF/OCMFCrypt01.cs", "Formats/OCMF/OCMFDocumentScanner.cs", "Formats/OCMF/OCMFFormat.cs",
                                  "Formats/OCMF/OCMFSeries.cs", "Formats/OCMF/OCMFSignatureAlgorithm.cs", "Formats/OCMF/OCMFSignatureValidator.cs" ];
        String[] certificates = [ "EV/DCCMetrologicalProfile.cs", "EV/DCCSessionVerification.cs", "EV/DCCTrustPolicy.cs", "EV/DCCVerification.cs" ];

        static String[] Below(String[] paths, String directory)
            => [ .. paths.Where(path => path.StartsWith(Core+directory, StringComparison.Ordinal)).Select(path => path[Core.Length..]) ];

        // Neither the container with a proof nor the plain document can refer to a certificate.
        foreach (var fixture in new[] { "POISession/"+Record, "OCMF/OCMF-Testdata-01.ocmf" })
        {
            var paths = Paths(await V7(Input(fixture)), 0);
            Assert.That(Below(paths, "Formats/OCMF/"),  Is.EqualTo(ocmf), fixture);
            Assert.That(Below(paths, "EV/DCC"),         Is.Empty,         fixture);
        }

        var certified = Paths(await V7(new[] { "session.json", "station-meter-dcc.xml", "ev-inlet-meter-dcc.xml" }.
                                           Select(file => Input("DCC/dc-overbilling-60kwh/"+file)).ToArray()), 0);
        Assert.That(Below(certified, "EV/DCC"),         Is.EqualTo(certificates));

        // Another format names none of the OCMF files.
        var other = Paths(await V7(Input("chargeIT/chargeIT-Testdata-02.chargy")), 0);
        Assert.That(Below(other, "Formats/OCMF/"),      Is.Empty);

    }

    [Test]
    public async Task ChangedInventories_AreRefused()
    {
        var report = (await V7(Input())).ToJSON();
        void Refused(Action<JObject> change, Boolean seal)
        {
            var json       = (JObject) report.DeepClone();
            var components = (JObject) json["software"]!["components"]!;
            change(components);
            if (seal)
            {
                components.Remove("sha256");
                components["sha256"] = Sha(components);
            }
            Assert.Throws<InvalidDataException>(() => Report.Read(AuditEncoding.Json(json)));
        }
        Refused(c => c["packageLockSha256"] = new String('0', 64),                         seal: false);
        Refused(c => c["bySession"] = new JArray(),                                        seal: true);
        Refused(c => ((JArray) c["bySession"]![0]!).Clear(),                               seal: true);
        Refused(c => c["bySession"]![0]![0]!.Remove(),                                     seal: true);
        Refused(c => c["modules"]![0]!.Remove(),                                           seal: true);
        Refused(c => c["dependencies"] = new JArray(),                                     seal: true);
        // The schema knows the paths and packages of each implementation.
        Refused(c => { c["modules"]![0]!["path"] = "src/OCMF.ts"; },                       seal: true);
        Refused(c => { c["dependencies"]![0]!["purl"] = "pkg:npm/decimal.js@10.6.0"; },    seal: true);
        Assert.DoesNotThrow(() => Report.Read(AuditEncoding.Json(report)));
    }

    /// <summary>ChargyCore.TS "accepts Rust sources and crates only from ChargyCore.RS in v7".</summary>
    [Test]
    public async Task RustSourcesAndCrates_AreAcceptedOnlyFromChargyCoreRS()
    {

        // Written by ChargyCore.RS 0.1.0 from the same bytes.
        var bytes    = ReadBinaryFixture("VerificationReport/chargycore-rs-v7.json");
        var report   = Report.Read(bytes);
        var json     = report.ToJSON();
        var software = json["software"]!;
        Assert.That((String?) software["name"],                             Is.EqualTo("ChargyCore.RS"));
        Assert.That((String?) software["version"],                          Is.EqualTo("0.1.0"));
        Assert.That(report.Serialize(),                                     Is.EqualTo(bytes));
        Assert.That(Report.FromMcbor(report.ToMcbor()).Serialize(),         Is.EqualTo(bytes));
        Assert.That(VerificationInventory.Build.Describes(report),          Is.False);

        // Apart from the software, this port computes the same report.
        var live = (await V7(new FileInfo("record.chargy", ReadBinaryFixture("POISession/"+Record)))).ToJSON();
        live["software"] = software.DeepClone();
        Assert.That(Encoding.UTF8.GetString(AuditEncoding.Json(live)),      Is.EqualTo(Encoding.UTF8.GetString(bytes)));

        Byte[] Write(String name, String path, String purl, String integrity)
        {
            var inventory = new JObject {
                ["sourceTreeSha256"]  = software["components"]!["sourceTreeSha256"],
                ["packageLockSha256"] = software["components"]!["packageLockSha256"],
                ["dependencies"]      = new JArray(new JObject { ["purl"] = purl, ["integrity"] = integrity }),
                ["modules"]           = new JArray(new JObject { ["path"] = path, ["sha256"] = Sha(Encoding.UTF8.GetBytes(path)) }),
                ["bySession"]         = new JArray { new JArray(path) }
            };
            inventory["sha256"] = Sha(inventory);
            var changed = (JObject) json.DeepClone();
            changed["software"] = new JObject { ["name"] = name, ["version"] = "0.1.0", ["components"] = inventory };
            return AuditEncoding.Json(changed);
        }

        const String rust     = "ChargyCore.RS";
        const String source   = "src/formats/ocmf/mod.rs";
        const String crate    = "pkg:cargo/p256@0.13.2";
        var          checksum = "sha256-" + new String('A', 43) + "=";
        var          commit   = "git-"    + new String('0', 40);
        var          sha512   = "sha512-" + new String('A', 86) + "==";

        foreach (var integrity in new[] { checksum, commit })
            Assert.DoesNotThrow(() => Report.Read(Write(rust, source, crate, integrity)), integrity);

        foreach (var (name, path, purl, integrity) in new[] {
            (Report.ChargyCoreTSName, source,                              crate,                           checksum),
            (Report.SoftwareName,     source,                              crate,                           checksum),
            (rust,                    "src/OCMF.ts",                       crate,                           checksum),
            (rust,                    "ChargyCore.NET/ChargyCore/OCMF.cs", crate,                           checksum),
            (rust,                    source,                              "pkg:npm/cbor@1.0.0",            checksum),
            (rust,                    source,                              "pkg:nuget/BouncyCastle@1.0.0",  checksum),
            (rust,                    source,                              crate,                           sha512),
            (rust,                    source,                              crate,                           commit[..^1]),
            (rust,                    "mod.rs",                            crate,                           checksum),
            (rust,                    "/src/mod.rs",                       crate,                           checksum),
            (rust,                    "src/../mod.rs",                     crate,                           checksum),
            (rust,                    "src//mod.rs",                       crate,                           checksum),
            (rust,                    "src/.rs",                           crate,                           checksum),
            (rust,                    "src/mod.rs\n",                      crate,                           checksum)
        })
            Assert.Throws<InvalidDataException>(() => Report.Read(Write(name, path, purl, integrity)), $"{name} {path} {purl} {integrity}");

    }

    /// <summary>ChargyCore.TS "accepts C# sources and NuGet packages only from ChargyCore.NET in v7".</summary>
    [Test]
    public async Task CSharpSourcesAndNuGetPackages_AreAcceptedOnlyFromChargyCoreNET()
    {

        var json = (await V7(Input())).ToJSON();

        Byte[] Write(String name, String path, String purl)
        {
            var inventory = new JObject {
                ["sourceTreeSha256"]  = json["software"]!["components"]!["sourceTreeSha256"],
                ["packageLockSha256"] = json["software"]!["components"]!["packageLockSha256"],
                ["dependencies"]      = new JArray(new JObject { ["purl"] = purl, ["integrity"] = "sha512-" + new String('A', 86) + "==" }),
                ["modules"]           = new JArray(new JObject { ["path"] = path, ["sha256"] = Sha(Encoding.UTF8.GetBytes(path)) }),
                ["bySession"]         = new JArray { new JArray(path) }
            };
            inventory["sha256"] = Sha(inventory);
            var changed = (JObject) json.DeepClone();
            changed["software"] = new JObject { ["name"] = name, ["version"] = "0.1.0", ["components"] = inventory };
            return AuditEncoding.Json(changed);
        }

        const String net    = "ChargyCore.NET";
        const String source = "ChargyCore.NET/ChargyCore/Audit/VerificationReport.cs";
        const String nuget  = "pkg:nuget/Newtonsoft.Json@13.0.4";

        foreach (var path in new[] { source, "COSE.NET/COSE/COSESign1.cs", "ChargyCore.NET/ChargyCore/Formats/OCMF/OCMF.Types.cs" })
            Assert.DoesNotThrow(() => Report.Read(Write(net, path, nuget)), path);
        Assert.DoesNotThrow(() => Report.Read(Write(Report.ChargyCoreTSName, "src/OCMF.ts", "pkg:npm/decimal.js@10.6.0")));

        foreach (var (name, path, purl) in new[] {
            (Report.ChargyCoreTSName, source,        nuget),
            (Report.ChargyCoreTSName, source,        "pkg:npm/decimal.js@10.6.0"),
            (Report.ChargyCoreTSName, "src/OCMF.ts", nuget),
            (net,                     "src/OCMF.ts", "pkg:npm/decimal.js@10.6.0"),
            (net,                     "src/OCMF.ts", nuget),
            (net,                     source,        "pkg:npm/decimal.js@10.6.0"),
            (net,                     source,        "pkg:nuget/Newtonsoft.Json"),
            (net,                     source,        "pkg:nuget/a/b@1.0.0"),
            (net,                     source,        "pkg:nuget/Newtonsoft.Json@1.0.0?x=y") })
            Assert.Throws<InvalidDataException>(() => Report.Read(Write(name, path, purl)), $"{name} {path} {purl}");

        foreach (var path in new[] { "Report.cs", "/a/Report.cs", "../a/Report.cs", "a/../Report.cs", "a//Report.cs", "a\\Report.cs", "C:/a/Report.cs", "a/.cs", "a/Report.csproj", "a/Report.cs\n" })
            Assert.Throws<InvalidDataException>(() => Report.Read(Write(net, path, nuget)), path);

    }

    #endregion

    #region Billing data and trust

    [Test]
    public async Task OuterCosts_AreBoundWithoutBeingPromotedToSignedReadings()
    {

        var readings = ReadTextFixture("ALFEN/signed-negative-scale.alfen").Trim().Split('\n').Select(line => line.TrimEnd('\r'));
        FileInfo Price(Int32 total) => new("session.chargy", Encoding.UTF8.GetBytes(new JObject {
            ["placeInfo"] = new JObject {
                ["evseId"] = "DE*BDO*74778874*1", ["geoLocation"] = new JObject { ["lat"] = 48, ["lon"] = 10 },
                ["address"] = new JObject { ["street"] = "Test", ["zipCode"] = "12345", ["town"] = "Test" }
            },
            ["signedMeterValues"] = new JArray(readings.Select(payload => new JObject { ["@context"] = "ALFEN", ["payload"] = payload })),
            ["chargingTariffs"]   = new JArray(new JObject { ["@id"] = "T1" }),
            ["chargingPeriods"]   = new JArray(new JObject { ["tariffId"] = "T1" }),
            ["totalCosts"]        = new JObject { ["currency"] = "EUR", ["total"] = total },
            ["costEvidence"]      = new JObject { ["verification"] = "valid" }
        }.ToString()));

        var files  = new[] { Price(1), Price(900) };
        var report = await V7(files);
        var json   = report.ToJSON();
        var (first, second) = (json["sessions"]![0]!, json["sessions"]![1]!);
        Assert.That((String?) first["dimensions"]!["signature"], Is.EqualTo("valid"));
        Assert.That(JToken.DeepEquals(first["dimensions"], second["dimensions"]));
        Assert.That(first["costEvidence"]!.Select(item => (String?) item["field"]), Is.EqualTo(new[] { "chargingTariffs", "chargingPeriods", "totalCosts" }));
        var costs = first["costEvidence"]![2]!;
        Assert.That((String?) costs["source"],         Is.EqualTo("alfen-container"));
        Assert.That((String?) costs["meterSignature"], Is.EqualTo("not-covered"));
        Assert.That((String?) costs["verification"],   Is.EqualTo("not-evaluated"));
        Assert.That((String?) costs["sourceSha256"],   Is.EqualTo((String?) json["inputs"]![0]!["sha256"]));
        Assert.That((String?) costs["valueSha256"],    Is.Not.EqualTo((String?) second["costEvidence"]![2]!["valueSha256"]));
        var log = ChargyLib.ParseJSON(Encoding.UTF8.GetString(VerificationDecisionLog.Create(report)));
        Assert.That(log["decisions"]!.Count(decision => (String?) decision["ruleId"] == "Billing.Evidence"), Is.EqualTo(6));
        Assert.Throws<InvalidDataException>(() => Report.Read(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(report.Serialize()).
            Replace("\"meterSignature\":\"not-covered\"", "\"meterSignature\":\"not-evaluated\"", StringComparison.Ordinal))));
        Assert.That(((JObject) (await Report.Create(files, ValidationRules.Default)).ToJSON()["sessions"]![0]!).ContainsKey("costEvidence"), Is.False);

    }

    // The digests ChargyCore.TS 488b072 states for the same files.
    [TestCase("001/001-01.ocmf", "573107047b4c8b742625938b5c8d1375e060f3c1282a4f4fb7843ba605f1a1e0")]
    [TestCase("001/001-02.ocmf", "1e494345fa12e01e735152ea967d4a45ae26dbece4abd761047719c915da59a2")]
    [TestCase("002/002-01.ocmf", "e961e4d65acaeb0a2df0a4ba7665f1a6988694e7f063b1bc420787bf2f658bac")]
    [TestCase("003/003-01.ocmf", "fddd39db73141c91db8a65d31ce16192f0f758f0f62db88360a512d68f2858b5")]
    public async Task ATariffDerivedFromAnOCMFTariffText_HasTheDigestOfUpstream(String fixture, String digest)
    {
        var session = (await V7(Input("OCMF/BET_TariffTextExtension/"+fixture))).ToJSON()["sessions"]![0]!;
        Assert.That(session["costEvidence"]!.Select(item => ((String?) item["field"], (String?) item["valueSha256"])),
                    Is.EqualTo(new[] { ((String?) "chargingTariffs", (String?) digest) }));
    }

    [Test]
    public async Task EvidenceWithoutAHistoricalProof_LeavesTheKeyMissing()
    {
        // This record only carries the current proof of its charging station.
        var record = JSON("POISession/"+Record);
        FileInfo File() => new(Record, AuditEncoding.Json(record));
        async Task<JToken> Dimensions() => (await Report.Create([File()], ValidationRules.Default, trust: WWCP(), reportVersion: 7)).ToJSON()["sessions"]![0]!["dimensions"]!;

        var missing = await Dimensions();
        Assert.That(missing["proofChecks"], Is.Empty);
        Assert.That((String?) missing["keyTrust"], Is.EqualTo("missing"));

        // Evidence for another charging station is still reported.
        record["poiEvidence"]!["EVSEId"] = "DE*GEF*E1*2";
        var other = await Dimensions();
        Assert.That(other["proofChecks"]!.Count(), Is.EqualTo(1));
        Assert.That((String?) other["keyTrust"], Is.Not.EqualTo("missing").And.Not.EqualTo("verified"));
    }

    [TestCase(1)]
    [TestCase(7)]
    public async Task AFileOfNoFormat_IsUnsupported(Int32 version)
    {
        async Task<String?> Status(FileInfo file)
            => (String?) (await Report.Create([file], ValidationRules.Default, reportVersion: version == 7 ? 7 : null)).ToJSON()["importStatus"];

        Assert.That(await Status(Input("POISession/README.md")), Is.EqualTo("unsupported"));
        Assert.That(await Status(Input("time/request.json")), Is.EqualTo("unsupported"));
        // A format that claims the file and finds it invalid is something else.
        Assert.That(await Status(new FileInfo("invalid.json", Encoding.UTF8.GetBytes("""{"@context":"https://open.charging.cloud/contexts/CTR+json"}"""))), Is.EqualTo("InvalidSessionFormat"));
        // The embedded reader finds the record within the invoice.
        Assert.That(await Status(Input("SAFE/SAFE-Testdata-02_withXMLNamespace.pdf")), Is.EqualTo("record"));
    }

    [Test]
    public async Task MeterBindings_AreIdentified()
    {
        var trust  = MeterTrustPolicy.FromJSON(JSON("VerificationReport/historical.key-policy.json"));
        var report = await Report.Create([ Input() ], ValidationRules.Default, trust: trust, reportVersion: 7);
        var policy = report.ToJSON()["policy"]!["trust"]!;
        Assert.That((String?) policy["anchors"]![0]!["kind"],   Is.EqualTo("meter-key"));
        Assert.That((String?) policy["anchors"]![0]!["sha256"], Is.EqualTo(Sha(trust.Policy()["bindings"]![0]!["key"]!)));
        Assert.That((String?) policy["association"],            Is.EqualTo("historical-attestation"));
        Assert.That(Paths(report, 0), Is.SupersetOf(new[] { VerifierSource.MeterTrust, VerifierSource.MeterKeys }));
        Assert.That(await report.Reproduce([ Input() ], ValidationRules.Default, trust: trust));
        var later = JSON("VerificationReport/historical.key-policy.json");
        later["evaluatedAt"] = (Int64) later["evaluatedAt"]! + 1;
        Assert.That(await report.Reproduce([ Input() ], ValidationRules.Default, trust: MeterTrustPolicy.FromJSON(later)), Is.False);
    }

    [Test]
    public async Task PinnedKeys_AreIdentifiedInTheOrderOfUpstream()
    {
        var wire   = JSON("VerificationReport/v7-dcc.json");
        var files  = wire["inputs"] is { } inputs
                         ? inputs.Select(file => new FileInfo((String) file["name"]!, Convert.FromHexString((String) file["hex"]!))).ToArray()
                         : [ .. new[] { "session.json", "station-meter-dcc.xml", "ev-inlet-meter-dcc.xml" }.Select(file => Input("DCC/dc-overbilling-60kwh/"+file)) ];
        var report = await Report.CreateCalibrated(files, (JObject) wire["options"]!);
        var json   = report.ToJSON();
        var frozen = ChargyLib.ParseJSON((String) wire["reportJson"]!);
        Assert.That(report.Version, Is.EqualTo(7));
        Assert.That(report.IsFresh);
        Assert.That(VerificationInventory.Build.Describes(report));
        Assert.That(JToken.DeepEquals(json["policy"]!["trust"], frozen["policy"]!["trust"]));
        json["software"] = frozen["software"]!.DeepClone();
        Assert.That(Encoding.UTF8.GetString(AuditEncoding.Json(json)), Is.EqualTo((String?) wire["reportJson"]));
    }

    [Test]
    public async Task WhatAV7ReportCannotState_IsRefused()
    {
        await Assert.ThrowsAsync<NotSupportedException>(() => Report.Create([ Input() ], ValidationRules.Default, reportVersion: 8));
        await Assert.ThrowsAsync<NotSupportedException>(() => Report.Create([ Input() ], ValidationRules.Default, reportVersion: 6));
        await Assert.ThrowsAsync<NotSupportedException>(() => VerificationEvidencePackage.Create([ Input() ], new EvidencePackageOptions { ReportVersion = 1 }));
        await Assert.ThrowsAsync<NotSupportedException>(() => Report.Create([ Input() ], ValidationRules.Default, dccTrust: DCCTrustPolicy.Disabled, reportVersion: 7));
        // Pins this port only knows as a digest: nobody could restore the verifier from the report's configuration.
        var opaque = new MeterTrustPolicy(MeterKeyAssociation.HistoricalAttestation, At,
                                          Verifier: new PublicationPolicy("anchor", [ "identity" ], "root", "checkpoint", 0, []));
        await Assert.ThrowsAsync<NotSupportedException>(() => Report.Create([ Input() ], ValidationRules.Default, trust: opaque, reportVersion: 7));
    }

    #endregion

    #region Encodings, replay and evidence packages

    [Test]
    public async Task AV7Report_IsEncodedSignedAndReproduced()
    {
        var report = await V7(Input());
        var log    = VerificationDecisionLog.Create(report);
        Assert.That(report.Version, Is.EqualTo(7));
        Assert.That((String?) ChargyLib.ParseJSON(Encoding.UTF8.GetString(log))["@context"], Does.EndWith("/verificationDecisionLog/v3"));
        Assert.That(VerificationDecisionLog.Verify(report, log));
        Assert.That(Report.FromMcbor(report.ToMcbor()).Serialize(), Is.EqualTo(report.Serialize()));
        using var key = ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP384);
        Assert.That(EvidenceCose.VerifyReport(report, EvidenceCose.SignReport(report, key), EvidenceCose.PublicKey(key)));
        Assert.That(await report.Reproduce([ Input() ], ValidationRules.Default));
        Assert.That((await V7(Input())).Serialize(), Is.EqualTo(report.Serialize()));
        // Asking for v7 now does not change how an earlier report is replayed.
        var legacy = await Report.Create([ Input() ], ValidationRules.Default);
        Assert.That(legacy.Version, Is.EqualTo(1));
        Assert.That(await legacy.Reproduce([ Input() ], ValidationRules.Default));
    }

    [Test]
    public async Task APackage_BindsThePolicyAndIsReplayedWithItsApprovedDigest()
    {

        using var key = ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP384);
        var file    = Input("POISession/historical-session.chargy");
        var options = new EvidencePackageOptions { CreatedAt = At, MeterTrust = WWCP(), ReportVersion = 7, ManifestKey = key, ReportKey = key };
        var archive = await VerificationEvidencePackage.Create([ file ], options);
        var trust   = new EvidencePackageTrust(EvidenceCose.PublicKey(key), EvidenceCose.PublicKey(key));
        var opened  = VerificationEvidencePackage.Open(archive, trust);
        var report  = opened.Report.ToJSON();
        var pin     = Sha(Encoding.UTF8.GetBytes(opened.PolicyJSON));

        Assert.That(opened.Report.Version, Is.EqualTo(7));
        Assert.That((String?) report["sessions"]![0]!["dimensions"]!["keyTrust"], Is.EqualTo("verified"));
        Assert.That((String?) report["policy"]!["trust"]!["configurationSha256"], Is.EqualTo(pin));
        Assert.That(report["policy"]!["trust"]!["anchors"]!.Select(anchor => (String?) anchor["kind"]).Distinct(), Is.EqualTo(new[] { "wwcp-root", "wwcp-identity" }));
        Assert.That(Paths(opened.Report, 0), Does.Contain(VerifierSource.PublishedMeterEvidence).And.Contain(VerifierSource.TrustAnchor));
        // The anchor itself is a matter of the policy, not of the report.
        var anchor = (String) JSON("VerificationReport/poi-trust.json")["trustAnchor"]!;
        Assert.That(report.ToString(),  Does.Not.Contain(anchor));
        Assert.That(opened.PolicyJSON,  Does.Contain(anchor));
        // The manifest names the implementation and leaves its inventory to the report.
        Assert.That(((JObject) opened.Manifest["software"]!).Properties().Select(property => property.Name), Is.EquivalentTo(new[] { "name", "version" }));

        var approved = await VerificationEvidencePackage.Reproduce(archive, trust, new EvidenceReplayOptions { ApprovedPolicySha256 = pin });
        Assert.That(approved.Reproduced);
        Assert.That(approved.ActualReport.Serialize(), Is.EqualTo(opened.Report.Serialize()));
        var local = await VerificationEvidencePackage.Reproduce(archive, trust, new EvidenceReplayOptions { MeterTrust = WWCP() });
        Assert.That(local.Reproduced);
        var without = await VerificationEvidencePackage.Reproduce(archive, trust);
        Assert.That(without.PolicyMatches || without.FindingsMatch, Is.False);
        await Assert.ThrowsAsync<InvalidDataException>(() => VerificationEvidencePackage.Reproduce(archive, trust,
            new EvidenceReplayOptions { ApprovedPolicySha256 = new String('0', 64) }));
        var replay = await VerificationEvidencePackage.Replay(archive, new EvidenceTrust(EvidenceCose.PublicKey(key), EvidenceCose.PublicKey(key), pin), WWCP());
        Assert.That(replay.Accepted, replay.Failure+" "+replay.Detail);

    }

    /// <summary>Everything in the package is consistent except for the one digest that joins the report to its policy.</summary>
    [Test]
    public async Task APackageWithAnotherPolicy_IsRefused()
    {
        var archive = await VerificationEvidencePackage.Create([ Input() ], new EvidencePackageOptions { ReportVersion = 7 });
        var entries = EvidenceArchive.Read(archive).ToDictionary(entry => entry.Key, entry => entry.Value);
        const String path = "policies/verification.json";
        var policy  = ChargyLib.ParseJSON(Encoding.UTF8.GetString(entries[path]));
        policy["validationRules"]!["chargingSession"]!["totalEnergy"]!["level"] = "high";
        entries[path] = AuditEncoding.Json(policy);
        var manifest = ChargyLib.ParseJSON(Encoding.UTF8.GetString(entries["manifest.json"]));
        manifest["policySha256"] = Sha(entries[path]);
        var artifact = manifest["artifacts"]!.Single(item => (String?) item["path"] == path);
        artifact["length"] = entries[path].Length;
        artifact["sha384"] = Convert.ToHexStringLower(SHA384.HashData(entries[path]));
        entries["manifest.json"]  = AuditEncoding.Json(manifest);
        entries["manifest.mcbor"] = AuditEncoding.Mcbor(manifest);
        var trust = new EvidencePackageTrust(AllowUnsigned: true);
        Assert.DoesNotThrow(() => VerificationEvidencePackage.Open(archive, trust));
        Assert.That(Assert.Throws<InvalidDataException>(() => VerificationEvidencePackage.Open(EvidenceArchive.Write(entries), trust))!.Message,
                    Does.Contain("trust configuration"));
    }

    #endregion

}
