using System.Text;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using cloud.charging.open.chargy.Audit;
using static cloud.charging.open.chargy.tests.LongTerm.LongTermTestKeys;
using Report = cloud.charging.open.chargy.Audit.VerificationReport;

namespace cloud.charging.open.chargy.tests.LongTerm;

/// <summary>ChargyCore.TS tests/ApplicationIdentity.tests.ts (0.24.1).</summary>
[TestFixture]
public class ApplicationIdentityTests
{
    private const String Core = Report.SoftwareName;
    private static readonly Byte[] Bundle = Encoding.UTF8.GetBytes("console.log('chargy');");
    private static FileInfo File => Fixture("POISession/historical-session.chargy");
    private static readonly TestKey ManifestKey = Key(7);
    private static readonly EvidencePackageTrust Trust = new(ManifestKey.PublicBytes);
    private static readonly EvidencePackageTrust Unsigned = new(AllowUnsigned: true);
    private static readonly DateTimeOffset CreatedAt = DateTimeOffset.FromUnixTimeMilliseconds(Year(2026));

    private static JObject Application() => new() {
        ["application"] = new JObject { ["name"] = "ChargyWebApp", ["version"] = "1.6.0", ["commit"] = "1dd335cafde5f4906638214338f1a478782b4b21" },
        ["components"] = new JArray(new JObject { ["name"] = "@open-charging-cloud/wwcp-poi", ["version"] = "0.8.0" },
                                    new JObject { ["name"] = "@open-charging-cloud/chargy-gui", ["version"] = "0.8.1" }),
        ["artifacts"] = new JArray(ApplicationIdentity.ArtifactOf("index.html", [1]), ApplicationIdentity.ArtifactOf("chargyWebApp-bundle.js", Bundle)),
        ["runtime"] = new JObject { ["kind"] = "browser" },
        ["origin"] = "https://chargy.charging.cloud"
    };

    private static Task<Byte[]> Create(JObject? application, Boolean signed = false, IEnumerable<FileInfo>? files = null)
        => VerificationEvidencePackage.Create(files ?? [File], new EvidencePackageOptions {
            CreatedAt = CreatedAt, Application = application, ManifestKey = signed ? ManifestKey.ECDsa : null });

    private static String Hex(HashAlgorithm algorithm, Byte[] data) => Convert.ToHexStringLower(algorithm.ComputeHash(data));

    private static Byte[] Rewrite(Byte[] bytes, Func<JObject, JObject> manifest, String? path = null, Byte[]? replacement = null)
    {
        var entries = EvidenceArchive.Read(bytes);
        var rewritten = (JObject)VerificationEvidencePackage.Open(bytes, Unsigned).Manifest.DeepClone();
        if (path is not null)
        {
            entries[path] = replacement!;
            foreach (var artifact in ((JArray)rewritten["artifacts"]!).Where(a => (String?)a["path"] == path))
            {
                artifact["length"] = replacement!.Length;
                artifact["sha384"] = Convert.ToHexStringLower(SHA384.HashData(replacement));
            }
        }
        rewritten = manifest(rewritten);
        entries["manifest.json"] = AuditEncoding.Json(rewritten);
        entries["manifest.mcbor"] = AuditEncoding.Mcbor(rewritten);
        return EvidenceArchive.Write(entries);
    }

