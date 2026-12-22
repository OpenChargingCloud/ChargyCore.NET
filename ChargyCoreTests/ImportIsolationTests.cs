using Newtonsoft.Json.Linq;
using cloud.charging.open.chargy.EV;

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
}
