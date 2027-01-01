using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using cloud.charging.open.chargy.Audit;
using cloud.charging.open.chargy.Crypto;
using static cloud.charging.open.chargy.tests.LongTerm.LongTermTestKeys;

namespace cloud.charging.open.chargy.tests.LongTerm;

/// <summary>Port of ChargyCore.TS tests/SignatureHistory.tests.ts.</summary>
[TestFixture]
public class SignatureHistoryTests
{
    private static readonly TestKey Producer = Key(3), Clock = Key(4);
    private static readonly Int64 From = Year(2000), Proof = Year(2027), Now = Year(2040);
    private static readonly JObject EV = ChargyLib.ParseJSON(AChargyTests.ReadTextFixture("CTR-EV/full-session-ctr-ev.json"));
    private static readonly DocumentPublicKey[] Pins = EV["electricVehicles"]![0]!["publicKeys"]!.Concat(EV["chargingStations"]![0]!["publicKeys"]!)
        .Select(k => new DocumentPublicKey((String)k["algorithm"]!, k["encodings"]!.Values<String>()!, (String)k["value"]!, k["keyUsage"]!.Values<String>()!) {
            Id = (String?)k["@id"], Subject = (String?)k["subject"], CertificateRole = (String?)k["certificateRole"]
        }).ToArray();
    private static readonly String[] EVKeys = Pins.Select(k => Convert.ToHexStringLower(SHA256.HashData(Convert.FromHexString(k.Value)))).ToArray();
    private static readonly HistoricalBinding[] Bindings = Pins.SelectMany((pin, i) =>
        new[] { "measurement", "confirmation", "clockComparison", "scheduledReading" }.Select(profile => new HistoricalBinding(profile,
            i == 0 ? "electricVehicle" : profile == "scheduledReading" ? "chargingStation" : "stationCountersignature",
            pin.Subject!, EVKeys[i], From, Now))).ToArray();

    private static LongTermPolicy Policy(IEnumerable<String>? ids = null, String? revoked = null, Int64? at = null)
        => new("history", 1,
            new[] { "ES384", "SHA-384", "ECDSA-secp256r1-SHA256", "ECDSA-secp192r1-SHA256", "Ed25519" }.Select(algorithm =>
                new AlgorithmHistory(algorithm, From, null, algorithm.StartsWith("ECDSA", StringComparison.Ordinal) ? Proof + 1 : null)).ToArray(),
            new[] { Producer.Id, Clock.Id }.Concat(ids ?? []).Distinct().Select(keyId =>
                new KeyHistory(keyId, From, Now + 1, revoked == keyId ? at ?? From : null, Now)).ToArray());

    private static LongTermVerificationOptions Base(LongTermPolicy? policy = null, IReadOnlyList<HistoricalBinding>? bindings = null)
        => new(Producer.PublicBytes, Now, policy ?? Policy(), [Clock.Public]) { History = new(bindings ?? []) };

    private static LongTermVerificationOptions Opts => Base(Policy(EVKeys), Bindings) with { EVPublicKeys = Pins };

    private static async Task<Byte[]> ArchiveFiles(IEnumerable<FileInfo> files, IReadOnlyList<DocumentPublicKey>? pins = null,
                                                   MeterTrustPolicy? meterTrust = null, Int64? timestamp = null)
    {
        var vep = await VerificationEvidencePackage.CreateCore(files, ValidationRules.Default, null, Producer.ECDsa!, null, null, meterTrust, pins);
        return EvidenceTimestamps.Append(vep, EvidenceTimestamps.SignRequest(EvidenceTimestamps.CreateRequest(vep), timestamp ?? Proof, Clock.Cose));
    }

    private static Task<Byte[]> Archive(String path, IReadOnlyList<DocumentPublicKey>? pins = null, MeterTrustPolicy? meterTrust = null, Int64? timestamp = null)
        => ArchiveFiles([Fixture(path, path)], pins, meterTrust, timestamp);

    private static Byte[]? ctr;

    [OneTimeSetUp]
    public async Task Setup() => ctr = await Archive("CTR-EV/full-session-ctr-ev.json", Pins);

    private static async Task<JObject> Verify(Byte[] bytes, LongTermVerificationOptions options)
        => (await LongTermVerification.Verify(bytes, options)).ToJSON();

    private static IEnumerable<JToken> Signatures(JObject report) => report["signatures"]!;