    [Test]
    public async Task RecordsTheIdentityInManifestV2AndReplaysUnchanged()
    {
        var bytes = await Create(Application(), signed: true);
        var opened = VerificationEvidencePackage.Open(bytes, Trust);
        Assert.That((String?)opened.Manifest["@context"], Is.EqualTo(VerificationEvidencePackage.ContextV2));
        Assert.That((String?)opened.Manifest["artifacts"]!.Last!["role"], Is.EqualTo("applicationIdentity"));
        Assert.That((String?)opened.Manifest["artifacts"]!.Last!["path"], Is.EqualTo("software/application.json"));
        var identity = opened.Application!;
        Assert.That(identity, Is.Not.Null);
        Assert.That((String?)identity["@context"], Is.EqualTo(ApplicationIdentity.Context));
        Assert.That(identity["components"]!.Select(c => (String)c["name"]!),
                    Is.EqualTo(new[] { "@open-charging-cloud/chargy-gui", "@open-charging-cloud/wwcp-poi", Core }));
        // Sorted ordinally, so ChargyCore.NET comes after the scoped npm names, where upstream's chargy-core comes first.
        Assert.That((String?)identity["components"]![2]!["version"], Is.EqualTo(Report.SoftwareVersion));
        Assert.That((String?)identity["components"]![2]!["version"], Is.EqualTo((String?)opened.Report.ToJSON()["software"]!["version"]));
        Assert.That(identity["artifacts"]!.Select(a => (String)a["path"]!), Is.EqualTo(new[] { "chargyWebApp-bundle.js", "index.html" }));
        Assert.That(JToken.DeepEquals(identity["artifacts"]![0], new JObject {
            ["path"] = "chargyWebApp-bundle.js", ["bytes"] = Bundle.Length,
            ["sha256"] = Hex(SHA256.Create(), Bundle), ["sha512"] = Hex(SHA512.Create(), Bundle) }), Is.True);
        Assert.That(JToken.DeepEquals(identity["runtime"], new JObject { ["kind"] = "browser", ["description"] = null }), Is.True);
        var replay = await VerificationEvidencePackage.Reproduce(bytes, Trust);
        Assert.That(replay.Reproduced, Is.True);
        Assert.That(replay.Differences, Is.Empty);
        // .NET ECDSA signatures are randomized, unlike ChargyCore.TS's RFC 6979 ones: compare the unsigned packages.
        Assert.That(await Create(identity, files: opened.Files), Is.EqualTo(await Create(Application())));
    }

    [Test]
    public async Task KeepsPackagesWithoutAnIdentityAtManifestV1()
    {
        var bytes = await Create(null);
        var opened = VerificationEvidencePackage.Open(bytes, Unsigned);
        Assert.That((String?)opened.Manifest["@context"], Is.EqualTo(VerificationEvidencePackage.Context));
        Assert.That(opened.Application, Is.Null);
        Assert.That(EvidenceArchive.Read(bytes).ContainsKey("software/application.json"), Is.False);
    }

    [Test]
    public async Task RejectsAnUnknownManifestVersionAndAVersionThatDoesNotMatchTheArtifacts()
    {
        static Byte[] WithContext(Byte[] bytes, String context) => Rewrite(bytes, m => { m["@context"] = context; return m; });
        var plain = await Create(null);
        var identified = await Create(Application());
        Assert.That(VerificationEvidencePackage.Open(WithContext(plain, VerificationEvidencePackage.Context), Unsigned).Application, Is.Null);
        Assert.That(VerificationEvidencePackage.Open(WithContext(identified, VerificationEvidencePackage.ContextV2), Unsigned).Application, Is.Not.Null);
        var v3 = VerificationEvidencePackage.ContextV2[..^1] + "3";
        foreach (var (bytes, context) in new[] { (plain, v3), (identified, v3), (plain, VerificationEvidencePackage.ContextV2),
                                                 (identified, VerificationEvidencePackage.Context) })
            Assert.That(() => VerificationEvidencePackage.Open(WithContext(bytes, context), Unsigned), Throws.Exception, context);
    }

