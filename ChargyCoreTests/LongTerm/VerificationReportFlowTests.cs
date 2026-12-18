using System.Globalization;
using Newtonsoft.Json.Linq;
using org.GraphDefined.Vanaheimr.COSE;
using cloud.charging.open.chargy.Audit;
using static cloud.charging.open.chargy.tests.LongTerm.LongTermTestKeys;

namespace cloud.charging.open.chargy.tests.LongTerm;

/// <summary>
/// The cross-implementation fixtures of ChargyCore.TS tests/fixtures/VerificationReportFlow: every package and chain
/// must give the outcomes upstream recorded in expected.json, computed here by this port as an independent replay
/// implementation. The reports in them name the TS software, which this port compares like every other field.
/// </summary>
[TestFixture]
public class VerificationReportFlowTests
{
    private const String Directory = "VerificationReportFlow/";
    private static readonly JObject Expected = ChargyLib.ParseJSON(AChargyTests.ReadTextFixture(Directory + "expected.json"));
    private static readonly JObject Keys = ChargyLib.ParseJSON(AChargyTests.ReadTextFixture(Directory + "keys.json"));
    private static readonly MeterTrustPolicy MeterTrust = HistoricalKeyPolicy(out _);
    private static readonly EvidencePackageTrust Unsigned = new(AllowUnsigned: true);

    private static COSEKey PublicKey(JToken entry)
    {
        var key = COSEKey.Parse(Convert.FromHexString((String)entry["coseKey"]!));
        Assert.That(EvidenceCose.KeyId(key), Is.EqualTo((String?)entry["keyId"]));
        return key;
    }

    private static LongTermVerificationOptions TimeOptions()
    {
        var policy = Keys["longTermPolicy"]!;
        var quorum = Keys["timeQuorum"]!;
        return new LongTermVerificationOptions(null, DateTimeOffset.Parse((String)Keys["evaluatedAt"]!, CultureInfo.InvariantCulture).ToUnixTimeMilliseconds(),
            new LongTermPolicy((String)policy["id"]!, (Int64)policy["version"]!,
                policy["algorithms"]!.Select(a => new AlgorithmHistory((String)a["algorithm"]!, (Int64)a["validFrom"]!,
                    (Int64?)a["deprecatedFrom"], (Int64?)a["forbiddenFrom"])).ToArray(),
                policy["keys"]!.Select(k => new KeyHistory((String)k["keyId"]!, (Int64)k["validFrom"]!, (Int64)k["validUntil"]!,
                    (Int64?)k["revokedFrom"], (Int64)k["checkedThrough"]!)).ToArray()),
            Keys["timeAuthorities"]!.Select(PublicKey).ToArray()) {
            AllowUnsigned = true, MeterTrust = MeterTrust, History = new([]),
            TimeQuorum = new((Int32)quorum["required"]!, (Int64)quorum["maxUncertaintyMs"]!,
                quorum["authorities"]!.Select(a => new TimeAuthorityPin((String)a["keyId"]!, (String)a["holder"]!)).ToArray())
        };
    }

    private static String? Iso(Int64? time)
        => time is null ? null : DateTimeOffset.FromUnixTimeMilliseconds(time.Value).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    // The packaged reports name the TS software and the replayed ones this port: compare without software.
    private static IEnumerable<String> WithoutSoftware(IEnumerable<String> differences)
        => differences.Where(d => d != "/software" && !d.StartsWith("/software/", StringComparison.Ordinal));

    private static async Task<JObject> Step1(Byte[] bytes)
    {
        try
        {
            var opened = VerificationEvidencePackage.Open(bytes, Unsigned);
            var replay = await VerificationEvidencePackage.Reproduce(bytes, Unsigned, new EvidenceReplayOptions { MeterTrust = MeterTrust });
            var report = opened.Report.ToJSON();
            return new JObject {
                ["opens"] = true, ["manifestSignature"] = opened.ManifestSignature, ["createdAt"] = report["createdAt"],
                ["software"] = report["software"], ["application"] = opened.Application?["application"] ?? JValue.CreateNull(),
                ["buildDigest"] = opened.Application is null ? null : ApplicationIdentity.BuildDigest((JArray)opened.Application["artifacts"]!),
                ["replay"] = new JObject { ["findingsMatch"] = replay.FindingsMatch, ["policyMatches"] = replay.PolicyMatches,
                                           ["differences"] = new JArray(WithoutSoftware(replay.Differences)) }
            };
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException or NotSupportedException)
        {
            return new JObject { ["opens"] = false, ["error"] = error.Message };
        }
    }