    [Test]
    public async Task HistoricalEVReceiptsAndCountersignaturesUsePinnedRolesOriginalBytesAndIndependentKeyHistories()
    {
        var report = await LongTermVerification.Verify(ctr!, Opts);
        var json = report.ToJSON();
        Assert.That((Boolean)json["reproduced"]!, Is.True);
        foreach (var profile in new[] { "measurement", "confirmation", "clockComparison", "scheduledReading" })
        {
            var row = Signatures(json).First(s => (String?)s["profile"] == profile && (String?)s["role"] != "stationCountersignature");
            Assert.That((String?)row["historicalStatus"], Is.EqualTo("supported"), row.ToString());
            Assert.That((String?)row["atEvaluation"]!["algorithm"], Is.EqualTo("forbidden"));
            Assert.That((String?)row["payloadSha256"], Does.Match("^[a-f0-9]{64}$"));
        }
        var counter = Signatures(json).First(s => (String?)s["role"] == "stationCountersignature");
        Assert.That((String?)counter["historicalStatus"], Is.EqualTo("supported"));
        Assert.That((String?)counter["keyId"], Is.EqualTo(EVKeys[1]));
        var revoked = await LongTermVerification.Verify(ctr!, Opts with { Policy = Policy(EVKeys, EVKeys[0]) });
        var revokedCounter = Signatures(revoked.ToJSON()).First(s => (String?)s["role"] == "stationCountersignature");
        Assert.That((String?)revokedCounter["historicalStatus"], Is.EqualTo("rejected"));
        Assert.That((String?)revokedCounter["reason"], Is.EqualTo("primary-rejected"));
        var signed = LongTermVerification.SignReport(report, Producer.Cose);
        Assert.That(LongTermVerification.VerifyReport(signed, report, Producer.Public), Is.True);
        Assert.That(LongTermVerification.VerifyReport(signed, revoked, Producer.Public), Is.False);
        Assert.That(Valid(2, json), Is.True);
    }

    [Test]
    public async Task EVHistoryRejectsAmbiguousWindowsAndNeverAuthorizesAnEmbeddedKeyAlone()
    {
        var noPins = await Verify(ctr!, Opts with { EVPublicKeys = null });
        Assert.That(Signatures(noPins).Any(s => (String?)s["historicalStatus"] == "supported"), Is.False);
        var missing = await Verify(ctr!, Opts with { History = new([]) });
        Assert.That(Signatures(missing).Any(s => (String?)s["historicalStatus"] == "supported"), Is.False);
        await Assert.CatchAsync(() => LongTermVerification.Verify(ctr!, Opts with { History = new([.. Bindings, Bindings[0]]) }));
        var late = await Verify(ctr!, Opts with { Policy = Policy(EVKeys, EVKeys[0], Proof + 1) });
        var row = Signatures(late).First(s => (String?)s["role"] == "electricVehicle");
        Assert.That((String?)row["historicalStatus"], Is.EqualTo("supported"));
        Assert.That((String?)row["atEvaluation"]!["key"], Is.EqualTo("revoked"));
    }

    [Test]
    public async Task LegacyMeterAuthorizationRequiresAScopedBindingInAdditionToTheMathematicalSignature()
    {
        var bytes = await Archive("ALFEN/signed-negative-scale.alfen");
        var report = await Verify(bytes, Base());
        Assert.That(Signatures(report).Count(), Is.EqualTo(2));
        var first = Signatures(report).First();
        Assert.That((String?)first["profile"], Is.EqualTo("Alfen"));
        Assert.That((String?)first["historicalStatus"], Is.EqualTo("unproven"));
        Assert.That((String?)first["role"], Is.EqualTo("meter"));
        var id = (String)first["keyId"]!;
        var binding = new HistoricalBinding((String)first["profile"]!, "meter", (String)first["subject"]!, id, From, Now);
        var accepted = await Verify(bytes, Base(Policy([id]), [binding]));
        Assert.That(Signatures(accepted).Select(s => (String?)s["historicalStatus"]), Is.EqualTo(new[] { "supported", "supported" }));
        Assert.That((Int32)accepted["unassessedReadings"]!, Is.Zero);
        var wrong = await Verify(bytes, Base(Policy([id]), [binding with { Subject = "wrong" }]));
        Assert.That((String?)Signatures(wrong).First()["historicalStatus"], Is.EqualTo("unproven"));
    }

