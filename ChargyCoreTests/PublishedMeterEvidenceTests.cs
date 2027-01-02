using Newtonsoft.Json.Linq;
using cloud.charging.open.chargy.Formats.OCMF;

namespace cloud.charging.open.chargy.tests;

[TestFixture]
public class PublishedMeterEvidenceTests : AChargyTests
{
    [Test]
    public async Task PublicationRequiresIndependentPinsAndDistinctWitnesses()
    {
        const String folder = "POISession/composite/";
        var data = ReadBinaryFixture(folder + "MLDSA44-Ed25519-SHA512.chargy");
        var policy = ChargyLib.ParseJSON(ReadTextFixture(folder + "policy.json"));
        var entry = JArray.Parse((String)policy["historical"]!["trustedWitnessesJSON"]!)[0];
        var key = entry["key"]!;
        var witness = new CheckpointWitness((String)entry["witness"]!, (String)key["@id"]!, (String)key["key"]!,
            key["notBefore"]!.ToObject<DateTimeOffset>(), key["notAfter"]!.ToObject<DateTimeOffset>());
        var pins = new PublicationPolicy((String)policy["trustAnchor"]!, policy["trustedIdentityKeyIds"]!.ToObject<String[]>()!,
            "c1a95dcdd90e128c1fc4a9c0b1b9e47b598b46f6009692db6e44bcf21fec1303",
            "bbba826a80ee38194341be2cdd0455d143010e6a3d5f39d8d51531a1b28ed9de", 1, [witness]);
        var at = DateTimeOffset.Parse("2026-11-01T00:16:21Z");
        var trace = PublishedMeterEvidence.Evaluate(data, pins, at);
        Assert.That(trace.Status, Is.EqualTo("verified"), trace.Reason);
        Assert.That(trace.Hashes["effectiveTree"], Is.EqualTo(pins.EffectiveTree));
        var trust = new Audit.MeterTrustPolicy(MeterKeyAssociation.HistoricalAttestation,at,Verifier:pins);
        FileInfo[] inputs = [new("example.chargy",data,"application/json")];
        foreach (var balance in new cloud.charging.open.chargy.EV.BalancePolicy?[] { null, new("20 Wh","2","independent") })
        {
            var report = await Audit.VerificationReport.Create(inputs,ValidationRules.Default,at,balance,trust);
            Assert.That(report.Version, Is.EqualTo(balance is null ? 3 : 4));
            var dimensions = report.ToJSON()["sessions"]![0]!["dimensions"]!;
            Assert.That((String?)dimensions["keyTrust"], Is.EqualTo("verified"),dimensions.ToString());
            var stored = Audit.VerificationReport.FromMcbor(report.ToMcbor());
            Assert.That(await stored.Reproduce(inputs,ValidationRules.Default,balance,trust), Is.True);
            Assert.That(Audit.VerificationDecisionLog.Verify(stored,Audit.VerificationDecisionLog.Create(report)), Is.True);
        }
        Assert.That(trace.Witnesses, Has.Count.EqualTo(1));
        Assert.That(PublishedMeterEvidence.Evaluate(data, pins with { RequiredWitnesses = 2 }, at).Reason, Is.EqualTo("witness-quorum"));
        Assert.That(PublishedMeterEvidence.Evaluate(data, pins with { IdentityKeyIds = [] }, at).Reason, Is.EqualTo("trust-anchor"));
        // The URL form of the same anchor. A host in front of "@" would only pretend to be the server.
        var anchorURL = $"https://poi.example/RNs/CHARGY-POI-DEMO?keys={String.Join(',', pins.IdentityKeyIds)}&minConsensus=2";
        Assert.That(PublishedMeterEvidence.Evaluate(data, pins with { TrustAnchor = anchorURL }, at).Status, Is.EqualTo("verified"));
        foreach (var (anchor, reason) in new[] { (anchorURL.Replace("//", "//hub.example@"), "anchor-url"), (anchorURL.Replace(',', ';').Replace("=2", "=1"), "statement-binding"), ("malformed", "anchor-format") })
        {
            var refused = PublishedMeterEvidence.Evaluate(data, pins with { TrustAnchor = anchor }, at);
            Assert.That((refused.Status, refused.Reason), Is.EqualTo(("invalid-evidence", reason)));
        }
        Assert.That(PublishedMeterEvidence.Evaluate(data, pins, DateTimeOffset.Parse("2026-06-01T15:00:00Z")).Status, Is.EqualTo("invalid-evidence"));
    }