    private static async Task<JObject> Step2(Byte[] bytes)
    {
        try
        {
            var endorsements = EvidenceEndorsements.Verify(bytes, [new EndorserTrust("service", PublicKey(Keys["service"]!))]).Endorsements;
            var time = (await LongTermVerification.Verify(bytes, TimeOptions())).ToJSON();
            var original = TimeRounds.ExtractOriginalEvidencePackage(bytes);
            var packaged = VerificationEvidencePackage.Open(original, Unsigned).Report;
            // reproduced = reportMatches && policyMatches, as upstream. The packaged report names ChargyCore.TS and the
            // replayed one ChargyCore.NET, so this port never reproduces it byte for byte, by design; the answer across
            // implementations is findingsMatch. Upstream, replaying its own report, records reproduced: true here.
            var replay = await VerificationEvidencePackage.Reproduce(original, Unsigned, new EvidenceReplayOptions { MeterTrust = MeterTrust });
            Assert.That((Boolean)time["reportMatches"]!, Is.False);
            Assert.That((Boolean)time["reproduced"]!, Is.False);
            Assert.That((Boolean)time["policyMatches"]!, Is.EqualTo(replay.PolicyMatches));
            return new JObject {
                ["opens"] = true,
                ["endorsements"] = new JArray(endorsements.Select(e => {
                    var check = e.Claim["applicationCheck"] as JObject;
                    return new JObject {
                        ["role"] = e.Claim["role"], ["signature"] = e.Signature, ["statement"] = e.Claim["statement"],
                        ["authority"] = e.Claim["authority"], ["findingsMatch"] = e.Claim["replay"]?["findingsMatch"] ?? JValue.CreateNull(),
                        ["applicationCheck"] = check?["result"] ?? JValue.CreateNull(),
                        ["release"] = check?["release"] is JObject release ? (String)release["name"]! + " " + (String)release["version"]! : null,
                        ["releaseReference"] = check?["reference"] ?? JValue.CreateNull(),
                        ["coveringTimeRounds"] = new JArray(e.CoveringTimeRounds),
                        ["differences"] = e.Report is null ? JValue.CreateNull()
                                          : new JArray(WithoutSoftware(VerificationEvidencePackage.Differences(packaged, e.Report).Differences))
                    };
                })),
                ["time"] = new JObject { ["context"] = time["@context"], ["manifest"] = time["manifest"], ["reproduced"] = (Boolean)time["policyMatches"]! && replay.FindingsMatch /* see above */,
                                         ["preservation"] = time["preservation"], ["firstProvenAt"] = Iso((Int64?)time["firstProvenAt"]) }
            };
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException or NotSupportedException)
        {
            return new JObject { ["opens"] = false, ["error"] = error.Message };
        }
    }

    private static readonly String[] Steps1 = ["step1-export.vep", "step1-deviating.vep", "step1-tampered.vep"];
    private static readonly String[] Steps2 = ["step2-endorsed.vepl", "step2-refused.vepl", "step2-unknown-service.vepl", "step2-wrong-package.vepl"];

    [TestCaseSource(nameof(Steps1))]
    public async Task ExportAndReloadGiveUpstreamsOutcome(String name)
    {
        var actual = await Step1(AChargyTests.ReadBinaryFixture(Directory + name));
        Assert.That(JToken.DeepEquals(actual, Expected[name]), Is.True, actual.ToString());
    }

    [TestCaseSource(nameof(Steps2))]
    public async Task ServiceAnswerGivesUpstreamsOutcome(String name)
    {
        var actual = await Step2(AChargyTests.ReadBinaryFixture(Directory + name));
        Assert.That(JToken.DeepEquals(actual, Expected[name]), Is.True, actual.ToString());
    }

    [Test]
    public void TheKeysAreUpstreamsTestKeys()
    {
        Assert.That(EvidenceCose.KeyId(PublicKey(Keys["service"]!)), Is.EqualTo(Key(10).Id));
        Assert.That(EvidenceCose.KeyId(PublicKey(Keys["unknownService"]!)), Is.EqualTo(Key(12).Id));
        Assert.That(EvidenceCose.KeyId(PublicKey(Keys["timeAuthorities"]![0]!)), Is.EqualTo(Key(4).Id));
    }
}