    [Test]
    public async Task WWCPCheckpointQuorumIsRecheckedWithHistoricalKeyAndAlgorithmCutoffs()
    {
        var local = ChargyLib.ParseJSON(AChargyTests.ReadTextFixture("VerificationReport/poi-trust.json"));
        var meterTrust = WWCPVerifier("POISession/historical-session.chargy", local, 0, []);
        var bytes = await Archive("POISession/historical-session.chargy", meterTrust: meterTrust);
        var options = Base() with { MeterTrust = meterTrust };
        var unproven = await Verify(bytes, options);
        Assert.That((String?)unproven["publications"]![0]!["historicalStatus"], Is.EqualTo("unproven"), unproven.ToString());
        var ids = unproven["publications"]!.SelectMany(p => p["candidates"]!.Select(c => (String)c["keyId"]!))
            .Concat(unproven["measurements"]!.Select(m => (String)m["keyId"]!)).ToList();
        var trusted = await Verify(bytes, options with { Policy = Policy(ids) });
        Assert.That((String?)trusted["publications"]![0]!["historicalStatus"], Is.EqualTo("supported"));
        Assert.That(trusted["publications"]![0]!["witnessedBy"]!, Is.Empty);
        var expired = await Verify(bytes, options with { Policy = Policy(ids, ids[0]) });
        Assert.That(trusted["measurements"]!.Select(m => (String?)m["historicalStatus"]), Does.Contain("supported"));
        Assert.That(expired["measurements"]!.Select(m => (String?)m["historicalStatus"]), Does.Contain("rejected"));
        Assert.That((String?)expired["publications"]![0]!["historicalStatus"], Is.EqualTo("rejected"));
    }

    [Test]
    public async Task ARequiredWWCPWitnessCannotBeReplacedByACheckpointOperator()
    {
        const String fixture = "POISession/composite/MLDSA65-ECDSA-P384-SHA512.chargy";
        var composite = ChargyLib.ParseJSON(AChargyTests.ReadTextFixture("POISession/composite/policy.json"));
        var meterTrust = WWCPVerifier(fixture, composite, (Int32)composite["historical"]!["requiredWitnesses"]!, Witnesses(composite));
        var bytes = await Archive(fixture, meterTrust: meterTrust);
        var options = Base() with { MeterTrust = meterTrust };
        var report = await Verify(bytes, options);
        var candidates = report["publications"]!.SelectMany(p => p["candidates"]!).ToArray();
        var witness = candidates.FirstOrDefault(s => (String?)s["role"] == "witness");
        Assert.That(witness, Is.Not.Null);
        var ids = candidates.Select(s => (String)s["keyId"]!).ToArray();
        var ok = await Verify(bytes, options with { Policy = Policy(ids) });
        Assert.That(ok["publications"]![0]!["witnessedBy"]!.Values<String>(), Does.Contain("CHARGY-DEMO-WITNESS"));
        var revoked = await Verify(bytes, options with { Policy = Policy(ids, (String?)witness!["keyId"]) });
        Assert.That((String?)revoked["publications"]![0]!["historicalStatus"], Is.EqualTo("rejected"));
    }

    [Test]
    public async Task GDFHistoryBindsIndependentlyHashedPayloadsAndIgnoresImportedVerificationFields()
    {
        var vector = ChargyLib.ParseJSON(AChargyTests.ReadTextFixture("format-audit/gdf.json"));
        var values = vector["readings"]!.Select(r => new JObject {
            ["timestamp"] = r["timestamp"]!.DeepClone(), ["value"] = r["value"]!.DeepClone(),
            ["signatures"] = new JArray(new JObject { ["r"] = r["r"]!.DeepClone(), ["s"] = r["s"]!.DeepClone() }),
            ["prevSignature"] = "", ["result"] = new JObject { ["status"] = 5, ["keyId"] = "forged" }
        }).ToArray();
        Byte[] Data() => Encoding.UTF8.GetBytes(new JObject {
            ["@id"] = "test", ["@context"] = "https://open.charging.cloud/contexts/CTR+json",
            ["begin"] = values[0]["timestamp"]!.DeepClone(), ["end"] = values[1]["timestamp"]!.DeepClone(),
            ["chargingStations"] = new JArray(new JObject { ["@id"] = "station", ["energyMeters"] = new JArray(new JObject {
                ["@id"] = "METER12345", ["publicKeys"] = new JArray(new JObject { ["algorithm"] = "secp256r1", ["value"] = vector["publicKey"]!.DeepClone() })
            }) }),
            ["chargingSessions"] = new JArray(new JObject {
                ["@id"] = "s", ["@context"] = "https://open.charging.cloud/contexts/SessionSignatureFormats/GDFCrypt01+json",
                ["authorizationStart"] = new JObject { ["@id"] = "ab12", ["timestamp"] = "2023-11-14T22:13:20+00:00" },
                ["measurements"] = new JArray(new JObject {
                    ["name"] = "ENERGY_TOTAL", ["energyMeterId"] = "METER12345", ["obis"] = "0100010800ff",
                    ["unit"] = "Wh", ["unitEncoded"] = 30, ["scale"] = -1, ["values"] = new JArray(values.Select(v => v.DeepClone()))
                })
            })
        }.ToString(Formatting.None));
        var keyId = Convert.ToHexStringLower(SHA256.HashData(Convert.FromHexString((String)vector["publicKey"]!)));
        var options = Base(Policy([keyId]), [new HistoricalBinding("GDFCrypt01", "meter", "METER12345", keyId, From, Proof)]);
        async Task<JObject> Replay() => await Verify(await ArchiveFiles([new FileInfo("gdf.json", Data())]), options);
        var valid = await Replay();
        Assert.That(Signatures(valid).Select(s => (String?)s["payloadSha256"]), Is.EqualTo(vector["readings"]!.Select(r => (String?)r["sha256"])));
        Assert.That((String?)Signatures(valid).First()["historicalStatus"], Is.EqualTo("supported"));
        Assert.That((String?)Signatures(valid).First()["keyId"], Is.EqualTo(keyId));
        values[0]["value"] = "0";
        var altered = await Replay();
        Assert.That(Signatures(altered).Any(s => ((String)s["path"]!).EndsWith("/values/0", StringComparison.Ordinal)), Is.False);
        Assert.That((Int32)altered["unassessedReadings"]!, Is.GreaterThan(0));
    }