    [Test]
    public async Task RejectsAChangedRemovedOrAddedIdentity()
    {
        var bytes = await Create(Application(), signed: true);
        var changed = EvidenceArchive.Read(bytes);
        changed["software/application.json"] = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(changed["software/application.json"]).Replace("1.6.0", "1.6.1"));
        Assert.That(() => VerificationEvidencePackage.Open(EvidenceArchive.Write(changed), Trust), Throws.Exception);
        var removed = EvidenceArchive.Read(bytes);
        removed.Remove("software/application.json");
        Assert.That(() => VerificationEvidencePackage.Open(EvidenceArchive.Write(removed), Trust), Throws.Exception);
        var added = EvidenceArchive.Read(await Create(null));
        added["software/application.json"] = EvidenceArchive.Read(bytes)["software/application.json"];
        Assert.That(() => VerificationEvidencePackage.Open(EvidenceArchive.Write(added), Unsigned), Throws.Exception.Message.Contains("inconsistent"));
    }

    [Test]
    public async Task ChecksFormatAndCanonicalFormEvenInAConsistentlyRewrittenUnsignedPackage()
    {
        var bytes = await Create(Application());
        var identity = VerificationEvidencePackage.Open(bytes, Unsigned).Application!;
        Byte[] With(Byte[] replacement) => Rewrite(bytes, m => m, "software/application.json", replacement);
        var valid = ApplicationIdentity.Serialize(identity);
        Assert.That(JToken.DeepEquals(VerificationEvidencePackage.Open(With(valid), Unsigned).Application, identity), Is.True);
        JObject Variant(Action<JObject> change) { var copy = (JObject)identity.DeepClone(); change(copy); return copy; }
        var variants = new[] {
            Variant(i => i["components"] = new JArray(new JObject { ["name"] = Core, ["version"] = "0.0.1" })),
            Variant(i => i["components"] = new JArray(i["components"]!.Reverse())),
            Variant(i => i["artifacts"] = new JArray(i["artifacts"]!.Reverse())),
            Variant(i => { i["artifacts"] = new JArray(i["artifacts"]![0]!.DeepClone()); i["artifacts"]![0]!["sha256"] = String.Concat(Enumerable.Repeat("AB", 32)); }),
            Variant(i => i["artifacts"]![0]!["path"] = "../bundle.js"),
            Variant(i => i["@context"] = "https://example.org/other"),
            Variant(i => i["runtime"] = new JObject { ["kind"] = "browser" }),
            Variant(i => i["extra"] = true)
        };
        foreach (var variant in variants)
            Assert.That(() => VerificationEvidencePackage.Open(With(AuditEncoding.Json(variant)), Unsigned),
                        Throws.Exception.Message.Contains("application identity"), variant.ToString());
        var pretty = Encoding.UTF8.GetBytes(identity.ToString(Newtonsoft.Json.Formatting.Indented));
        Assert.That(() => VerificationEvidencePackage.Open(With(pretty), Unsigned), Throws.Exception.Message.Contains("canonical"));
        var duplicate = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(valid).Replace("{\"@context\"", "{\"origin\":null,\"@context\""));
        Assert.That(() => VerificationEvidencePackage.Open(With(duplicate), Unsigned), Throws.Exception);
    }

    [Test]
    public async Task ValidatesCallerInputAndNeverReplacesAClaimedCoreVersion()
    {
        JObject With(Action<JObject> change) { var copy = Application(); change(copy); return copy; }
        static JObject App(String name, String version, String? commit = null)
            => commit is null ? new() { ["name"] = name, ["version"] = version } : new() { ["name"] = name, ["version"] = version, ["commit"] = commit };
        static JObject Artifact(JToken bytes) => new() { ["path"] = "a.js", ["bytes"] = bytes, ["sha256"] = new String('0', 64), ["sha512"] = new String('0', 128) };
        var invalid = new[] {
            With(a => a["components"] = new JArray(new JObject { ["name"] = Core, ["version"] = "0.0.1" })),
            With(a => a["components"] = new JArray(new JObject { ["name"] = "a", ["version"] = "1" }, new JObject { ["name"] = "a", ["version"] = "2" })),
            With(a => ((JArray)a["artifacts"]!).Add(ApplicationIdentity.ArtifactOf("index.html", [2]))),
            With(a => a["application"] = App(" ChargyWebApp", "1.6.0")),
            With(a => a["application"] = App("ChargyWebApp", "1.6.0", "1DD335CA")),
            With(a => a["application"] = App("Chargy\u0007", "1.6.0")),
            With(a => a["application"] = App("Chargy\ud800", "1.6.0")),
            With(a => a["runtime"] = new JObject { ["kind"] = "toaster" }),
            With(a => a["artifacts"] = new JArray(Artifact(-1))),
            With(a => a["artifacts"] = new JArray(Artifact(1.5))),
            With(a => a["origin"] = ""),
            With(a => a["signature"] = "trust me")
        };
        foreach (var input in invalid)
            Assert.That(async () => await Create(input), Throws.Exception.Message.Contains("application identity"), input.ToString());
        foreach (var path in new[] { "/abs.js", "C:/x.js", "https://cdn/x.js", "a\\b.js", "a//b.js", "./a.js", "a/../b.js", "" })
            Assert.That(() => ApplicationIdentity.ArtifactOf(path, Bundle), Throws.Exception.Message.Contains("application identity"), path);
        var explicitCore = ApplicationIdentity.Normalize(With(a => a["components"] = new JArray(new JObject {
            ["name"] = Core, ["version"] = Report.SoftwareVersion })), Report.SoftwareVersion);
        Assert.That(explicitCore["components"]!.Count(c => (String?)c["name"] == Core), Is.EqualTo(1));
        Assert.That(() => ApplicationIdentity.Parse(ApplicationIdentity.Serialize(explicitCore), Core, "0.0.1"), Throws.Exception.Message.Contains("claims"));
        Assert.That(() => ApplicationIdentity.Parse([0xff], Core, Report.SoftwareVersion), Throws.Exception.Message.Contains("UTF-8"));
    }

    [Test]
    public async Task CapturesTheCallerIdentitySynchronously()
    {
        var input = Application();
        input["artifacts"] = new JArray(ApplicationIdentity.ArtifactOf("chargyWebApp-bundle.js", Bundle));
        var pending = Create(input);
        ((JArray)input["artifacts"]!).Clear();
        Assert.That(VerificationEvidencePackage.Open(await pending, Unsigned).Application!["artifacts"]!.Count(), Is.EqualTo(1));
    }

    [Test]
    public void AgreesWithItsSchemaOnPathsAndTextsTheDecoderAcceptsOrRejects()
    {
        var core = ApplicationIdentity.Normalize(Application(), Report.SoftwareVersion);
        JObject WithPath(String path)
        {
            var copy = (JObject)core.DeepClone();
            copy["artifacts"] = new JArray(new JObject { ["path"] = path, ["bytes"] = 1, ["sha256"] = new String('0', 64), ["sha512"] = new String('0', 128) });
            return copy;
        }
        JObject WithName(String name) { var copy = (JObject)core.DeepClone(); copy["application"]!["name"] = name; return copy; }
        static Boolean Decodes(JObject value)
        {
            try { ApplicationIdentity.Normalize(value, Report.SoftwareVersion); return true; }
            catch (InvalidDataException) { return false; }
        }
        var cases = new (String Label, JObject Value, Boolean Valid)[] {
            ("path", WithPath("dist/chargy.js"), true), ("path with spaces inside", WithPath("my app/a.js"), true),
            ("name with emoji", WithName("Chargy \U0001F50C"), true), ("name with accents", WithName("Prüfstelle Köln"), true),
            ("trailing slash", WithPath("dist/"), false), ("leading space", WithPath(" a.js"), false),
            ("trailing space", WithPath("a.js "), false), ("empty segment", WithPath("dist//a.js"), false),
            ("absolute path", WithPath("/a.js"), false), ("dot segment", WithPath("dist/../a.js"), false),
            ("lone high surrogate", WithName("a\ud800b"), false), ("lone low surrogate", WithName("a\udc00"), false),
            ("control character", WithName("a\u0007"), false)
        };
        foreach (var (label, value, valid) in cases)
            Assert.That(Decodes(value), Is.EqualTo(valid), label);
        // The decoder counts UTF-16 code units, as ChargyCore.TS does.
        Assert.That(Decodes(WithName(String.Concat(Enumerable.Repeat("\U0001F50C", 200)))), Is.False);
    }

    [Test]
    public void PinsAllDeliveredFilesOfABuildWithOneDigestIndependentOfTheirOrder()
    {
        var index = ApplicationIdentity.ArtifactOf("assets/index.js", Encoding.UTF8.GetBytes("example web bundle"));
        var html = ApplicationIdentity.ArtifactOf("index.html", Encoding.UTF8.GetBytes("<!doctype html>"));
        // The known answer of ChargyCore.TS, computed outside Core from the documented byte form.
        var bytes = Encoding.UTF8.GetBytes("[" + String.Join(",", new[] { index, html }.Select(a =>
            "{\"bytes\":" + (Int64)a["bytes"]! + ",\"path\":\"" + (String)a["path"]! + "\",\"sha256\":\"" + (String)a["sha256"]! +
            "\",\"sha512\":\"" + (String)a["sha512"]! + "\"}")) + "]");
        Assert.That(ApplicationIdentity.BuildDigest([html, index]), Is.EqualTo("SHA-512:" + Hex(SHA512.Create(), bytes)));
        Assert.That(ApplicationIdentity.BuildDigest([index, html]), Is.EqualTo(
            "SHA-512:2f81f9ceac37bfdd68d8b5fb51666559e81e2f3a0ae8a1044f52d9e5fc53ad23" +
            "f9c3c5a22454853110ac41823b4f826fed2bd9b93c9d1b558b70cea559d52e9e"));
        Assert.That(ApplicationIdentity.BuildDigest([index, html], "SHA-256"),
                    Is.EqualTo("SHA-256:5aa3a27a0b022c0c3a3d1cc9e8ad1c70446798be6b9638210fe1cc0e91b5e151"));
        Assert.That(ApplicationIdentity.BuildDigest([index, html], "SHA-384"), Is.EqualTo("SHA-384:" + Hex(SHA384.Create(), bytes)));
        var input = Application();
        input["artifacts"] = new JArray(html, index);
        var identity = ApplicationIdentity.Normalize(input, Report.SoftwareVersion);
        var release = ApplicationIdentity.NormalizeRelease(new JObject {
            ["name"] = identity["application"]!["name"], ["version"] = identity["application"]!["version"],
            ["commit"] = identity["application"]!["commit"], ["artifacts"] = new JArray(index, html) });
        Assert.That(ApplicationIdentity.MatchesRelease(identity, release), Is.True);
        Assert.That(ApplicationIdentity.BuildDigest((JArray)identity["artifacts"]!), Is.EqualTo(ApplicationIdentity.BuildDigest((JArray)release["artifacts"]!)));
        var bigger = (JObject)index.DeepClone();
        bigger["bytes"] = (Int64)index["bytes"]! + 1;
        Assert.That(ApplicationIdentity.BuildDigest([bigger, html]), Is.Not.EqualTo(ApplicationIdentity.BuildDigest([index, html])));
        Assert.That(ApplicationIdentity.BuildDigest([index]), Is.Not.EqualTo(ApplicationIdentity.BuildDigest([index, html])));
        Assert.That(ApplicationIdentity.BuildDigest([]), Is.Null);
        Assert.That(() => ApplicationIdentity.BuildDigest([index, index.DeepClone()]), Throws.Exception.Message.Contains("duplicate"));
        var upper = (JObject)index.DeepClone();
        upper["sha256"] = ((String)index["sha256"]!).ToUpperInvariant();
        Assert.That(() => ApplicationIdentity.BuildDigest([upper]), Throws.Exception.Message.Contains("Invalid application identity"));
        Assert.That(() => ApplicationIdentity.BuildDigest([index], "MD5"), Throws.Exception.Message.Contains("Unsupported build digest algorithm"));
    }

    [TestCase("@open-charging-cloud/chargy-core", "0.24.1")]
    [TestCase("ChargyCore.RS",                    "0.1.0")]
    public async Task AcceptsTheOtherImplementationsAsTheOneThatProducedAReportOrAPackageIdentity(String name, String version)
    {
        // Upstream's "accepts %s as the implementation …", seen from this side.
        Assert.That(Report.Implementations, Is.EqualTo(new[] { "@open-charging-cloud/chargy-core", "ChargyCore.NET", "ChargyCore.RS" }));
        var opened = VerificationEvidencePackage.Open(await Create(Application()), Unsigned);
        Assert.That((String?)opened.Report.ToJSON()["software"]!["name"], Is.EqualTo("ChargyCore.NET"));
        var software = new JObject { ["name"] = name, ["version"] = version };
        JObject WithSoftware(JObject value) { var json = opened.Report.ToJSON(); json["software"] = value; return json; }
        // A report of another implementation names it; the decoder and the report schema accept it, and nothing else.
        Assert.That(JToken.DeepEquals(Report.Read(AuditEncoding.Json(WithSoftware(software))).ToJSON()["software"], software), Is.True);
        Assert.That(() => Report.Read(AuditEncoding.Json(WithSoftware(new JObject { ["name"] = "Other", ["version"] = "1.0.0" }))), Throws.Exception);
        // Its package identity lists the same implementation, with the report's version.
        var identity = opened.Application!;
        var components = identity["components"]!.Where(c => (String?)c["name"] != Core).Append(software)
                                                .OrderBy(c => (String)c["name"]!, StringComparer.Ordinal).ToArray();
        var other = (JObject)identity.DeepClone();
        other["components"] = new JArray(components);
        var bytes = AuditEncoding.Json(other);
        Assert.That(ApplicationIdentity.Parse(bytes, name, version)["components"]!.Any(c => JToken.DeepEquals(c, software)), Is.True);
        Assert.That(() => ApplicationIdentity.Parse(bytes, name, "0.0.1"),
                    Throws.Exception.Message.Contains($"claims {name} {version}"));
        Assert.That(() => ApplicationIdentity.Parse(bytes, Core, Report.SoftwareVersion), Throws.Exception.Message.Contains("canonical"));
        Assert.That(JToken.DeepEquals(ApplicationIdentity.Parse(ApplicationIdentity.Serialize(identity), Core, Report.SoftwareVersion), identity), Is.True);
    }
}