    /// <summary>
    /// WWCP hashes the canonical JSON of Styx: 0.50 is not 0.5, and an emoji is escaped.
    /// The hashes were computed with @open-charging-cloud/wwcp-poi 0.10.0.
    /// </summary>
    [TestCase("",                                       "9b1ec036c1110d2f766d377f3ab080ccec1949d12e09ef281b2f47d8bd52da8f")]
    [TestCase("\"price\":0.50,\"note\":\"\U0001F50B\",", "4c53a2c84200a9a550ada6326f072ff81ba8ff1bb375d5af8a72ed754c6483fd")]
    [TestCase("\"price\":0.5,\"note\":\"\U0001F50B\",",  "4474f68f35d3cff7f4861e1f39a3a5aa7ef4ff14e47e3879cbb802d9d9637178")]
    public void ATariffIsHashedAsWWCPDoes(String members, String expected)
    {
        var text   = System.Text.RegularExpressions.Regex.Replace(ReadTextFixture("POISession/composite/MLDSA44-Ed25519-SHA512.chargy"),
                                                                  "\"chargingTariffs\"\\s*:\\s*\\[\\s*\\{", match => match.Value + members);
        var pins   = new PublicationPolicy("", [], "", "", 0, []);
        var result = PublishedMeterEvidence.Evaluate(System.Text.Encoding.UTF8.GetBytes(text), pins, evaluatedAt);

        Assert.That(result.Hashes["tariff"], Is.EqualTo(expected), result.Reason);
    }

    #region What the proof within a file can and cannot decide

    private const String Composite  = "POISession/composite/MLDSA44-Ed25519-SHA512.chargy";
    private const String Historical = "POISession/historical-session.chargy";
    private const String Current    = "POISession/completed-session-with-evse-proof.chargy";

    private static readonly DateTimeOffset evaluatedAt = ChargyLib.ParseUTC("2026-11-01T00:16:21Z");

    private static JObject CompositePins => ChargyLib.ParseJSON(ReadTextFixture("POISession/composite/policy.json"));
    private static JObject Pins          => ChargyLib.ParseJSON(ReadTextFixture("VerificationReport/poi-trust.json"));

    private static async Task<Audit.VerificationReport> Report(String text, JObject pins)
        => await Audit.VerificationReport.Create([ new FileInfo("session.chargy", System.Text.Encoding.UTF8.GetBytes(text)) ], ValidationRules.Default,
                                                 trust: Audit.MeterTrustPolicy.HistoricalWWCP(pins, evaluatedAt));

    private static async Task<JToken> Dimensions(String text, JObject pins)
        => (await Report(text, pins)).ToJSON()["sessions"]!.Single()["dimensions"]!;