    [TestCase("format-audit/edl.xml",                                           "EMHCrypt01")]
    [TestCase("chargeIT/chargeIT-Testdata-02.chargy",                           "EMHCrypt01")]
    [TestCase("chargeIT/bsm/bsm-ws36a-good.json",                               "BSMCrypt01")]
    [TestCase("Mennekes/test1.xml",                                             "Mennekes")]
    [TestCase("EDL40plus/edl40plus-sml-within-safe-xml-container-01.xml",       "EDL_40_P")]
    [TestCase("PCDF/pcdf-valid-session-01.pcdf",                                "PCDF")]
    [TestCase("ChargePoint/Testdata-2020-02/0024b1000002e300_2_123017065_withPublicKey.zip", "ChargePoint")]
    public async Task VendorReplayDistinguishesIndividualReadingsFromASignedChargePointSession(String file, String profile)
    {
        var report = await Verify(await Archive(file), Base());
        var first = Signatures(report).FirstOrDefault();
        Assert.That(first, Is.Not.Null, report.ToString());
        Assert.That((String?)first!["profile"], Is.EqualTo(profile));
        Assert.That((String?)first["role"], Is.EqualTo(profile == "ChargePoint" ? "stationSession" : "meter"));
        Assert.That((String?)first["historicalStatus"], Is.EqualTo("unproven"));
        Assert.That((String?)first["reason"], Is.EqualTo("incomplete-history"));
        Assert.That((String?)first["keyId"], Does.Match("^[a-f0-9]{64}$"));
    }

    [Test]
    public async Task EventTimeExclusiveAuthorizationEndAndArchiveChronologyAreEvaluatedSeparately()
    {
        var early = await Archive("CTR-EV/full-session-ctr-ev.json", Pins, timestamp: Year(2020));
        var conflict = await Verify(early, Opts);
        Assert.That((String?)Signatures(conflict).First()["historicalStatus"], Is.EqualTo("chronologyConflict"));
        var at = (Int64)Signatures(conflict).First()["atEvent"]!["at"]!;
        var boundary = await Verify(ctr!, Opts with { History = new(Bindings.Select(b => b with { ValidUntil = at }).ToArray()) });
        Assert.That((String?)Signatures(boundary).First()["historicalStatus"], Is.EqualTo("unproven"));
        Assert.That((String?)Signatures(boundary).First()["reason"], Is.EqualTo("missing-binding"));
        await Assert.CatchAsync(() => LongTermVerification.Verify(ctr!, Opts with { History = new([Bindings[0] with { KeyId = "" }]) }));
    }

