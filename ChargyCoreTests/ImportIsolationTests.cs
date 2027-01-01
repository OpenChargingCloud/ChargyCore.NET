using System.Formats.Tar;
using System.IO.Compression;
using System.Text;
using Newtonsoft.Json.Linq;
using cloud.charging.open.chargy.EV;
using cloud.charging.open.chargy.tests.Formats;

namespace cloud.charging.open.chargy.tests;

[TestFixture]
public class ImportIsolationTests : AChargyTests
{
    [TestCase("POISession/completed-session-with-evse-proof.chargy", "chargeIT/chargeIT-Testdata-02.chargy")]
    [TestCase("CTR-EV/dual-ctr-station.json", "CTR-EV/dual-ctr-vehicle.json")]
    public async Task OriginalBytesAndSessionsSurviveBothOrders(String a, String b)
    {
        foreach (var files in new[] { new[] { a, b }, new[] { b, a } })
        {
            var combined = (ChargeTransparencyRecord) await VerifyFixtures(files);
            Assert.That(combined.Originals.Select(o => o.Name), Is.EqualTo(files));
            foreach (var item in combined.Originals)
            {
                var single = ((ChargeTransparencyRecord) await VerifyFixtures([item.Name])).Originals.Single();
                Assert.That(item.GetBytes(), Is.EqualTo(ReadBinaryFixture(item.Name)));
                Assert.That(item.Pipeline, Is.EqualTo(single.Pipeline));
                Assert.That(item.Keys.Select(k => k.Source), Is.EqualTo(single.Keys.Select(k => k.Source)));
                Assert.That(item.Sessions.Select(s => s.VerificationResult?.Status),
                            Is.EqualTo(single.Sessions.Select(s => s.VerificationResult?.Status)));
                Assert.That(item.Sessions.Select(s => s.EVVerificationResult?.Status),
                            Is.EqualTo(single.Sessions.Select(s => s.EVVerificationResult?.Status)));
            }
        }
    }

    [Test]
    public void ConflictingEvseCannotInheritStationSignature()
    {
        var station = ChargyLib.ParseJSON(ReadTextFixture("CTR-EV/dual-ctr-station.json"));
        var car = ChargyLib.ParseJSON(ReadTextFixture("CTR-EV/dual-ctr-vehicle.json"));
        car["chargingSessions"]![0]!["EVSEId"] = "other";
        station["signatures"] = new JArray(new JObject());
        var result = EVDualCTRMerge.ReconcileDualCTRs(station, car);
        Assert.That(result.MergedCTR.Property("signatures"), Is.Null);
        Assert.That(result.Station.Document.Signatures, Has.Count.EqualTo(1));
        Assert.That(result.SessionComparisons[0].Findings.Select(f => f.Code), Does.Contain("DUAL_CTR_SESSION_IDENTITY_CONFLICT"));
    }

    /// <summary>ChargyCore.TS 0.27.0: the deepest allowed archive changes nothing, and one import does not use up the depth of the next.</summary>
    [Test]
    public async Task ArchivesAtTheDepthLimitChangeNothing()
    {
        const String name = "signed-negative-scale.alfen";
        static FileInfo Pack(FileInfo file)
        {
            using var output = new MemoryStream();
            using (var gzip = new System.IO.Compression.GZipStream(output, System.IO.Compression.CompressionLevel.Fastest))
                gzip.Write(file.Data.Span);
            return new(file.Name+".gz", output.ToArray());
        }
        var plain  = new FileInfo(name, ReadBinaryFixture("ALFEN/"+name));
        var nested = plain;
        for (var depth = 0; depth < cloud.charging.open.chargy.IO.ArchiveReader.MaxArchiveNestingDepth; depth++) nested = Pack(nested);

        Assert.That(await Verify([ Pack(nested) ]), Is.Not.InstanceOf<ChargeTransparencyRecord>());
        var record = (ChargeTransparencyRecord) await Verify([ nested ]);
        Assert.That(record.Originals.Single().Name,       Is.EqualTo(name));
        Assert.That(record.Originals.Single().GetBytes(), Is.EqualTo(plain.Data.ToArray()));
        Assert.That(record.ChargingSessions.Single().Dimensions?.Signature, Is.EqualTo("valid"));

        var expected = (await Audit.VerificationReport.Create([ plain  ], ValidationRules.Default)).ToJSON()["sessions"];
        var actual   = (await Audit.VerificationReport.Create([ nested ], ValidationRules.Default)).ToJSON()["sessions"];
        Assert.That(JToken.DeepEquals(actual, expected));
    }