    /// <summary>tests/WWCPComposite.tests.ts:48: each composite algorithm, and one witnessed key for both readings.</summary>
    [TestCase("MLDSA44-Ed25519-SHA512")]
    [TestCase("MLDSA65-Ed25519-SHA512")]
    [TestCase("MLDSA87-Ed448-SHAKE256")]
    [TestCase("MLDSA65-ECDSA-P384-SHA512")]
    [TestCase("MLDSA87-ECDSA-P384-SHA512")]
    public async Task EachCompositeAlgorithmIsBoundToOneWitnessedKey(String algorithm)
    {
        var manifest = ChargyLib.ParseJSON(ReadTextFixture("POISession/composite/manifest.json"));
        var vector   = manifest["vectors"]!.Single(item => (String?) item["algorithm"] == algorithm);
        var keyId    = (String) vector["canonicalId"]!;
        var text     = ReadTextFixture("POISession/composite/" + (String) vector["file"]!);
        var pins     = CompositePins;
        pins["keyAlgorithm"] = algorithm;

        Assert.That(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Convert.FromBase64String((String) ChargyLib.ParseJSON(text)["publicKey"]!))), Is.EqualTo(keyId));

        var report     = await Report(text, pins);
        var session    = report.ToJSON()["sessions"]!.Single();
        var dimensions = session["dimensions"]!;
        var check      = dimensions["proofChecks"]!.Single();

        Assert.Multiple(() => {
            Assert.That(report.Version,                                                                              Is.EqualTo(3));
            Assert.That((String?) dimensions["signature"],                                                           Is.EqualTo("valid"));
            Assert.That((String?) dimensions["keyTrust"],                                                            Is.EqualTo("verified"));
            Assert.That((String?) check["status"],                                                                   Is.EqualTo("verified"));
            Assert.That((String?) check["publications"]!.Single()["publication"],                                    Is.EqualTo("witnessed-checkpoint"));
            Assert.That(check["publications"]!.Single()["witnessedBy"]!.Values<String>(),                            Is.EqualTo(new[] { "CHARGY-DEMO-WITNESS" }));
            Assert.That(session["measurements"]!.SelectMany(m => m["readings"]!).Select(r => (String?) r["ocmf"]!["signatureAlgorithm"]), Is.EqualTo(new[] { algorithm, algorithm }));
            Assert.That(dimensions["keyEvidence"]!["documents"]!.Select(d => (String?) d["sources"]!.Single()["spkiSha256"]),             Is.EqualTo(new[] { keyId, keyId }));
        });
    }

    /// <summary>tests/PublicKeyEvidence.tests.ts:114 and WWCPComposite.tests.ts:129: a key of another algorithm than the pinned one is refused.</summary>
    [Test]
    public async Task AKeyOfAnotherAlgorithmThanThePinnedOneIsRefused()
    {
        foreach (var (fixture, pins, right, wrong) in new[] {
                     (Composite,  CompositePins, "MLDSA44-Ed25519-SHA512", "MLDSA65-Ed25519-SHA512"),
                     (Historical, Pins,          "ECDSA-secp256r1",        "MLDSA44-Ed25519-SHA512")
                 })
        {
            pins["keyAlgorithm"] = right;
            Assert.That((String?) (await Dimensions(ReadTextFixture(fixture), pins))["keyTrust"], Is.EqualTo("verified"));

            pins["keyAlgorithm"] = wrong;
            var refused = await Dimensions(ReadTextFixture(fixture), pins);
            Assert.That((String?) refused["signature"],                            Is.EqualTo("valid"));
            Assert.That((String?) refused["keyTrust"],                             Is.EqualTo("invalid-evidence"));
            Assert.That((String?) refused["proofChecks"]!.Single()["status"],      Is.EqualTo("invalid"));
            Assert.That(refused["keyEvidence"]!["documents"]!.SelectMany(document => document["sources"]!), Is.Empty);
        }
    }

    /// <summary>tests/WWCPComposite.tests.ts:129: a quorum that cannot be reached is a finding of the report, even with fewer witnesses known than required.</summary>
    [Test]
    public async Task AQuorumThatCannotBeReachedIsInvalidEvidence()
    {
        var pins = CompositePins;
        Assert.That((String?) (await Dimensions(ReadTextFixture(Composite), pins))["keyTrust"], Is.EqualTo("verified"));

        pins["historical"]!["requiredWitnesses"] = 2;
        var refused = await Dimensions(ReadTextFixture(Composite), pins);
        Assert.That((String?) refused["signature"],                       Is.EqualTo("valid"));
        Assert.That((String?) refused["keyTrust"],                        Is.EqualTo("invalid-evidence"));
        Assert.That((String?) refused["proofChecks"]!.Single()["status"], Is.EqualTo("invalid"));

        pins["historical"] = new JObject { ["requirePublication"] = true, ["requiredWitnesses"] = 1 };
        Assert.That((String?) (await Dimensions(ReadTextFixture(Composite), pins))["keyTrust"], Is.EqualTo("invalid-evidence"));
    }

    /// <summary>The trust anchor of the application decides. What the file calls its anchor has no influence in either direction.</summary>
    [Test]
    public async Task TheAnchorWithinTheFileIsNeverUsed()
    {
        var text   = ReadTextFixture(Historical);
        var anchor = (String) ChargyLib.ParseJSON(text)["poiEvidence"]!["bootstrap"]!["trustAnchor"]!;
        Assert.That(text, Does.Contain(anchor));

        Assert.That((String?) (await Dimensions(text.Replace(anchor, "untrusted"), Pins))["keyTrust"], Is.EqualTo("verified"));

        var foreign = Pins;
        foreign["trustedIdentityKeyIds"] = new JArray(new String('0', 64), new String('1', 64));
        Assert.That((String?) (await Dimensions(text, foreign))["keyTrust"], Is.EqualTo("invalid-evidence"));
    }

    [Test]
    public async Task ADamagedProofIsInvalidEvidenceBesideAValidSignature()
    {
        var text = ReadTextFixture(Historical);
        Assert.That(text, Does.Contain("68760b654959ebc5"));
        var damaged = await Dimensions(text.Replace("68760b654959ebc5", "18760b654959ebc5"), Pins);
        Assert.That((String?) damaged["signature"], Is.EqualTo("valid"));
        Assert.That((String?) damaged["keyTrust"],  Is.EqualTo("invalid-evidence"));
    }

    /// <summary>With two members of one name it depends on the reader which of them counts. No proof within such a file is believed.</summary>
    [Test]
    public async Task AProofWithinAFileWithADuplicateNameIsNeverBelieved()
    {
        var text = ReadTextFixture(Historical).Trim();
        foreach (var changed in new[] {
                     "{\"poiEvidence\":{}," + text[1..],
                     text[..^1] + ",\"poiEvidence\":{}}",
                     "{\"publicKey\":\"\"," + text[1..],
                     "{\"ocmfBegin\":\"\"," + text[1..]
                 })
            Assert.That((String?) (await Dimensions(changed, Pins))["keyTrust"], Is.Not.EqualTo("verified"), changed[..30]);

        Assert.That((String?) (await Dimensions("{\"somethingElse\":{}," + text[1..], Pins))["keyTrust"], Is.EqualTo("verified"));
    }

    /// <summary>tests/PublicKeyEvidence.tests.ts:131: the proof within one file says nothing about the session of another one.</summary>
    [Test]
    public async Task TwoFilesDoNotShareTheirProofs()
    {
        var with    = new FileInfo("a.chargy", ReadBinaryFixture(Historical));
        var record  = ChargyLib.ParseJSON(ReadTextFixture(Historical));
        record.Remove("poiEvidence");
        var without = new FileInfo("b.chargy", System.Text.Encoding.UTF8.GetBytes(record.ToString()));
        var trust   = Audit.MeterTrustPolicy.HistoricalWWCP(Pins, evaluatedAt);

        async Task<JArray> Sessions(params FileInfo[] files)
            => (JArray) (await Audit.VerificationReport.Create(files, ValidationRules.Default, trust: trust)).ToJSON()["sessions"]!;

        var both     = await Sessions(with, without);
        var reversed = await Sessions(without, with);

        Assert.That(both.    Select(session => (String?) session["dimensions"]!["keyTrust"]), Is.EqualTo(new[] { "verified", "missing"  }));
        Assert.That(reversed.Select(session => (String?) session["dimensions"]!["keyTrust"]), Is.EqualTo(new[] { "missing",  "verified" }));
        Assert.That(both[0].ToString(), Is.EqualTo((await Sessions(with)).   Single().ToString()));
        Assert.That(both[1].ToString(), Is.EqualTo((await Sessions(without)).Single().ToString()));
    }

    /// <summary>The envelope around a proof names the EVSE and the network it was made for.</summary>
    [TestCase("nothing",        "verified")]
    [TestCase("EVSE",           "invalid-evidence")]
    [TestCase("network",        "invalid-evidence")]
    [TestCase("session",        "invalid-evidence")]
    [TestCase("session number", "invalid-evidence")]
    [TestCase("this session",   "verified")]
    [TestCase("context",        "invalid-evidence")]
    [TestCase("no evidence",    "missing")]
    [TestCase("no proof",       "missing")]
    [TestCase("proof context",  "unsupported")]
    public async Task AProofBelongsToItsEnvelope(String change, String expected)
    {
        var record   = ChargyLib.ParseJSON(ReadTextFixture(Historical));
        var evidence = (JObject) record["poiEvidence"]!;
        switch (change)
        {
            case "EVSE":           evidence["EVSEId"]           = "other";  break;
            case "network":        evidence["roamingNetworkId"] = 1;        break;
            case "session":        evidence["sessionId"]        = "other";  break;
            case "session number": evidence["sessionId"]        = 1;        break;
            case "this session":
                var opened = (ChargeTransparencyRecord) await VerifyFixtures([ Historical ]);
                evidence["sessionId"] = opened.ChargingSessions.Single().Id;
                break;
            case "context":        evidence["@context"]         = "other";  break;
            case "no evidence":    record.Remove("poiEvidence");            break;
            case "no proof":       evidence.Remove("historicalEvidence");   break;
            case "proof context":  evidence["historicalEvidence"]!["@context"] = "other"; break;
        }
        var dimensions = await Dimensions(record.ToString(), Pins);
        Assert.That((String?) dimensions["keyTrust"],  Is.EqualTo(expected));
        Assert.That((String?) dimensions["signature"], Is.EqualTo("valid"));
    }

    /// <summary>tests/WWCPComposite.tests.ts:100: a valid proof does not repair a signature, and two valid signatures do not repair a proof.</summary>
    [Test]
    public async Task TheProofAndBothHalvesOfTheSignatureAreIndependent()
    {
        var text      = ReadTextFixture(Composite);
        var container = ChargyLib.ParseJSON(text);
        var signature = (String) ChargyLib.ParseJSON(((String) container["ocmfBegin"]!).Split('|')[^1])["SD"]!;

        foreach (var first in new[] { true, false })
        {
            var bytes = Convert.FromBase64String(signature);
            bytes[first ? 0 : ^1] ^= 1;
            var damaged = await Dimensions(text.Replace(signature, Convert.ToBase64String(bytes)), CompositePins);
            Assert.That((String?) damaged["proofChecks"]!.Single()["status"], Is.EqualTo("verified"));
            Assert.That((String?) damaged["signature"],                       Is.EqualTo("invalid"));
            Assert.That((String?) damaged["keyTrust"],                        Is.EqualTo("invalid-signature"));
        }

        // Only the key within the proof, not the one the container names.
        var key    = (String) container["publicKey"]!;
        var spki   = Convert.FromBase64String(key);
        spki[32]  ^= 1;
        var offset = text.LastIndexOf(key, StringComparison.Ordinal);
        Assert.That(offset, Is.GreaterThan(text.IndexOf(key, StringComparison.Ordinal)));
        var changed = await Dimensions(text[..offset] + Convert.ToBase64String(spki) + text[(offset + key.Length)..], CompositePins);
        Assert.That((String?) changed["signature"], Is.EqualTo("valid"));
        Assert.That((String?) changed["keyTrust"],  Is.EqualTo("invalid-evidence"));
    }

    /// <summary>tests/PublicKeyEvidence.tests.ts:161: a stored report that contradicts itself is refused.</summary>
    [Test]
    public async Task AnAlteredClaimAboutAProofIsRefused()
    {
        var report = await Report(ReadTextFixture(Historical), Pins);
        var json   = System.Text.Encoding.UTF8.GetString(report.Serialize());
        Assert.That(json, Does.Not.Contain((String) Pins["trustAnchor"]!));
        Assert.That(Audit.VerificationReport.Read(report.Serialize()).EquivalentTo(report));

        foreach (var (pattern, replacement) in new[] {
                     ("\"publication\":\"rno-checkpoint\"",  "\"publication\":\"missing\""),
                     ("\"status\":\"verified\"",             "\"status\":\"missing\""),
                     ("\"evidenceSha256\":\"[0-9a-f]+\"",    "\"evidenceSha256\":null"),
                     ("\"verifierPolicySha256\":\"[0-9a-f]+\"", "\"verifierPolicySha256\":null"),
                     ("\"commitIds\":\\[[^\\]]+\\]",         "\"commitIds\":[]")
                 })
        {
            var changed = new System.Text.RegularExpressions.Regex(pattern).Replace(json, replacement, 1);
            Assert.That(changed, Is.Not.EqualTo(json), pattern);
            Assert.That(() => Audit.VerificationReport.Read(System.Text.Encoding.UTF8.GetBytes(changed)), Throws.Exception, pattern);
        }
    }

    /// <summary>The evidence of a current charging station is no proof of its key at the time of the measurement.</summary>
    [Test]
    public async Task ACurrentProofIsNoHistoricalOne()
        => Assert.That((String?) (await Dimensions(ReadTextFixture(Current), Pins))["keyTrust"], Is.EqualTo("missing"));

    #endregion

}