    [Test]
    public async Task AModifiedChargePointWrapperCannotChooseTheValidityWindowOfASignedSession()
    {
        var doc = ChargyLib.ParseJSON(AChargyTests.ReadTextFixture("ChargePoint/Testdata-2020-02/0024b1000002e300_2.chargy"));
        async Task<JObject> Replay() => await Verify(await ArchiveFiles([new FileInfo("cp.chargy", Encoding.UTF8.GetBytes(doc.ToString(Formatting.None)))]), Base());
        Assert.That((Int64?)Signatures(await Replay()).First()["atEvent"]!["at"], Is.EqualTo(1581772802000));
        foreach (var end in new[] { "2020-02-15T13:20:01Z", "2020-02-30T00:00:00Z", "2020-02-15T13:20:02" })
        {
            doc["chargingSessions"]![0]!["end"] = end;
            var first = Signatures(await Replay()).First();
            Assert.That(first["atEvent"]!.Type, Is.EqualTo(JTokenType.Null), end);
            Assert.That((String?)first["reason"], Is.EqualTo("missing-time"), end);
            Assert.That((String?)first["historicalStatus"], Is.EqualTo("unproven"), end);
        }
    }

    [Test]
    public async Task EVHistoryDistinguishesFailedSignaturesUnknownKeysMissingProofsAndStaleKeyStatus()
    {
        var raw = EV.ToString(Formatting.None);
        async Task<JObject> Replay(String json) => await Verify(await ArchiveFiles([new FileInfo("ev.json", Encoding.UTF8.GetBytes(json))], Pins), Opts);
        Assert.That(raw, Does.Contain("48000.000"));
        var altered = await Replay(raw.Replace("48000.000", "48001.000"));
        Assert.That(Signatures(altered).Any(s => (String?)s["reason"] == "signature-failed"), Is.True);
        Assert.That(raw, Does.Contain("\"keyId\":\"urn:key:ev:fixture:1\""));
        var unknown = await Replay(raw.Replace("\"keyId\":\"urn:key:ev:fixture:1\"", "\"keyId\":\"unavailable\""));
        Assert.That((String?)Signatures(unknown).First(s => (String?)s["signature"] == "unknownPublicKey")["historicalStatus"], Is.EqualTo("unproven"));
        var bare = await VerificationEvidencePackage.CreateCore([new FileInfo("ev.json", Encoding.UTF8.GetBytes(raw))], ValidationRules.Default,
            null, Producer.ECDsa!, null, null, null, Pins);
        Assert.That((String?)Signatures(await Verify(bare, Opts)).First()["reason"], Is.EqualTo("missing-proof"));
        var stale = await Verify(ctr!, Opts with { Policy = Opts.Policy with {
            Keys = Opts.Policy.Keys.Select(k => k.KeyId == EVKeys[0] ? k with { CheckedThrough = Proof - 1 } : k).ToArray() } });
        var vehicle = Signatures(stale).First(s => (String?)s["role"] == "electricVehicle");
        Assert.That((String?)vehicle["historicalStatus"], Is.EqualTo("unproven"));
        Assert.That((String?)vehicle["atProof"]!["key"], Is.EqualTo("stale"));
        Assert.That((String?)Signatures(stale).First(s => (String?)s["role"] == "stationCountersignature")["reason"], Is.EqualTo("primary-unproven"));
        var error = await Assert.CatchAsync(() => LongTermVerification.Verify(ctr!, Opts with { History = new(null!) }));
        Assert.That(error!.Message, Does.Contain("Missing historical bindings"));
    }

    /// <summary>
    /// The messages of the control pilot are part of the history, under the path the
    /// report gives them (audit/tests.rs of ChargyCore.RS).
    /// </summary>
    [Test]
    public async Task TheHistoryContainsTheMessagesOfTheControlPilot()
    {
        var document = ChargyLib.ParseJSON(AChargyTests.ReadTextFixture("CTR-EV/dual-ctr-vehicle.json"));
        var session  = document["chargingSessions"]![0]!;
        session["legallyRelevantLogMessages"] = new JArray(
            new JObject { ["code"] = "OTHER" },
            new JObject { ["code"] = "CP_STATE_CHANGED", ["data"] = new JObject { ["issuerRole"] = "electricVehicle" }, ["signatures"] = session["evConfirmations"]![0]!["signatures"]!.DeepClone() });
        var bytes  = await ArchiveFiles([new FileInfo("vehicle.json", System.Text.Encoding.UTF8.GetBytes(document.ToString()), "application/json")]);
        var report = await Verify(bytes, Base());
        var row    = Signatures(report).Single(signature => (String?)signature["path"] == "/controlPilotResult/events/0/signatures/0");
        Assert.That((String?)row["role"], Is.EqualTo("electricVehicle"));
        Assert.That((String?)row["historicalStatus"], Is.Not.EqualTo("supported"));
    }
}