    /// <summary>ChargyCore.TS 0.27.0: a broken file is reported next to the verified one.</summary>
    [Test]
    public async Task ABrokenFileStaysNextToItsVerifiedSibling()
    {
        var broken = new FileInfo("broken.json", "{\"@context\":}"u8.ToArray(), "application/json");
        const String valid = "CTR-EV/dual-ctr-station.json";
        var record = (ChargeTransparencyRecord) await Verify([ broken, new(valid, ReadBinaryFixture(valid), "application/json") ]);
        var single = (ChargeTransparencyRecord) await VerifyFixtures([ valid ]);
        Assert.That(record.InvalidDataSets.Single().FileInfo.Name,                                           Is.EqualTo("broken.json"));
        Assert.That((record.InvalidDataSets.Single().Result as SessionCryptoResult)?.Status,                                 Is.EqualTo(SessionVerificationResult.InvalidSessionFormat));
        Assert.That(record.ChargingSessions.Select(session => session.VerificationResult?.Status), Is.EqualTo(single.ChargingSessions.Select(session => session.VerificationResult?.Status)));
        Assert.That(await Verify([ broken ]),                                                       Is.Not.InstanceOf<ChargeTransparencyRecord>());
    }

    /// <summary>A changed display is a matter of the signature, not of the completeness of the series.</summary>
    [Test]
    public async Task AChangedOCMFDisplayKeepsItsTransactionMarkers()
    {
        var document = ChargyLib.ParseJSONWithoutDuplicateKeys(ReadTextFixture("DCC/hpc-connector-degradation/session.json"));
        document["chargingSessions"]![0]!["measurements"]![0]!["values"]![1]!["value"] = "1";
        var record  = (ChargeTransparencyRecord) await Verify([ new("session.json", System.Text.Encoding.UTF8.GetBytes(document.ToString()), "application/json") ]);
        var session = record.ChargingSessions.Single();
        Assert.That(session.Dimensions?.Signature,    Is.Not.EqualTo("valid"));
        Assert.That(session.Dimensions?.Completeness, Is.EqualTo("complete"));
    }

