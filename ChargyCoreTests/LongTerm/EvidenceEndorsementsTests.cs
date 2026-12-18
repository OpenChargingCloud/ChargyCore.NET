using System.Text;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using Org.BouncyCastle.Asn1.X9;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Math;
using org.GraphDefined.Vanaheimr.COSE;
using cloud.charging.open.chargy.Audit;
using static cloud.charging.open.chargy.tests.LongTerm.LongTermTestKeys;
using Report = cloud.charging.open.chargy.Audit.VerificationReport;

namespace cloud.charging.open.chargy.tests.LongTerm;

/// <summary>ChargyCore.TS tests/EvidenceEndorsements.tests.ts (0.25.0).</summary>
[TestFixture]
public class EvidenceEndorsementsTests
{
    private static readonly TestKey Producer = Key(3), Clock = Key(4), Second = Key(5), App = Key(8), Officer = Key(9), Service = Key(10);
    private static readonly MeterTrustPolicy MeterTrust = HistoricalKeyPolicy(out MeterId);
    private static readonly String MeterId;
    private static FileInfo File => Fixture("POISession/historical-session.chargy");
    private static readonly EvidencePackageTrust Trust = new(Producer.PublicBytes);
    private static readonly EvidencePackageTrust Unsigned = new(AllowUnsigned: true);
    private static readonly EvidenceReplayOptions Verification = new() { MeterTrust = MeterTrust };
    private static readonly JObject Implementation = new() { ["name"] = Report.SoftwareName, ["version"] = Report.SoftwareVersion };

    private static readonly LongTermPolicy Policy = new("endorsement-test-policy", 1,
        new[] { "ES384", "SHA-384", "SHA-512", "ECDSA-secp256r1-SHA256" }.Select(a => new AlgorithmHistory(a, Year(2020), null, null)).ToArray(),
        new[] { Producer.Id, Clock.Id, MeterId }.Select(id => new KeyHistory(id, Year(2020), Year(2060), null, Year(2050))).ToArray());

    private static LongTermVerificationOptions LongTerm => new(Producer.PublicBytes, Year(2030), Policy, [Clock.Public]) { MeterTrust = MeterTrust };

    private static JObject Application() => new() {
        ["application"] = new JObject { ["name"] = "ChargyWebApp", ["version"] = "1.6.0" }, ["runtime"] = new JObject { ["kind"] = "browser" } };

    private static readonly EndorserTrust[] Endorsers = [new("application", App.Public), new("officer", Officer.Public)];

    private static Byte[] vep = [], other = [], first = [], chain = [], appEndorsement = [], officerEndorsement = [];
    private static EvidenceReproduction reproduction = null!;