    /// <summary>A "tar.gz" with the given files. The containers of these tests reuse every file name on purpose.</summary>
    internal static FileInfo TarGz(String Name, params FileInfo[] Files)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true))
        using (var tar  = new TarWriter(gzip, TarEntryFormat.Ustar))
            foreach (var file in Files)
                tar.WriteEntry(new UstarTarEntry(TarEntryType.RegularFile, file.Name) { DataStream = new MemoryStream(file.Data.ToArray()) });
        return new(Name, output.ToArray());
    }

    private static readonly FileInfo Document   = new("meter.ocmf",          ReadBinaryFixture("OCMF/OCMF-Testdata-01.ocmf"));
    private static readonly FileInfo RightKey   = new("meter_publicKey.txt", ReadBinaryFixture("OCMF/OCMF-Testdata-01_publicKey.txt"));
    private static readonly FileInfo ForeignKey = new("meter_publicKey.txt", Encoding.UTF8.GetBytes(OCMFTestSigner.PublicKeyHEX(OCMFTestSigner.NewKeyPair("secp256r1"))));

    private static async Task<JArray> Sessions(params FileInfo[] Files)
        => (JArray) (await Audit.VerificationReport.Create(Files, ValidationRules.Default)).ToJSON()["sessions"]!;

    /// <summary>tests/ImportIsolation.tests.ts:158, first half: each archive is verified with its own key.</summary>
    [Test]
    public async Task DetachedOCMFKeysStayWithinTheirArchive()
    {
        var good = (await Sessions(Document, RightKey)).  Single();
        var bad  = (await Sessions(Document, ForeignKey)).Single();
        Assert.That((String?) good["dimensions"]!["signature"], Is.EqualTo("valid"));
        Assert.That((String?) bad ["dimensions"]!["signature"], Is.EqualTo("invalid"));

        var a = TarGz("a.tar.gz", Document, RightKey);
        var b = TarGz("b.tar.gz", Document, ForeignKey);
        Assert.That((await Sessions(a, b)).ToString(), Is.EqualTo(new JArray(good, bad).ToString()));
        Assert.That((await Sessions(b, a)).ToString(), Is.EqualTo(new JArray(bad, good).ToString()));
    }

    /// <summary>tests/ImportIsolation.tests.ts:158, second half: two keys with the same name, and none of them is believed.</summary>
    [Test]
    public async Task TwoDetachedKeysWithTheSameNameAreAmbiguousInEitherOrder()
    {
        foreach (var keys in new[] { new[] { RightKey, ForeignKey }, [ ForeignKey, RightKey ] })
            foreach (var files in new[] { new[] { Document, keys[0], keys[1] }, [ TarGz("a.tar.gz", Document, keys[0], keys[1]) ] })
            {
                var session = (await Sessions(files)).Single();
                Assert.That(session["errorCodes"]!.Values<String>(),        Does.Contain("AMBIGUOUS_EXTERNAL_KEY"));
                Assert.That((String?) session["dimensions"]!["signature"],  Is.Not.EqualTo("valid"));

                var record = (ChargeTransparencyRecord) await Verify(files);
                var error  = record.ChargingSessions.Single().VerificationResult!.Errors.Single(item => item.Code == "AMBIGUOUS_EXTERNAL_KEY");
                Assert.That(error.Level,              Is.EqualTo(SeverityLevel.High));
                Assert.That(error.Message.ToString(), Does.Contain("Conflicting detached public keys"));
            }

        // The same key twice contradicts nothing.
        var upper = new FileInfo(RightKey.Name, Encoding.UTF8.GetBytes(RightKey.AsText().ToUpperInvariant()));
        var twice = (await Sessions(Document, RightKey, upper)).Single();
        Assert.That(twice["errorCodes"], Is.Empty);
        Assert.That((String?) twice["dimensions"]!["signature"], Is.EqualTo("valid"));
    }

    /// <summary>A key beside an archive, or in another one, is not a key of the documents within.</summary>
    [Test]
    public async Task AKeyOutsideTheArchiveDoesNotReachItsDocuments()
    {
        var other = new FileInfo("note.txt", "x"u8.ToArray());
        foreach (var files in new[] {
                                  new[] { TarGz("a.tar.gz", Document, other), RightKey },
                                  [ Document, TarGz("a.tar.gz", RightKey, other) ],
                                  [ TarGz("a.tar.gz", Document, other), TarGz("b.tar.gz", RightKey, other) ]
                              })
        {
            var session = (await Sessions(files)).Single();
            Assert.That((String?) session["dimensions"]!["publicKey"], Is.EqualTo("missing"));
            Assert.That((String?) session["dimensions"]!["signature"], Is.EqualTo("not-evaluated"));
        }

        // A plain ".gz" is one file, not a container of several.
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Fastest)) gzip.Write(Document.Data.Span);
        Assert.That((String?) (await Sessions(new("meter.ocmf.gz", output.ToArray()), RightKey)).Single()["dimensions"]!["signature"], Is.EqualTo("valid"));
    }

    /// <summary>The same for ChargePoint, whose keys are found by the EVSE they name.</summary>
    [Test]
    public async Task DetachedChargePointKeysStayWithinTheirArchive()
    {
        const String directory = "ChargePoint/Testdata-2020-02/";
        static FileInfo Fixture(String Name) => new(Name, ReadBinaryFixture(directory + Name));
        var payload  = Fixture("0024b1000002e300_2_123017065_payload.tar.bz2");
        var right    = Fixture("0024b1000002e300_2.pem");
        var json     = ChargyLib.ParseJSON(ReadTextFixture(directory + "0024b1000002e300_2-publicKey_minimal.chargy"));
        json["value"] = OCMFTestSigner.PublicKeyHEX(OCMFTestSigner.NewKeyPair("secp224k1"))[^114..];
        var foreign  = new FileInfo("other.chargy", Encoding.UTF8.GetBytes(json.ToString()));

        var a = TarGz("a.tar.gz", payload, right);
        var b = TarGz("b.tar.gz", payload, foreign);
        static IEnumerable<String?> Status(JArray sessions) => sessions.Select(session => (String?) session["status"]);
        Assert.That(Status(await Sessions(a, b)), Is.EqualTo(new[] { "ValidSignature",   "InvalidSignature" }));
        Assert.That(Status(await Sessions(b, a)), Is.EqualTo(new[] { "InvalidSignature", "ValidSignature"   }));

        // Both keys are still listed, for display.
        var record = (ChargeTransparencyRecord) await Verify([ a, b ]);
        Assert.That(record.PublicKeys.Select(key => key.Value).Distinct().Count(), Is.EqualTo(2));
    }

    #region Records with keys of their own

    /// <summary>tests/ImportIsolation.tests.ts:253: how a record derives its key ids is a matter of this record only.</summary>
    [TestCase("hex")]
    [TestCase("base64")]
    [TestCase("explicit")]
    public async Task EachRecordKeepsItsOwnKeyIds(String Neighbour)
    {
        using var key1 = InvariantTests.NewKey();
        using var key2 = InvariantTests.NewKey();
        var a      = InvariantTests.Signed("a", key1, 1000, "base64");
        var b      = InvariantTests.Signed("b", key2, 1000, Neighbour);
        var alone  = (await Sessions(InvariantTests.Files(a))).Single();
        Assert.That(InvariantTests.StatusOf((await InvariantTests.Verdicts(a))["a"]), Is.EqualTo("allValid"));

        foreach (var pair in new[] { new[] { a, b }, [ b, a ] })
            Assert.That((await Sessions(InvariantTests.Files(pair))).Single(session => (String?) session["id"] == "a").ToString(), Is.EqualTo(alone.ToString()));
    }

    /// <summary>tests/ImportIsolation.tests.ts:277: two issuers may use the same name for different keys.</summary>
    [Test]
    public async Task IndependentRecordsMayUseOneKeyIdForDifferentKeys()
    {
        using var key1 = InvariantTests.NewKey();
        using var key2 = InvariantTests.NewKey();
        var a = InvariantTests.Signed("a", key1, 1000);
        var b = InvariantTests.Signed("b", key2, 2000);
        Assert.That((String?) a["electricVehicles"]![0]!["publicKeys"]![0]!["@id"], Is.EqualTo((String?) b["electricVehicles"]![0]!["publicKeys"]![0]!["@id"]));

        foreach (var pair in new[] { new[] { a, b }, [ b, a ] })
        {
            var record = (ChargeTransparencyRecord) await Verify(InvariantTests.Files(pair));
            foreach (var session in record.ChargingSessions)
            {
                var reading = session.EVVerificationResult!.EVMeasurementResults.Single().ValueResults.Single();
                Assert.That(InvariantTests.StatusOf(reading.SignatureVerification.ToJSON()), Is.EqualTo("allValid"));
                Assert.That(reading.Findings.Select(finding => finding.Code), Does.Not.Contain("EV_SIGNATURE_AMBIGUOUS_KEY"));
            }
        }

        // Within one record the same two keys contradict each other.
        ((JArray) a["electricVehicles"]![0]!["publicKeys"]!).Add(b["electricVehicles"]![0]!["publicKeys"]![0]!.DeepClone());
        Assert.That((String?) (await InvariantTests.Verdicts(a))["a"]["signatures"]![0]!["status"], Is.EqualTo("ambiguousPublicKey"));
    }

    /// <summary>tests/ImportIsolation.tests.ts:298.</summary>
    [Test]
    public async Task ABrokenFileDoesNotSuppressItsNeighbour()
    {
        using var key = InvariantTests.NewKey();
        var a      = InvariantTests.Files(InvariantTests.Signed("a", key, 1000, "base64")).Single();
        var broken = InvariantTests.Files(InvariantTests.Signed("broken", key, 1000)).Single();
        broken     = new FileInfo(broken.Name, broken.Data.ToArray()[..^1], broken.Type);
        var alone  = await Sessions([ a ]);

        foreach (var pair in new[] { new[] { a, broken }, [ broken, a ] })
        {
            var report = (await Audit.VerificationReport.Create(pair, ValidationRules.Default)).ToJSON();
            Assert.That(report["sessions"]!.ToString(),           Is.EqualTo(alone.ToString()));
            Assert.That((Int32) report["invalidDataSetCount"]!,   Is.EqualTo(1));
        }
    }

    /// <summary>tests/ImportIsolation.tests.ts:178: nobody who was handed the original can change it.</summary>
    [Test]
    public async Task TheOriginalBytesCannotBeChangedByTheirReader()
    {
        using var key = InvariantTests.NewKey();
        var files    = InvariantTests.Files(InvariantTests.Signed("a", key, 1000, "base64"), InvariantTests.Signed("b", key, 1000, "hex"));
        var expected = files[0].Data.ToArray();
        var record   = (ChargeTransparencyRecord) await Verify(files);
        var original = record.Originals[0];

        Assert.That(original.Name,                                    Is.EqualTo("a.json"));
        Assert.That(original.Sessions.Select(session => session.Id),  Is.EqualTo(new[] { "a" }));
        Assert.That(original.GetBytes(),                              Is.EqualTo(expected));
        Array.Clear(original.GetBytes());
        Assert.That(original.GetBytes(),                              Is.EqualTo(expected));
        Assert.That(original.Pipeline,                                Is.Not.EqualTo(record.Originals[1].Pipeline));
    }

    /// <summary>
    /// tests/ImportIsolation.tests.ts:73: a meter is found wherever a record describes
    /// it. An EVSE directly below an operator is no place for a meter in this port.
    /// </summary>
    [Test]
    public async Task MetersAreFoundInEveryPlaceOfARecord()
    {
        static JObject EVSE   (String id) => new() { ["@id"] = id, ["energyMeters"]     = new JArray(new JObject { ["@id"] = "m-" + id }) };
        static JObject Station(String id) => new() { ["@id"] = id, ["EVSEs"]            = new JArray(EVSE(id)) };
        static JObject Pool   (String id) => new() { ["@id"] = id, ["chargingStations"] = new JArray(Station(id)) };

        using var key = InvariantTests.NewKey();
        var json = InvariantTests.Signed("hierarchy", key, 1000);
        json["chargingStationOperators"] = new JArray(new JObject { ["@id"] = "operator", ["chargingPools"]    = new JArray(Pool("operator-pool")),
                                                                                          ["chargingStations"] = new JArray(Station("operator-station")) });
        json["chargingPools"]            = new JArray(Pool("pool"));
        json["chargingStations"]         = new JArray(Station("station"), new JObject { ["@id"] = "direct", ["energyMeters"] = new JArray(new JObject { ["@id"] = "meter" }) });

        var record = (ChargeTransparencyRecord) await Verify(InvariantTests.Files(json));
        var index  = cloud.charging.open.chargy.Formats.EnergyMeterIndex.Of(record);

        foreach (var id in new[] { "m-operator-pool", "m-operator-station", "m-pool", "m-station", "meter" })
            Assert.That(index.Get(id)?.Id, Is.EqualTo(id));
        Assert.That(index.Get("unknown"),       Is.Null);
        Assert.That(index.ConflictingMeterIds,  Is.Empty);

        // Another description of the same meter with another key makes it unusable, in whatever place it is.
        index.Add(new EnergyMeter("m-pool", PublicKeys: PublicKeyList.Parse(new JArray(new JObject { ["algorithm"] = "secp256r1", ["value"] = "0401" }))));
        Assert.That(index.Get("m-pool")?.PublicKeys, Has.Count.EqualTo(1));
        index.Add(new EnergyMeter("m-pool", PublicKeys: PublicKeyList.Parse(new JArray(new JObject { ["algorithm"] = "secp256r1", ["value"] = "0402" }))));
        Assert.That(index.Get("m-pool"),        Is.Null);
        Assert.That(index.ConflictingMeterIds,  Is.EqualTo(new[] { "m-pool" }));
    }

    #endregion
}