    private static String Sha512(Byte[] bytes) => Convert.ToHexStringLower(SHA512.HashData(bytes));
    private static String Sha256(Byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static Byte[] Stamp(Byte[] bytes, Int32 y)
        => EvidenceTimestamps.Append(bytes, EvidenceTimestamps.SignRequest(EvidenceTimestamps.CreateRequest(bytes), Year(y), Clock.Cose));

    private static Task<Byte[]> Package(Int32 year, Boolean signed, JObject? application = null)
        => VerificationEvidencePackage.Create([File], new EvidencePackageOptions {
            ManifestKey = signed ? Producer.ECDsa : null, MeterTrust = MeterTrust, Application = application,
            CreatedAt = DateTimeOffset.FromUnixTimeMilliseconds(Year(year)) });

    private static Byte[] Sign(JObject claim, TestKey key, String contentType = EvidenceEndorsementFormat.ContentType)
        => EvidenceCose.SignPayload(AuditEncoding.Mcbor(claim), key.Cose, contentType);

    private static Byte[] Flip(Byte[] bytes) => LongTermTestKeys.Flip(bytes);

    private static JObject With(JObject value, Action<JObject> change) { var copy = (JObject)value.DeepClone(); change(copy); return copy; }

    [OneTimeSetUp]
    public async Task Setup()
    {
        vep = await Package(2025, signed: true);
        other = await Package(2026, signed: true);
        reproduction = await VerificationEvidencePackage.Reproduce(vep, Trust, Verification);
        appEndorsement = EvidenceEndorsements.Create(vep, new("application", "replayed") { Reproduction = reproduction, Application = Application() }, App.Cose);
        first = Stamp(EvidenceEndorsements.Append(vep, appEndorsement), 2027);
        officerEndorsement = EvidenceEndorsements.Create(first, new("officer", "acknowledged") {
            Authority = "Eichamt Musterstadt", Reference = "AZ 4711/2026", ClaimedAt = Year(2028) }, Officer.Cose);
        chain = Stamp(EvidenceEndorsements.Append(first, officerEndorsement), 2029);
    }

    [Test]
    public async Task RecordsApplicationAndOfficerEndorsementsInTheChainAndCoversThemByLaterTimestamps()
    {
        Assert.That(EvidenceArchive.Read(chain).Keys.Order(StringComparer.Ordinal), Is.EqualTo(new[] {
            "endorsements/0001.cose", "endorsements/0003.cose", "evidence.vep", "timestamps/0002.cose", "timestamps/0004.cose" }));
        Assert.That(TimeRounds.ExtractOriginalEvidencePackage(chain), Is.EqualTo(vep));
        var result = EvidenceEndorsements.Verify(chain, Endorsers);
        Assert.That(result.PackageSha512, Is.EqualTo(Sha512(vep)));
        var opened = VerificationEvidencePackage.Open(vep, Trust);
        var archivedPolicyDigest = "SHA-256:" + Sha256(Encoding.UTF8.GetBytes(opened.PolicyJSON));
        var (application, officer) = (result.Endorsements[0], result.Endorsements[1]);
        Assert.That((application.Position, application.KeyId, application.Signature, application.Algorithm), Is.EqualTo((0, App.Id, "verified", "ES384")));
        Assert.That(application.CoveringTimestamps, Is.EqualTo(new[] { 0, 1 }));
        Assert.That(application.CoveringTimeRounds, Is.Empty);
        var claim = application.Claim;
        Assert.That((String?)claim["@context"], Is.EqualTo(EvidenceEndorsementFormat.Context));
        Assert.That((String?)claim["packageDigest"], Is.EqualTo("SHA-512:" + Sha512(vep)));
        foreach (var field in new[] { "applicationCheck", "authority", "reference", "claimedAt" })
            Assert.That(claim[field]!.Type, Is.EqualTo(JTokenType.Null), field);
        var replay = (JObject)claim["replay"]!;
        Assert.That(JToken.DeepEquals(new JObject {
            ["reproduced"] = replay["reproduced"], ["reportMatches"] = replay["reportMatches"], ["policyMatches"] = replay["policyMatches"],
            ["findingsMatch"] = replay["findingsMatch"], ["manifestSignature"] = replay["manifestSignature"] },
            new JObject { ["reproduced"] = true, ["reportMatches"] = true, ["policyMatches"] = true, ["findingsMatch"] = true, ["manifestSignature"] = "verified" }), Is.True);
        Assert.That((String?)replay["archivedPolicyDigest"], Is.EqualTo(archivedPolicyDigest));
        Assert.That(JToken.DeepEquals(replay["implementation"], Implementation), Is.True);
        Assert.That(JToken.DeepEquals(replay["application"], ApplicationIdentity.Normalize(Application(), Report.SoftwareVersion)), Is.True);
        Assert.That((String?)replay["originalReportDigest"], Is.EqualTo((String?)replay["actualReportDigest"]));
        // The archived policy digest is the manifest's, not the report's digest of its policy projection.
        Assert.That((String?)replay["archivedPolicyDigest"], Is.EqualTo("SHA-256:" + (String?)opened.Manifest["policySha256"]));
        Assert.That((String?)replay["archivedPolicyDigest"], Is.Not.EqualTo("SHA-256:" + (String?)opened.Report.ToJSON()["policySha256"]));
        Assert.That((officer.Position, officer.KeyId, officer.Signature), Is.EqualTo((2, Officer.Id, "verified")));
        Assert.That(officer.CoveringTimestamps, Is.EqualTo(new[] { 1 }));
        Assert.That(officer.Claim["replay"]!.Type, Is.EqualTo(JTokenType.Null));
        Assert.That(((String?)officer.Claim["authority"], (String?)officer.Claim["reference"], (Int64?)officer.Claim["claimedAt"]),
                    Is.EqualTo(("Eichamt Musterstadt", "AZ 4711/2026", (Int64?)Year(2028))));
        var report = await LongTermVerification.Verify(chain, LongTerm);
        Assert.That(((Boolean)report.ToJSON()["reproduced"]!, report.Preservation, report.FirstProvenAt), Is.EqualTo((true, "preserved", (Int64?)Year(2027))));
        // Each timestamp covers the original and every earlier entry, endorsements included.
        var entries = EvidenceArchive.Read(chain);
        Assert.That(EvidenceTimestamps.CreateRequest(chain).PreviousDigests, Is.EqualTo(
            new[] { "endorsements/0001.cose", "timestamps/0002.cose", "endorsements/0003.cose", "timestamps/0004.cose" }
                .Select(p => Convert.ToHexStringLower(SHA384.HashData(entries[p])))));
        var request = TimeRounds.CreateRequest(chain);
        var rounds = TimeRounds.Append(chain, request, [TimeRounds.Sign(request, Year(2030), 1000, Clock.Cose)]);
        Assert.That(EvidenceEndorsements.Verify(rounds, Endorsers).Endorsements.Select(e => e.CoveringTimeRounds), Is.EqualTo(new[] { new[] { 0 }, new[] { 0 } }));
        Assert.Catch(() => EvidenceEndorsements.Append(rounds, officerEndorsement));
    }

    [Test]
    public async Task RejectsAnEndorsementOfAnotherPackageAndAPackageChangedAfterwards()
    {
        Assert.That(() => EvidenceEndorsements.Append(other, appEndorsement), Throws.Exception.Message.Contains("does not bind this evidence package"));
        Assert.That(() => EvidenceEndorsements.Append(first, appEndorsement), Throws.Exception.Message.Contains("Repeated endorsement"));
        var changed = EvidenceArchive.Read(chain);
        changed["evidence.vep"] = other;
        var tampered = EvidenceArchive.Write(changed);
        Assert.Catch(() => EvidenceEndorsements.Verify(tampered, Endorsers));
        await Assert.CatchAsync(() => LongTermVerification.Verify(tampered, LongTerm));
        var moved = EvidenceArchive.Read(chain);
        moved["endorsements/0005.cose"] = moved["endorsements/0003.cose"];
        moved.Remove("endorsements/0003.cose");
        Assert.Catch(() => EvidenceEndorsements.Verify(EvidenceArchive.Write(moved), Endorsers));
        var removed = EvidenceArchive.Read(chain);
        removed.Remove("endorsements/0001.cose");
        Assert.Catch(() => EvidenceEndorsements.Verify(EvidenceArchive.Write(removed), Endorsers));
    }

    [Test]
    public void SeparatesUnknownSignersSwappedRolesAndDamagedSignaturesPerEndorsement()
    {
        String[] Signatures(EndorserTrust[] trust, Byte[]? bytes = null)
            => EvidenceEndorsements.Verify(bytes ?? chain, trust).Endorsements.Select(e => e.Signature).ToArray();
        Assert.That(Signatures([]), Is.EqualTo(new[] { "unknownSigner", "unknownSigner" }));
        Assert.That(Signatures([new("application", App.Public)]), Is.EqualTo(new[] { "verified", "unknownSigner" }));
        Assert.That(Signatures([new("officer", App.Public), new("application", Officer.Public)]), Is.EqualTo(new[] { "roleMismatch", "roleMismatch" }));
        Assert.That(Signatures([new("application", App.Public), new("officer", App.Public), new("officer", Officer.Public)]),
                    Is.EqualTo(new[] { "verified", "verified" }));
        // A valid signature over no endorsement at all is rejected before any key is consulted.
        var forged = EvidenceCose.SignPayload([], App.Cose, EvidenceEndorsementFormat.ContentType);
        var damaged = Flip(EvidenceArchive.Read(chain)["endorsements/0001.cose"]);
        Assert.That(Signatures(Endorsers, EvidenceEndorsements.Append(vep, damaged)), Is.EqualTo(new[] { "invalidSignature" }));
        Assert.That(() => EvidenceEndorsements.Append(vep, forged), Throws.Exception.Message.Contains("Invalid evidence endorsement"));
        Assert.That(() => EvidenceEndorsements.Verify(chain, [.. Endorsers, new("officer", Officer.Cose)]),
                    Throws.Exception.Message.Contains("Repeated endorser trust entry"));
    }

    [Test]
    public async Task RequiresAFreshLocalReplayOfExactlyThisPackageAndAnIndependentClock()
    {
        var foreign = await VerificationEvidencePackage.Reproduce(other, Trust, Verification);
        Assert.That(() => EvidenceEndorsements.Create(vep, new("officer", "replayed") { Reproduction = foreign }, Officer.Cose),
                    Throws.Exception.Message.Contains("Replay this exact evidence package"));
        Assert.Catch(() => EvidenceEndorsements.Create(vep, new("officer", "acknowledged") { Reproduction = reproduction }, Officer.Cose));
        var negative = await VerificationEvidencePackage.Reproduce(vep, Trust, new EvidenceReplayOptions());
        Assert.That((negative.Reproduced, negative.PolicyMatches), Is.EqualTo((false, false)));
        var signed = EvidenceEndorsements.Append(vep, EvidenceEndorsements.Create(vep, new("officer", "replayed") { Reproduction = negative }, Officer.Cose),
                                                 negative.ActualReport);
        var assessment = EvidenceEndorsements.Verify(signed, Endorsers).Endorsements[0];
        Assert.That(assessment.Signature, Is.EqualTo("verified"));
        var replay = assessment.Claim["replay"]!;
        Assert.That(((Boolean)replay["reproduced"]!, (Boolean)replay["policyMatches"]!, (Boolean)replay["findingsMatch"]!), Is.EqualTo((false, false, false)));
        Assert.That(replay["application"]!.Type, Is.EqualTo(JTokenType.Null));
        Assert.That(async () => await LongTermVerification.Verify(chain, LongTerm with { TimeAuthorities = [Clock.Public, Officer.Public] }),
                    Throws.Exception.Message.Contains("non-independent time authority"));
    }

    [Test]
    public async Task LetsOnlyAValidSignatureOfTheTimeAuthorityDisqualifyItAsTheClock()
    {
        var byClock = EvidenceEndorsements.Create(vep, new("officer", "acknowledged"), Clock.Cose);
        var withForgery = Stamp(EvidenceEndorsements.Append(first, Flip(byClock)), 2029);
        Assert.That(EvidenceEndorsements.Verify(withForgery, [new("officer", Clock.Public)]).Endorsements.Select(e => (e.KeyId, e.Signature)),
                    Is.EqualTo(new[] { (App.Id, "unknownSigner"), (Clock.Id, "invalidSignature") }));
        var report = await LongTermVerification.Verify(withForgery, LongTerm);
        Assert.That(((Boolean)report.ToJSON()["reproduced"]!, report.Preservation), Is.EqualTo((true, "preserved")));
        Assert.That(async () => await LongTermVerification.Verify(Stamp(EvidenceEndorsements.Append(first, byClock), 2029), LongTerm),
                    Throws.Exception.Message.Contains("non-independent time authority"));
    }

    private static COSEKey P256(Byte n)
    {
        var domain = new ECDomainParameters(ECNamedCurveTable.GetByName("P-256"));
        return COSEKey.From(new ECPrivateKeyParameters(new BigInteger(1, Enumerable.Repeat(n, 32).ToArray()), domain), null, COSEAlgorithm.ES256);
    }

    [Test]
    public async Task DisqualifiesAPinnedRFC3161TimeAuthorityWhoseKeySignedAnEndorsement()
    {
        Byte[] Time(String path) => AChargyTests.ReadBinaryFixture("time/" + path);
        foreach (var leaf in new[] { "tsa.der", "ec-tsa.der", "endorsing-tsa.der" })
        {
            using var certificate = System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadCertificate(Time(leaf));
            Assert.That(Convert.ToHexStringLower(SHA256.HashData(certificate.PublicKey.ExportSubjectPublicKeyInfo())),
                        Is.EqualTo(RFC3161.KeyId(Time(leaf))), leaf);
            Assert.That(() => RFC3161.TSACoseKey(Time(leaf)), Throws.Nothing, leaf);
        }
        // The public test scalar of endorsing-tsa.der, see tests/fixtures/time/README.md.
        var tsa = P256(11);
        var pinned = Time("endorsing-tsa.der");
        Assert.That(EvidenceCose.KeyId(RFC3161.TSACoseKey(pinned)), Is.EqualTo(EvidenceCose.KeyId(tsa)));
        var options = LongTerm with {
            History = new([]), TimeAuthorities = [Clock.Public, Second.Public],
            Policy = Policy with { Keys = [.. Policy.Keys, Policy.Keys[0] with { KeyId = Second.Id }] },
            TimeQuorum = new(2, 2000, [new(Clock.Id, "A"), new(Second.Id, "B"), new(RFC3161.KeyId(pinned), "TSA", pinned, "1.2.3.4.1")])
        };
        Byte[] Rounded(Byte[] endorsement)
        {
            var endorsed = EvidenceEndorsements.Append(vep, endorsement);
            var request = TimeRounds.CreateRequest(endorsed);
            return TimeRounds.Append(endorsed, request, [TimeRounds.Sign(request, Year(2027), 10, Clock.Cose),
                                                          TimeRounds.Sign(request, Year(2027) + 5, 10, Second.Cose)]);
        }
        var byTsa = EvidenceEndorsements.Create(vep, new("officer", "acknowledged"), tsa);
        Assert.That((Boolean)(await LongTermVerification.Verify(Rounded(Flip(byTsa)), options)).ToJSON()["reproduced"]!, Is.True);
        Assert.That(async () => await LongTermVerification.Verify(Rounded(byTsa), options), Throws.Exception.Message.Contains("non-independent time authority"));
    }

    [Test]
    public async Task NeverMakesAPackageMoreValid()
    {
        var plain = Stamp(Stamp(vep, 2027), 2029);
        static Object Relevant(LongTermVerificationReport r) => ((Boolean)r.ToJSON()["reproduced"]!, r.Preservation, r.FirstProvenAt, (String?)r.ToJSON()["packageSha512"]);
        // The application endorsement claims a successful replay, but without the meter-key trust the replay fails.
        var options = LongTerm with { MeterTrust = null };
        var without = await LongTermVerification.Verify(plain, options);
        var endorsed = await LongTermVerification.Verify(chain, options);
        Assert.That((Boolean)EvidenceEndorsements.Verify(chain, Endorsers).Endorsements[0].Claim["replay"]!["reproduced"]!, Is.True);
        Assert.That((Boolean)without.ToJSON()["reproduced"]!, Is.False);
        Assert.That(Relevant(endorsed), Is.EqualTo(Relevant(without)));
        Assert.That(Relevant(await LongTermVerification.Verify(chain, LongTerm)), Is.EqualTo(Relevant(await LongTermVerification.Verify(plain, LongTerm))));
        Assert.That(TimeRounds.ExtractOriginalEvidencePackage(chain), Is.EqualTo(vep));
    }

    [Test]
    public async Task SupportsTheServiceFlow()
    {
        // The web application holds no key. It packages its local check unsigned and with its identity.
        var submitted = await Package(2025, signed: false, Application());
        var replayed = await VerificationEvidencePackage.Reproduce(submitted, Unsigned, Verification);
        Assert.That((replayed.Reproduced, replayed.FindingsMatch), Is.EqualTo((true, true)));
        var server = new JObject { ["application"] = new JObject { ["name"] = "Chargy Verification Service", ["version"] = "1.0.0" },
                                   ["runtime"] = new JObject { ["kind"] = "node" }, ["origin"] = "https://verify.example.org" };
        var endorsed = EvidenceEndorsements.Append(submitted, EvidenceEndorsements.Create(submitted, new("service", "replayed") {
            Reproduction = replayed, Application = server, Authority = "Example Open Source Services" }, Service.Cose));
        String Trusted(String role) => EvidenceEndorsements.Verify(endorsed, [new(role, Service.Public)]).Endorsements[0].Signature;
        Assert.That(Trusted("service"), Is.EqualTo("verified"));
        Assert.That(Trusted("application"), Is.EqualTo("roleMismatch"));
        var claim = EvidenceEndorsements.Verify(endorsed, [new("service", Service.Public)]).Endorsements[0].Claim;
        Assert.That(((String?)claim["role"], (String?)claim["authority"]), Is.EqualTo(("service", "Example Open Source Services")));
        var replay = claim["replay"]!;
        Assert.That(((Boolean)replay["reproduced"]!, (String?)replay["manifestSignature"]), Is.EqualTo((true, "unsigned")));
        Assert.That(JToken.DeepEquals(replay["implementation"], Implementation), Is.True);
        Assert.That((String?)replay["application"]!["application"]!["name"], Is.EqualTo("Chargy Verification Service"));
        Assert.That((String?)replay["application"]!["origin"], Is.EqualTo("https://verify.example.org"));
        Assert.That(JToken.DeepEquals(replay["application"]!["components"], new JArray(Implementation)), Is.True);
        // The package identity stays the web application's, unchanged by the endorsement.
        Assert.That((String?)VerificationEvidencePackage.Open(TimeRounds.ExtractOriginalEvidencePackage(endorsed), Unsigned).Application!["application"]!["name"],
                    Is.EqualTo("ChargyWebApp"));
    }

    [Test]
    public async Task SeparatesMatchingFindingsFromAByteIdenticalReportOfTheSameImplementation()
    {
        // A package produced by another version: the report differs in software only.
        var plain = await Package(2025, signed: false);
        var opened = VerificationEvidencePackage.Open(plain, Unsigned);
        var json = opened.Report.ToJSON();
        json["software"]!["version"] = "0.0.1";
        var report = Report.Read(AuditEncoding.Json(json));
        var entries = EvidenceArchive.Read(plain);
        entries["reports/verification.mcbor"] = report.ToMcbor();
        entries["reports/verification.json"] = AuditEncoding.Json(report.ToJSON());
        entries["reports/decisions.json"] = VerificationDecisionLog.Create(report);
        var manifest = (JObject)opened.Manifest.DeepClone();
        manifest["software"] = report.ToJSON()["software"];
        foreach (var artifact in manifest["artifacts"]!)
        {
            var bytes = entries[(String)artifact["path"]!];
            artifact["length"] = bytes.Length;
            artifact["sha384"] = Convert.ToHexStringLower(SHA384.HashData(bytes));
        }
        entries["manifest.json"] = AuditEncoding.Json(manifest);
        entries["manifest.mcbor"] = AuditEncoding.Mcbor(manifest);
        var older = EvidenceArchive.Write(entries);
        var replayed = await VerificationEvidencePackage.Reproduce(older, Unsigned, Verification);
        Assert.That((replayed.Reproduced, replayed.ReportMatches, replayed.PolicyMatches, replayed.FindingsMatch), Is.EqualTo((false, false, true, true)));
        Assert.That(replayed.Differences, Is.EqualTo(new[] { "/software/version" }));
        var replay = EvidenceEndorsements.Verify(EvidenceEndorsements.Append(older, EvidenceEndorsements.Create(older,
            new("service", "replayed") { Reproduction = replayed }, Service.Cose)), []).Endorsements[0].Claim["replay"]!;
        Assert.That(((Boolean)replay["reproduced"]!, (Boolean)replay["reportMatches"]!, (Boolean)replay["findingsMatch"]!), Is.EqualTo((false, false, true)));
        Assert.That((String?)replay["originalReportDigest"], Is.Not.EqualTo((String?)replay["actualReportDigest"]));
        Assert.That((await VerificationEvidencePackage.Reproduce(older, Unsigned, new EvidenceReplayOptions())).FindingsMatch, Is.False);
    }

    private static JObject OfficerClaim(Byte[] package) => new() {
        ["@context"] = EvidenceEndorsementFormat.Context, ["packageDigest"] = "SHA-512:" + Sha512(package), ["role"] = "officer",
        ["statement"] = "acknowledged", ["replay"] = null, ["applicationCheck"] = null, ["authority"] = null, ["reference"] = null, ["claimedAt"] = null };

    [Test]
    public void AcceptsAReplayByAnotherImplementationThatListsItselfInTheReplayingApplication()
    {
        // Upstream signs as ChargyCore.TS and lets .NET replay; here it is the other way round.
        var dotnet = new JObject { ["name"] = Report.ChargyCoreTSName, ["version"] = "1.0.0" };
        var server = ApplicationIdentity.NormalizeFor(new JObject {
            ["application"] = new JObject { ["name"] = "Chargy Verification Service", ["version"] = "1.0.0" },
            ["runtime"] = new JObject { ["kind"] = "node", ["description"] = "Node.js 24" } }, Report.ChargyCoreTSName, "1.0.0");
        var replay = new JObject { ["reproduced"] = false, ["reportMatches"] = false, ["policyMatches"] = true, ["findingsMatch"] = true,
            ["originalReportDigest"] = "SHA-256:" + new String('a', 64), ["actualReportDigest"] = "SHA-256:" + new String('b', 64),
            ["archivedPolicyDigest"] = "SHA-256:" + new String('c', 64), ["manifestSignature"] = "unsigned", ["implementation"] = dotnet, ["application"] = server };
        var claim = With(OfficerClaim(vep), c => { c["role"] = "service"; c["statement"] = "replayed"; c["replay"] = replay; });
        var accepted = EvidenceEndorsements.Verify(EvidenceEndorsements.Append(vep, Sign(claim, Service)), [new("service", Service.Public)]).Endorsements[0];
        Assert.That(accepted.Signature, Is.EqualTo("verified"));
        Assert.That(JToken.DeepEquals(accepted.Claim["replay"]!["implementation"], dotnet), Is.True);
        var ownCore = ApplicationIdentity.Normalize(Application(), Report.SoftwareVersion);
        var otherVersion = With(server, s => s["components"] = new JArray(With(dotnet, d => d["version"] = "1.0.1")));
        var changes = new Action<JObject>[] {
            r => r["application"] = ownCore, r => r["application"] = otherVersion,
            r => { r["reportMatches"] = true; r["actualReportDigest"] = "SHA-256:" + new String('a', 64); r["findingsMatch"] = false; },
            r => r["manifestSignature"] = "maybe", r => r["implementation"] = new JObject { ["name"] = Report.ChargyCoreTSName },
            r => r.Remove("implementation")
        };
        foreach (var change in changes)
        {
            var changed = With(claim, c => change((JObject)c["replay"]!));
            Assert.That(() => EvidenceEndorsements.Append(vep, Sign(changed, Service)), Throws.Exception.Message.Contains("Invalid evidence endorsement"), changed.ToString());
        }
    }

    [Test]
    public void ValidatesEveryClaimAndRequiresTheCanonicalPayload()
    {
        var invalid = new Func<EvidenceEndorsementInput, EvidenceEndorsementInput>[] {
            i => i with { Authority = "" }, i => i with { Authority = " Eichamt" }, i => i with { Reference = "AZ\n4711" },
            i => i with { Authority = new String('x', 257) }, i => i with { ClaimedAt = -1 } };
        foreach (var change in invalid)
            Assert.That(() => EvidenceEndorsements.Create(vep, change(new("officer", "acknowledged")), Officer.Cose),
                        Throws.Exception.Message.Contains("Invalid evidence endorsement"));
        Assert.Catch(() => EvidenceEndorsements.Create(vep, new("auditor", "acknowledged"), Officer.Cose));
        var claim = OfficerClaim(vep);
        Assert.That(EvidenceEndorsements.Verify(EvidenceEndorsements.Append(vep, Sign(claim, Officer)), Endorsers).Endorsements[0].Signature, Is.EqualTo("verified"));
        foreach (var value in new[] { With(claim, c => c["extra"] = 1), With(claim, c => c.Remove("authority")), With(claim, c => c["statement"] = "replayed"),
                                      With(claim, c => c["@context"] = "https://example.org/v2"),
                                      With(claim, c => c["packageDigest"] = "SHA-512:" + Sha512(vep).ToUpperInvariant()), With(claim, c => c.Remove("applicationCheck")) })
            Assert.That(() => EvidenceEndorsements.Append(vep, Sign(value, Officer)), Throws.InstanceOf<Exception>(), value.ToString());
        Assert.Catch(() => EvidenceEndorsements.Append(vep, Sign(claim, Officer, "application/cbor")));
    }

    private static Boolean ValidEndorsement(JObject claim)
    {
        var assembly = typeof(EvidenceEndorsements).Assembly;
        var path = assembly.GetManifestResourceNames().Single(p => p.EndsWith(".evidence-endorsement-v1.schema.json", StringComparison.Ordinal));
        using var reader = new StreamReader(assembly.GetManifestResourceStream(path)!);
        var schema = JObject.Parse(reader.ReadToEnd());
        return LongTermSchemas.Matches(claim, schema, schema);
    }

    [Test]
    public void LetsAServiceSignOnlyWhatItReplayed()
    {
        // A service that does not replay has nothing to sign: no builder, decoder or schema accepts it.
        Assert.That(() => EvidenceEndorsements.Create(vep, new("service", "acknowledged"), Service.Cose),
                    Throws.Exception.Message.Contains("a service signs only the statement replayed"));
        Assert.That(() => EvidenceEndorsements.Preview(vep, new("service", "acknowledged")),
                    Throws.Exception.Message.Contains("a service signs only the statement replayed"));
        var claim = With(OfficerClaim(vep), c => c["role"] = "service");
        Assert.That(() => EvidenceEndorsements.Append(vep, Sign(claim, Service)),
                    Throws.Exception.Message.Contains("a service signs only the statement replayed"));
        Assert.That(ValidEndorsement(claim), Is.False);
        foreach (var role in new[] { "application", "officer" })
            Assert.That(ValidEndorsement(With(claim, c => c["role"] = role)), Is.True, role);
    }

    private static JObject ServiceReplayClaim(String packageDigest) => new() {
        ["@context"] = EvidenceEndorsementFormat.Context, ["packageDigest"] = packageDigest, ["role"] = "service", ["statement"] = "replayed",
        ["applicationCheck"] = null, ["authority"] = null, ["reference"] = null, ["claimedAt"] = null,
        ["replay"] = new JObject { ["reproduced"] = false, ["reportMatches"] = false, ["policyMatches"] = true, ["findingsMatch"] = true,
            ["originalReportDigest"] = "SHA-512:" + Sha512("a"u8.ToArray()), ["actualReportDigest"] = "SHA-512:" + Sha512("b"u8.ToArray()),
            ["archivedPolicyDigest"] = "SHA-256:" + Sha256("c"u8.ToArray()), ["manifestSignature"] = "unsigned",
            ["implementation"] = Implementation.DeepClone(), ["application"] = null } };

    [Test]
    public void NamesTheHashAlgorithmInEveryDigestAndAcceptsAnyListedAlgorithm()
    {
        foreach (var (name, digest) in new (String, Func<Byte[], Byte[]>)[] { ("SHA-256", SHA256.HashData), ("SHA-384", SHA384.HashData), ("SHA-512", SHA512.HashData) })
        {
            var value = ServiceReplayClaim(name + ":" + Convert.ToHexStringLower(digest(vep)));
            Assert.That((String?)EvidenceEndorsements.Verify(EvidenceEndorsements.Append(vep, Sign(value, Service)), []).Endorsements[0].Claim["packageDigest"],
                        Is.EqualTo((String?)value["packageDigest"]), name);
        }
        Assert.That(() => EvidenceEndorsements.Append(vep, Sign(ServiceReplayClaim("SHA-384:" + Convert.ToHexStringLower(SHA384.HashData(other))), Service)),
                    Throws.Exception.Message.Contains("does not bind this evidence package"));
        var hex512 = Sha512(vep);
        foreach (var packageDigest in new[] { "SHA-1:" + new String('a', 40), "MD5:" + new String('a', 32), "sha-512:" + hex512, "SHA512:" + hex512,
                                              "SHA-512:" + hex512[1..], "SHA-512:" + hex512.ToUpperInvariant(), "SHA-512 " + hex512, hex512, "SHA-512:", ":" + hex512 })
            Assert.That(() => EvidenceEndorsements.Append(vep, Sign(ServiceReplayClaim(packageDigest), Service)),
                        Throws.Exception.Message.Contains("Invalid evidence endorsement"), packageDigest);
        // Both report digests use one algorithm, so equal reports always give equal digests.
        var mixed = With(ServiceReplayClaim("SHA-512:" + hex512), c => c["replay"]!["actualReportDigest"] = "SHA-256:" + Sha256("b"u8.ToArray()));
        Assert.That(() => EvidenceEndorsements.Append(vep, Sign(mixed, Service)), Throws.Exception.Message.Contains("must use the same algorithm"));
    }

    [Test]
    public async Task NamesTheReleaseAnIdentityCheckFoundOnlyForAMatchingIdentity()
    {
        var bundle = ApplicationIdentity.ArtifactOf("app.js", "bundle"u8.ToArray());
        var styles = ApplicationIdentity.ArtifactOf("app.css", "styles"u8.ToArray());
        var submitted = await Package(2025, signed: false, With(Application(), a => a["artifacts"] = new JArray(bundle.DeepClone())));
        var document = Encoding.UTF8.GetBytes("{\"name\":\"ChargyWebApp\",\"version\":\"1.6.0\"}");
        const String uri = "https://releases.example.org/chargy-webapp/1.6.0/release.json";
        var signedReference = new JObject { ["uri"] = uri, ["digest"] = "SHA-512:" + Sha512(document) };
        var release = new JObject { ["name"] = "ChargyWebApp", ["version"] = "1.6.0", ["artifacts"] = new JArray(bundle.DeepClone(), styles.DeepClone()) };
        var signedRelease = new JObject { ["name"] = "ChargyWebApp", ["version"] = "1.6.0", ["commit"] = null,
                                          ["artifacts"] = new JArray(styles.DeepClone(), bundle.DeepClone()) };
        var replayedBy = new EvidenceEndorsementInput("service", "replayed") {
            Application = Application(), Reproduction = await VerificationEvidencePackage.Reproduce(submitted, Unsigned, Verification) };
        foreach (var (check, expected) in new[] {
            (new ApplicationCheckInput("knownRelease", release, uri, document),
             new JObject { ["result"] = "knownRelease", ["release"] = signedRelease, ["reference"] = signedReference }),
            (new ApplicationCheckInput("unknownRelease", null, uri, document),
             new JObject { ["result"] = "unknownRelease", ["release"] = null, ["reference"] = signedReference }) })
        {
            var endorsed = EvidenceEndorsements.Append(submitted, EvidenceEndorsements.Create(submitted,
                replayedBy with { ApplicationCheck = check }, Service.Cose));
            var assessment = EvidenceEndorsements.Verify(endorsed, [new("service", Service.Public)]).Endorsements[0];
            Assert.That(assessment.Signature, Is.EqualTo("verified"));
            Assert.That(JToken.DeepEquals(assessment.Claim["applicationCheck"], expected), Is.True, assessment.Claim.ToString());
        }
        // knownRelease names exactly the release the package claims to be.
        foreach (var change in new Action<JObject>[] { r => r["version"] = "1.6.1", r => r["name"] = "ChargyApp", r => r["commit"] = new String('a', 40),
                     r => r["artifacts"] = new JArray(styles.DeepClone()),
                     r => r["artifacts"] = new JArray(With(bundle, b => b["sha512"] = Sha512("other"u8.ToArray()))),
                     r => r["artifacts"] = new JArray(With(bundle, b => b["bytes"] = 7)) })
            Assert.That(() => EvidenceEndorsements.Create(submitted, replayedBy with {
                ApplicationCheck = new("knownRelease", With(release, change), uri, document) }, Service.Cose),
                Throws.Exception.Message.Contains("is not the release the package's application identity claims"));
        Assert.That(() => EvidenceEndorsements.Create(submitted, replayedBy with {
            ApplicationCheck = new("knownRelease", null, uri, document) }, Service.Cose), Throws.Exception.Message.Contains("exactly for knownRelease"));
        Assert.That(() => EvidenceEndorsements.Create(submitted, replayedBy with {
            ApplicationCheck = new("unknownRelease", release, uri, document) }, Service.Cose), Throws.Exception.Message.Contains("exactly for knownRelease"));
        // A link alone proves nothing, so the digest pins the document; the link itself must be plain https.
        foreach (var link in new[] { "http://releases.example.org/r.json", "https://Releases.example.org/r.json", "https://user:pw@example.org/r.json",
                                     "releases/r.json", " https://example.org/r.json", "https://example.org/" + new String('a', 2048) })
            Assert.That(() => EvidenceEndorsements.Create(submitted, replayedBy with {
                ApplicationCheck = new("unknownRelease", null, link, document) }, Service.Cose), Throws.Exception.Message.Contains("https URL"), link);
        // A package without an application identity has nothing to check.
        Assert.That(() => EvidenceEndorsements.Create(vep, new("officer", "acknowledged") {
            ApplicationCheck = new("unknownRelease", null, uri, document) }, Service.Cose),
            Throws.Exception.Message.Contains("applicationCheck requires a package with an application identity"));
        var claim = With(OfficerClaim(vep), c => {
            c["applicationCheck"] = new JObject { ["result"] = "knownRelease", ["release"] = signedRelease.DeepClone(), ["reference"] = signedReference.DeepClone() }; });
        Assert.That(() => EvidenceEndorsements.Append(vep, Sign(claim, Service)),
                    Throws.Exception.Message.Contains("applicationCheck requires a package with an application identity"));
        var forSubmitted = With(claim, c => c["packageDigest"] = "SHA-512:" + Sha512(submitted));
        Assert.That(JToken.DeepEquals(EvidenceEndorsements.Verify(EvidenceEndorsements.Append(submitted, Sign(forSubmitted, Service)), []).Endorsements[0]
            .Claim["applicationCheck"], claim["applicationCheck"]), Is.True);
        // A signer that bypasses the builder cannot store a release the package does not claim either.
        Assert.That(() => EvidenceEndorsements.Append(submitted, Sign(With(forSubmitted, c => c["applicationCheck"]!["release"]!["version"] = "1.7.0"), Service)),
                    Throws.Exception.Message.Contains("is not the release"));
        var checks = new JToken[] {
            With((JObject)claim["applicationCheck"]!, a => a["result"] = "maybe"),
            new JObject { ["result"] = "knownRelease", ["reference"] = signedReference.DeepClone() },
            With((JObject)claim["applicationCheck"]!, a => a["extra"] = 1),
            With((JObject)claim["applicationCheck"]!, a => a["release"] = null),
            new JObject { ["result"] = "unknownRelease", ["release"] = signedRelease.DeepClone(), ["reference"] = signedReference.DeepClone() },
            With((JObject)claim["applicationCheck"]!, a => a["reference"] = "SHA-512:" + Sha512(document)),
            With((JObject)claim["applicationCheck"]!, a => a["reference"] = new JObject { ["uri"] = uri, ["digest"] = Sha512(document) }),
            With((JObject)claim["applicationCheck"]!, a => a["reference"] = new JObject { ["uri"] = "http://releases.example.org/r.json", ["digest"] = signedReference["digest"] }),
            With((JObject)claim["applicationCheck"]!, a => ((JObject)a["release"]!).Remove("commit")),
            With((JObject)claim["applicationCheck"]!, a => a["release"]!["artifacts"] = new JArray(With(bundle, b => b["path"] = "../app.js"))),
            "knownRelease" };
        foreach (var applicationCheck in checks)
            Assert.That(() => EvidenceEndorsements.Append(submitted, Sign(With(forSubmitted, c => c["applicationCheck"] = applicationCheck), Service)),
                        Throws.Exception.Message.Contains("Invalid evidence endorsement"), applicationCheck.ToString());
        // Unsorted artifacts are not canonical.
        Assert.That(() => EvidenceEndorsements.Append(submitted, Sign(With(forSubmitted,
            c => c["applicationCheck"]!["release"]!["artifacts"] = new JArray(bundle.DeepClone(), styles.DeepClone())), Service)),
            Throws.Exception.Message.Contains("canonical form"));
    }

    [Test]
    public async Task KeepsTheSignersReplayedReportInTheChainBoundByTheSignedDigest()
    {
        var submitted = await Package(2025, signed: false, Application());
        var refused = await VerificationEvidencePackage.Reproduce(submitted, Unsigned, new EvidenceReplayOptions());
        var accepted = await VerificationEvidencePackage.Reproduce(submitted, Unsigned, Verification);
        Assert.That((refused.Reproduced, refused.FindingsMatch), Is.EqualTo((false, false)));
        Assert.That(refused.Differences, Is.Not.Empty);
        var refusal = EvidenceEndorsements.Create(submitted, new("service", "replayed") { Reproduction = refused }, Service.Cose);
        // A refusal without its reason is not accepted at all.
        Assert.That(() => EvidenceEndorsements.Append(submitted, refusal), Throws.Exception.Message.Contains("requires the replayed report"));
        var endorsed = EvidenceEndorsements.Append(submitted, refusal, refused.ActualReport);
        Assert.That(EvidenceArchive.Read(endorsed).Keys.Order(StringComparer.Ordinal),
                    Is.EqualTo(new[] { "endorsements/0001.cose", "endorsements/0001.report.json", "evidence.vep" }));
        var service = new EndorserTrust[] { new("service", Service.Public) };
        var direct = EvidenceEndorsements.Verify(endorsed, service).Endorsements[0];
        Assert.That((String?)direct.Claim["replay"]!["actualReportDigest"], Is.EqualTo("SHA-256:" + Sha256(refused.ActualReport.Serialize())));
        Assert.That((String?)direct.Claim["replay"]!["originalReportDigest"],
                    Is.EqualTo("SHA-256:" + Sha256(VerificationEvidencePackage.Open(submitted, Unsigned).Report.Serialize())));
        // Later entries and a time round keep it; the endorsement it belongs to binds it.
        var stamped = Stamp(endorsed, 2027);
        var request = TimeRounds.CreateRequest(stamped);
        var archive = TimeRounds.Append(stamped, request, [TimeRounds.Sign(request, Year(2028), 10, Clock.Cose)]);
        var assessment = EvidenceEndorsements.Verify(archive, service).Endorsements[0];
        Assert.That(assessment.Signature, Is.EqualTo("verified"));
        Assert.That(assessment.Report!.Serialize(), Is.EqualTo(refused.ActualReport.Serialize()));
        Assert.That((assessment.CoveringTimestamps, assessment.CoveringTimeRounds), Is.EqualTo((new[] { 0 }, new[] { 0 })).Using(new SequencePairComparer()));
        var packaged = VerificationEvidencePackage.Open(submitted, Unsigned).Report;
        var differences = VerificationEvidencePackage.Differences(packaged, assessment.Report);
        Assert.That((differences.Differences, differences.Truncated), Is.EqualTo((refused.Differences, refused.Truncated)).Using(new SequencePairComparer()));
        Assert.That(EvidenceEndorsements.Verify(submitted, []).Endorsements, Is.Empty);
        // Only the report whose digest the endorsement signed, only beside a replayed endorsement, only canonical.
        Assert.That(() => EvidenceEndorsements.Append(submitted, refusal, accepted.ActualReport), Throws.Exception.Message.Contains("actualReportDigest"));
        var acknowledged = EvidenceEndorsements.Create(submitted, new("officer", "acknowledged"), Officer.Cose);
        Assert.That(() => EvidenceEndorsements.Append(submitted, acknowledged, refused.ActualReport), Throws.Exception.Message.Contains("belongs to the replayed endorsement"));
        var entries = EvidenceArchive.Read(endorsed);
        var report = entries["endorsements/0001.report.json"];
        Byte[] Changed(String name, Byte[]? bytes)
        {
            var copy = new Dictionary<String, Byte[]>(entries);
            if (bytes is null) copy.Remove(name); else copy[name] = bytes;
            return EvidenceArchive.Write(copy);
        }
        var flipped = report.ToArray();
        flipped[^3] ^= 1;
        Assert.Catch(() => EvidenceEndorsements.Verify(Changed("endorsements/0001.report.json", flipped), Endorsers));
        var spaced = Encoding.UTF8.GetBytes(refused.ActualReport.ToJSON().ToString(Newtonsoft.Json.Formatting.Indented));
        Assert.That(() => EvidenceEndorsements.Verify(Changed("endorsements/0001.report.json", spaced), Endorsers), Throws.Exception.Message.Contains("actualReportDigest"));
        // Even a signer that signed the digest of a non-canonical report cannot store it.
        var odd = Sign(With(direct.Claim, c => c["replay"]!["actualReportDigest"] = "SHA-256:" + Sha256(spaced)), Key(10));
        var oddEntries = new Dictionary<String, Byte[]>(entries) { ["endorsements/0001.cose"] = odd, ["endorsements/0001.report.json"] = spaced };
        Assert.That(() => EvidenceEndorsements.Verify(EvidenceArchive.Write(oddEntries), Endorsers), Throws.Exception.Message.Contains("canonical"));
        Assert.That(() => EvidenceEndorsements.Verify(Changed("endorsements/0002.report.json", report), Endorsers), Throws.Exception.Message.Contains("Unexpected entry"));
        Assert.Catch(() => EvidenceEndorsements.Verify(Changed("endorsements/0001.cose", null), Endorsers));
        // A refusal whose report was removed afterwards does not open; a confirmation needs no report.
        Assert.That(() => EvidenceEndorsements.Verify(Changed("endorsements/0001.report.json", null), Endorsers),
                    Throws.Exception.Message.Contains("requires the replayed report"));
        Assert.That(accepted.FindingsMatch, Is.True);
        var confirmation = EvidenceEndorsements.Append(submitted, EvidenceEndorsements.Create(submitted, new("service", "replayed") { Reproduction = accepted }, Service.Cose));
        var confirmed = EvidenceEndorsements.Verify(confirmation, service).Endorsements[0];
        Assert.That((confirmed.Signature, confirmed.Report), Is.EqualTo(("verified", (Report?)null)));
    }

    [Test]
    public async Task PreviewsExactlyThePayloadThatASignatureCoversWithTheSameChecks()
    {
        var document = "published release"u8.ToArray();
        const String uri = "https://releases.example.org/chargy-webapp/1.6.0/release.json";
        var release = new JObject { ["name"] = "ChargyWebApp", ["version"] = "1.6.0" };
        var identified = await Package(2025, signed: false, Application());
        var replayed = await VerificationEvidencePackage.Reproduce(identified, Unsigned, Verification);
        var inputs = new (EvidenceEndorsementInput Input, TestKey Key)[] {
            (new("officer", "acknowledged") { Authority = "Eichamt", Reference = "AZ 1", ClaimedAt = Year(2026) }, Officer),
            (new("application", "replayed") { Reproduction = replayed, Application = Application(),
                                              ApplicationCheck = new("knownRelease", release, uri, document) }, App) };
        foreach (var (input, key) in inputs)
        {
            var preview = EvidenceEndorsements.Preview(identified, input);
            var signed = EvidenceEndorsements.Append(identified, EvidenceEndorsements.Create(identified, input, key.Cose));
            Assert.That(JToken.DeepEquals(EvidenceEndorsements.Verify(signed, Endorsers).Endorsements[0].Claim, preview), Is.True);
        }
        // A preview refuses what signing refuses.
        Assert.That(() => EvidenceEndorsements.Preview(vep, inputs[1].Input), Throws.Exception.Message.Contains("Replay this exact evidence package"));
        Assert.That(() => EvidenceEndorsements.Preview(vep, new("officer", "acknowledged") { ApplicationCheck = new("knownRelease", release, uri, document) }),
                    Throws.Exception.Message.Contains("applicationCheck requires"));
    }

    [Test]
    public async Task AssessesTheTimeRoundOverAServiceEndorsedUnsignedPackageAsLongTermReportV4()
    {
        var submitted = await Package(2025, signed: false, Application());
        var replayed = await VerificationEvidencePackage.Reproduce(submitted, Unsigned, Verification);
        var endorsed = EvidenceEndorsements.Append(submitted, EvidenceEndorsements.Create(submitted,
            new("service", "replayed") { Reproduction = replayed }, Service.Cose));
        // The service fetches a time round right after signing, so the round covers its endorsement.
        var request = TimeRounds.CreateRequest(endorsed);
        var archive = TimeRounds.Append(endorsed, request, [TimeRounds.Sign(request, Year(2027), 10, Clock.Cose),
                                                            TimeRounds.Sign(request, Year(2027) + 5, 10, Second.Cose)]);
        var options = LongTerm with {
            ManifestKey = null, AllowUnsigned = true, History = new([]), TimeAuthorities = [Clock.Public, Second.Public],
            Policy = Policy with { Keys = [.. Policy.Keys, Policy.Keys[0] with { KeyId = Second.Id }] },
            TimeQuorum = new(2, 2000, [new(Clock.Id, "A"), new(Second.Id, "B")])
        };
        var report = (await LongTermVerification.Verify(archive, options)).ToJSON();
        Assert.That((String?)report["@context"], Is.EqualTo(LongTermVerification.ContextV4));
        Assert.That((report["manifest"]!.Type, report["reportSignature"]!.Type), Is.EqualTo((JTokenType.Null, JTokenType.Null)));
        Assert.That(((Boolean)report["reproduced"]!, (String?)report["preservation"], (Int64?)report["firstProvenAt"], (String?)report["packageSha512"]),
                    Is.EqualTo((true, "preserved", (Int64?)(Year(2027) + 15), Sha512(submitted))));
        var last = report["timeDecisions"]!.Last!;
        Assert.That(((String?)last["ruleId"], (String?)last["result"], (String?)last["reason"]), Is.EqualTo(("Time.Continuity", "preserved", "CONTINUOUS")));
        Assert.That(Valid(4, report), Is.True);
        Assert.That(Valid(3, report), Is.False);
        Assert.That(EvidenceEndorsements.Verify(archive, [new("service", Service.Public)]).Endorsements[0].CoveringTimeRounds, Is.EqualTo(new[] { 0 }));
        // Without a time quorum an unsigned package has no time evidence, and a serial timestamp gives no quorum proof.
        Assert.That(async () => await LongTermVerification.Verify(Stamp(endorsed, 2027), LongTerm with { ManifestKey = null, AllowUnsigned = true }),
                    Throws.Exception.Message.Contains("requires a time quorum"));
        Assert.That(async () => await LongTermVerification.Verify(archive, options with { AllowUnsigned = false }),
                    Throws.Exception.Message.Contains("requires a trusted manifest signer, or allowUnsigned"));
        // A signed manifest still needs its signer, and the service's key is never the clock.
        var signedRequest = TimeRounds.CreateRequest(vep);
        var signedRound = TimeRounds.Append(vep, signedRequest, [TimeRounds.Sign(signedRequest, Year(2027), 10, Clock.Cose),
                                                                 TimeRounds.Sign(signedRequest, Year(2027) + 5, 10, Second.Cose)]);
        Assert.That(async () => await LongTermVerification.Verify(signedRound, options), Throws.Exception.Message.Contains("No trusted signer"));
        Assert.That(async () => await LongTermVerification.Verify(archive, options with { TimeAuthorities = [Clock.Public, Second.Public, Service.Public] }),
                    Throws.Exception.Message.Contains("non-independent time authority"));
    }

    /// <summary>The describe "after a service's time round" of the TS suite.</summary>
    private sealed record Answered(Byte[] Submitted, EvidenceReproduction Replayed, Byte[] Endorsed, Byte[] AnsweredArchive, Byte[] OfficerSigned,
                                   Byte[] Countersigned, Byte[] Renewed, LongTermVerificationOptions Options, EndorserTrust[] Trusted);

    private static Byte[] TwoClockRound(Byte[] bytes, Int64 at)
    {
        var request = TimeRounds.CreateRequest(bytes);
        return TimeRounds.Append(bytes, request, [TimeRounds.Sign(request, at, 10, Clock.Cose), TimeRounds.Sign(request, at + 5, 10, Second.Cose)]);
    }

    private static readonly Lazy<Task<Answered>> AfterARound = new(async () => {
        var submitted = await Package(2025, signed: false, Application());
        var replayed = await VerificationEvidencePackage.Reproduce(submitted, Unsigned, Verification);
        var endorsed = EvidenceEndorsements.Append(submitted, EvidenceEndorsements.Create(submitted,
            new("service", "replayed") { Reproduction = replayed }, Service.Cose));
        var answered = TwoClockRound(endorsed, Year(2027));
        var officerSigned = EvidenceEndorsements.Create(answered, new("officer", "acknowledged") { Reference = "AZ 1" }, Officer.Cose);
        var countersigned = EvidenceEndorsements.Append(answered, officerSigned);
        var renewed = TwoClockRound(countersigned, Year(2028));
        var options = LongTerm with {
            ManifestKey = null, AllowUnsigned = true, History = new([]), TimeAuthorities = [Clock.Public, Second.Public],
            Policy = Policy with { Keys = [.. Policy.Keys, Policy.Keys[0] with { KeyId = Second.Id }] },
            TimeQuorum = new(2, 2000, [new(Clock.Id, "A"), new(Second.Id, "B")])
        };
        return new Answered(submitted, replayed, endorsed, answered, officerSigned, countersigned, renewed, options,
                            [new("service", Service.Public), new("officer", Officer.Public)]);
    });

    [Test]
    public async Task LetsAnOfficerSignAPackageAServiceAnsweredCoveredByEveryLaterTimeRound()
    {
        var s = await AfterARound.Value;
        var endorsements = EvidenceEndorsements.Verify(s.Countersigned, s.Trusted).Endorsements;
        Assert.That(endorsements, Has.Count.EqualTo(2));
        var (byService, byOfficer) = (endorsements[0], endorsements[1]);
        Assert.That((byService.Position, byService.Signature, byService.CoveringTimeRounds), Is.EqualTo((0, "verified", new[] { 0 })).Using(new SequencePairComparer()));
        Assert.That((byOfficer.Position, byOfficer.Signature, byOfficer.CoveringTimestamps, byOfficer.CoveringTimeRounds),
                    Is.EqualTo((2, "verified", Array.Empty<Int32>(), Array.Empty<Int32>())).Using(new SequencePairComparer()));
        Assert.That(((String?)byOfficer.Claim["role"], (String?)byOfficer.Claim["reference"]), Is.EqualTo(("officer", "AZ 1")));
        Assert.That(EvidenceEndorsements.Verify(s.Renewed, s.Trusted).Endorsements.Select(e => e.CoveringTimeRounds),
                    Is.EqualTo(new[] { new[] { 0, 1 }, new[] { 1 } }));
        var report = await LongTermVerification.Verify(s.Renewed, s.Options);
        Assert.That((report.Preservation, report.FirstProvenAt), Is.EqualTo(("preserved", (Int64?)(Year(2027) + 15))));
        Assert.That(report.ToJSON()["timeRounds"]!.Select(r => (String?)r["reason"]), Is.EqualTo(new[] { "QUORUM_MET", "QUORUM_MET" }));
        Assert.That(TimeRounds.ExtractOriginalEvidencePackage(s.Renewed), Is.EqualTo(s.Submitted));
        // The officer is no clock for the round over its own endorsement.
        Assert.That(async () => await LongTermVerification.Verify(s.Renewed, s.Options with { TimeAuthorities = [Clock.Public, Second.Public, Officer.Public] }),
                    Throws.Exception.Message.Contains("non-independent time authority"));
        // Serial timestamps belong before the first round; after it only rounds and endorsements follow.
        Assert.That(() => EvidenceTimestamps.CreateRequest(s.Countersigned), Throws.Exception.Message.Contains("Expected an evidence package"));
    }

    [Test]
    public async Task AppliesTheChainsRulesToAnEndorsementAfterARound()
    {
        var s = await AfterARound.Value;
        var refused = await VerificationEvidencePackage.Reproduce(s.Submitted, Unsigned, new EvidenceReplayOptions());
        var otherService = Key(11);
        var refusal = EvidenceEndorsements.Create(s.AnsweredArchive, new("service", "replayed") { Reproduction = refused }, otherService.Cose);
        Assert.That(() => EvidenceEndorsements.Append(s.AnsweredArchive, refusal), Throws.Exception.Message.Contains("requires the replayed report"));
        var withReport = EvidenceEndorsements.Append(s.AnsweredArchive, refusal, refused.ActualReport);
        var second = EvidenceEndorsements.Verify(withReport, [new("service", otherService.Public)]).Endorsements[1];
        Assert.That(second.Signature, Is.EqualTo("verified"));
        Assert.That(second.Report!.Serialize(), Is.EqualTo(refused.ActualReport.Serialize()));
        Assert.That((Boolean)second.Claim["replay"]!["findingsMatch"]!, Is.False);
        Assert.That(EvidenceArchive.Read(withReport).Keys.Order(StringComparer.Ordinal),
                    Is.EqualTo(new[] { "base.vepl", "endorsements/0002.cose", "endorsements/0002.report.json", "rounds/0001.json" }));
        // The same endorsement twice, one of another package, or a report beside an acknowledgement are rejected.
        var serviceBytes = EvidenceArchive.Read(s.Endorsed)["endorsements/0001.cose"];
        Assert.That(() => EvidenceEndorsements.Append(s.AnsweredArchive, serviceBytes), Throws.Exception.Message.Contains("Repeated endorsement"));
        Assert.That(() => EvidenceEndorsements.Append(s.Countersigned, s.OfficerSigned), Throws.Exception.Message.Contains("Repeated endorsement"));
        Assert.That(() => EvidenceEndorsements.Append(s.AnsweredArchive, EvidenceEndorsements.Create(vep, new("officer", "acknowledged"), Officer.Cose)),
                    Throws.InstanceOf<Exception>());
        Assert.That(() => EvidenceEndorsements.Append(s.AnsweredArchive, s.OfficerSigned, refused.ActualReport),
                    Throws.Exception.Message.Contains("belongs to the replayed endorsement"));
        // The first entry after the base is a round, and nothing may be dropped or renumbered.
        var without = EvidenceArchive.Read(s.Renewed);
        without.Remove("rounds/0001.json");
        Assert.That(() => EvidenceEndorsements.Verify(EvidenceArchive.Write(without), s.Trusted), Throws.InstanceOf<Exception>());
        var leading = new Dictionary<String, Byte[]> { ["base.vepl"] = s.Endorsed, ["endorsements/0001.cose"] = s.OfficerSigned };
        Assert.That(() => EvidenceEndorsements.Verify(EvidenceArchive.Write(leading), s.Trusted), Throws.Exception.Message.Contains("Invalid time round inventory"));
        var stray = EvidenceArchive.Read(s.Countersigned);
        stray["endorsements/0002.report.json"] = refused.ActualReport.Serialize();
        Assert.That(() => EvidenceEndorsements.Verify(EvidenceArchive.Write(stray), s.Trusted), Throws.InstanceOf<Exception>());
    }

    [Test]
    public async Task TellsWhetherAnAnswerKeptEverythingThatWasSent()
    {
        var s = await AfterARound.Value;
        Byte[][] steps = [s.Submitted, s.Endorsed, s.AnsweredArchive, s.Countersigned, s.Renewed];
        for (var i = 0; i < steps.Length; i++)
            for (var j = 0; j < steps.Length; j++)
                Assert.That(TimeRounds.ChainExtends(steps[i], steps[j]), Is.EqualTo(i <= j), i + " -> " + j);
        // Another package, a dropped endorsement or a swapped one is no extension.
        Assert.That(TimeRounds.ChainExtends(vep, s.Endorsed), Is.False);
        Assert.That(TimeRounds.ChainExtends(s.Countersigned, TwoClockRound(s.AnsweredArchive, Year(2028))), Is.False);
        Assert.That(TimeRounds.ChainExtends(s.Endorsed, TwoClockRound(s.Submitted, Year(2027))), Is.False);
        var swapped = EvidenceEndorsements.Append(s.Submitted, EvidenceEndorsements.Create(s.Submitted,
            new("service", "replayed") { Reproduction = s.Replayed, Authority = "Other operator" }, Service.Cose));
        Assert.That(TimeRounds.ChainExtends(s.Endorsed, swapped), Is.False);
        Assert.That(() => TimeRounds.ChainExtends(s.Endorsed, [1, 2, 3]), Throws.InstanceOf<Exception>());
    }

    private sealed class SequencePairComparer : System.Collections.IEqualityComparer
    {
        public new Boolean Equals(Object? x, Object? y)
            => x is System.Runtime.CompilerServices.ITuple a && y is System.Runtime.CompilerServices.ITuple b && a.Length == b.Length &&
               Enumerable.Range(0, a.Length).All(i => a[i] is System.Collections.IEnumerable s && b[i] is System.Collections.IEnumerable t && a[i] is not String
                   ? s.Cast<Object>().SequenceEqual(t.Cast<Object>()) : Object.Equals(a[i], b[i]));
        public Int32 GetHashCode(Object obj) => 0;
    }
}
