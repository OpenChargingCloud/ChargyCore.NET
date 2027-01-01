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

using org.GraphDefined.Vanaheimr.Illias;

using cloud.charging.open.chargy.Audit;

using Report = cloud.charging.open.chargy.Audit.VerificationReport;

#endregion

namespace cloud.charging.open.chargy.tests
{

    /// <summary>
    /// What a verification report states about its input, and which stored or signed
    /// reports are refused.
    ///
    /// Ported from upstream's VerificationReport.tests.ts.
    /// </summary>
    [TestFixture]
    public class OfflineReportTests : AChargyTests
    {

        #region (private) Data and helpers

        private const String Name = "completed-session-with-evse-proof.chargy";

        private static Byte[] Data => ReadBinaryFixture("POISession/" + Name);

        private static String SHA(Byte[] Bytes)
            => Convert.ToHexStringLower(SHA256.HashData(Bytes));

        private static String SHA(String Text)
            => SHA(Encoding.UTF8.GetBytes(Text));

        private static Task<Report> Create(params FileInfo[] Files)
            => Report.Create(Files, ValidationRules.Default);

        #endregion


        #region TheReportDescribesExactlyTheBytesItWasGiven()

        /// <summary>
        /// The caller may reuse its buffer right after the call.
        /// </summary>
        [Test]
        public async Task TheReportDescribesExactlyTheBytesItWasGiven()
        {

            var rules    = TotalEnergyRule(">", "10", "kWh");
            var data     = Data;
            var pending  = Report.Create([ new FileInfo("D:\\private\\" + Name, data) ], rules, DateTimeOffset.Parse("2026-11-02T10:00:00Z"));
            Array.Clear(data);

            var report   = await pending;
            var json     = report.ToJSON();
            var session  = json["sessions"]!.Single();
            var series   = session["measurements"]![0]!;
            var source   = ChargyLib.ParseJSON(Encoding.UTF8.GetString(Data));
            var key      = Convert.FromBase64String((String) source["publicKey"]!);
            var input    = json["inputs"]!.Single();

            Assert.Multiple(() => {

                Assert.That((String?) input["name"],                                             Is.EqualTo(Name));
                Assert.That((Int32)   input["bytes"]!,                                           Is.EqualTo(Data.Length));
                Assert.That((String?) input["sha256"],                                           Is.EqualTo(SHA(Data)));
                Assert.That((String?) json["createdAt"],                                         Is.EqualTo("2026-11-02T10:00:00.000Z"));
                Assert.That((Int32)   json["recordWarningCount"]!,                               Is.EqualTo(1));
                Assert.That((String?) json["policy"]!["totalEnergy"]!["threshold"],              Is.EqualTo("10"));

                Assert.That((String?) session["status"],                                         Is.EqualTo("InplausibleMeasurement"));
                Assert.That((String?) session["dimensions"]!["signature"],                       Is.EqualTo("valid"));
                Assert.That((String?) session["dimensions"]!["totalEnergyPlausibility"],         Is.EqualTo("implausible"));
                Assert.That((String?) series["energyDelta"],                                     Is.EqualTo("39600000 J"));

                Assert.That(series["readings"]!.Select(reading => (String?) reading["ocmf"]!["documentSha256"]),
                            Is.EqualTo(new[] { SHA((String) source["ocmfBegin"]!), SHA((String) source["ocmfEnd"]!) }));
                Assert.That((String?) series["readings"]![0]!["ocmf"]!["payloadSha256"],         Is.EqualTo("d19a88d74b7c9a87635dec91595270d67678fdba1ed1d05dd0caaa93ca544212"));
                Assert.That((String?) series["readings"]![0]!["ocmf"]!["signatureAlgorithm"],    Is.EqualTo("ECDSA-secp256r1-SHA256"));
                Assert.That((String?) series["readings"]![0]!["ocmf"]!["ecPointSha256"],         Is.EqualTo(SHA(key[^65..])));

            });

            // Neither the path of the file, nor the documents, nor who was charging.
            var text = Encoding.UTF8.GetString(report.Serialize());
            foreach (var secret in new[] { "private", "PRIVATE", "D:", "OCMF|", "contractId", "certificate", "publicKeys" })
                Assert.That(text, Does.Not.Contain(secret));

            Assert.That(await report.Reproduce([ new FileInfo(Name, Data) ], ValidationRules.Default),  Is.False);
            Assert.That(await report.Reproduce([ new FileInfo(Name, Data) ], rules),                    Is.True);

        }

        #endregion

        #region OneMoreByteIsAnotherInputWithTheSameResult()

        [Test]
        public async Task OneMoreByteIsAnotherInputWithTheSameResult()
        {

            var file    = new FileInfo(Name, Data);
            var longer  = new FileInfo(Name, (Byte[]) [.. Data, 10]);
            var report  = await Create(file);

            Assert.That(JToken.DeepEquals((await Create(longer)).ToJSON()["sessions"], report.ToJSON()["sessions"]));
            Assert.That(await report.Reproduce([ file ],    ValidationRules.Default),  Is.True);
            Assert.That(await report.Reproduce([ longer ],  ValidationRules.Default),  Is.False);

        }

        #endregion

        #region AClaimedCompleteTransactionIsNotReproduced()

        /// <summary>
        /// A document that was handed over twice is no begin and end.
        /// </summary>
        [Test]
        public async Task AClaimedCompleteTransactionIsNotReproduced()
        {

            var file      = new FileInfo("ptb-ocmf-testdata-01.json", ReadBinaryFixture("PTBContainer/ptb-ocmf-testdata-01.json"));
            var report    = await Create(file);
            var session   = report.ToJSON()["sessions"]!.Single();
            var readings  = session["measurements"]![0]!["readings"]!;

            Assert.Multiple(() => {
                Assert.That((String?) session["dimensions"]!["signature"],       Is.EqualTo("valid"));
                Assert.That((String?) session["dimensions"]!["completeness"],    Is.EqualTo("incomplete"));
                Assert.That((String?) session["dimensions"]!["timestampOrder"],  Is.EqualTo("non-increasing"));
                Assert.That(JToken.DeepEquals(readings[0]!["ocmf"], readings[1]!["ocmf"]));
            });

            var text     = Encoding.UTF8.GetString(report.Serialize());
            Assert.That(text, Does.Contain("\"incomplete\""));
            var altered  = Report.Read(Encoding.UTF8.GetBytes(text.Replace("\"incomplete\"", "\"complete\"")));

            Assert.That(await altered.Reproduce([ file ], ValidationRules.Default),                    Is.False);
            Assert.That(await Report.Read(report.Serialize()).Reproduce([ file ], ValidationRules.Default), Is.True);

        }

        #endregion

        #region FailuresAndMissingDataMakeNoSession()

        [Test]
        public async Task FailuresAndMissingDataMakeNoSession()
        {

            var invalid  = new FileInfo("bad.json", Encoding.UTF8.GetBytes("{invalid}"));
            var none     = (await Create()).ToJSON();
            var failed   = (await Create(invalid)).ToJSON();
            var mixed    = (await Create(new FileInfo(Name, Data), invalid)).ToJSON();

            Assert.Multiple(() => {
                Assert.That((String?) none["importStatus"],          Is.EqualTo("NoChargeTransparencyRecordsFound"));
                Assert.That(none["sessions"],                        Is.Empty);
                Assert.That((String?) failed["importStatus"],        Is.EqualTo("InvalidSessionFormat"));
                Assert.That(failed["sessions"],                      Is.Empty);
                Assert.That((Int32) mixed["invalidDataSetCount"]!,   Is.EqualTo(1));
                Assert.That(mixed["sessions"]!.Count(),              Is.EqualTo(1));
            });

        }

        #endregion

        #region ClaimedResultsVoltagesAndNamesLikeQuantitiesAreWhatTheyAre()

        /// <summary>
        /// A voltage is no energy, and a session that is called "7 kWh" has no energy
        /// of seven kilowatt hours, also not in the binary form of the report, where
        /// quantities have a tag of their own.
        /// </summary>
        [Test]
        public async Task ClaimedResultsVoltagesAndNamesLikeQuantitiesAreWhatTheyAre()
        {

            var record = new JObject {
                ["@context"]          = "https://open.charging.cloud/contexts/CTR+json",
                ["@id"]               = "1 Wh",
                ["chargingSessions"]  = new JArray(new JObject {
                    ["@id"]                 = "7 kWh",
                    ["verificationResult"]  = new JObject { ["status"] = "ValidSignature" },
                    ["measurements"]        = new JArray(new[] { "1.8.0", "2.8.0", "32.7.0" }.Select(obis => new JObject {
                        ["energyMeterId"]  = "1 J",
                        ["name"]           = obis,
                        ["obis"]           = obis,
                        ["scale"]          = -3,
                        ["unit"]           = obis == "32.7.0" ? "V" : "Wh",
                        ["values"]         = new JArray(new[] { "99999999999999999999.1234", "99999999999999999999.1235" }.Select(value => new JObject {
                                                 ["value"]   = value,
                                                 ["result"]  = new JObject { ["status"] = "ValidSignature" }
                                             }))
                    }))
                })
            };

            var report   = await Report.Create([ new FileInfo("7 kWh", Encoding.UTF8.GetBytes(record.ToString())) ], ValidationRules.Parse(new JObject()));
            var json     = report.ToJSON();
            var session  = json["sessions"]!.Single();

            Assert.Multiple(() => {
                Assert.That(json["policy"]!["totalEnergy"]!.Type,             Is.EqualTo(JTokenType.Null));
                Assert.That((String?) session["dimensions"]!["signature"],    Is.EqualTo("not-evaluated"));
                Assert.That(session["measurements"]!.Select(series => ((String?) series["direction"], (String?) series["energyDelta"])),
                            Is.EqualTo(new (String?, String?)[] { ("charge", "0.00036 J"), ("discharge", "0.00036 J"), (null, null) }));
                Assert.That(Report.FromMcbor(report.ToMcbor()).Serialize(),   Is.EqualTo(report.Serialize()));
            });

        }

        #endregion


        #region AStoredReportIsReadStrictly(Path, Value)

        /// <summary>
        /// VerificationReport.tests.ts:220.
        /// </summary>
        [TestCase("@context",            "\"unknown\"")]
        [TestCase("extra",               "true")]
        [TestCase("policySha256",        "\"0000000000000000000000000000000000000000000000000000000000000000\"")]
        [TestCase("createdAt",           "\"2026-02-30T00:00:00.000Z\"")]
        [TestCase("createdAt",           "\"2026-02-28T00:00:00Z\"")]
        [TestCase("importStatus",        "\"unsupported\"")]
        [TestCase("recordWarningCount",  "-1")]
        [TestCase("recordWarningCount",  "1.5")]
        [TestCase("recordId",            "\"\\uD800\"")]
        [TestCase("sessions",            "null")]
        public void AStoredReportIsReadStrictly(String Field, String Value)
        {

            var report = ChargyLib.ParseJSON(ReadTextFixture("VerificationReport/ptb.json"));
            Assert.DoesNotThrow(() => Report.Read(AuditEncoding.Json(report)));

            // As text: half of a surrogate pair would not survive being a string here.
            report[Field] = "REPLACED";
            var changed = report.ToString(Newtonsoft.Json.Formatting.None).Replace("\"REPLACED\"", Value);
            Assert.Catch(() => Report.Read(Encoding.UTF8.GetBytes(changed)));

        }

        /// <summary>
        /// A number without the tag of a quantity is no energy.
        /// </summary>
        [Test]
        public void ABinaryReportWithoutQuantityTagsIsRefused()
        {

            // d9 ac dc is the tag 44252 of Metrological CBOR, and the text a major type 3.
            var tagged  = ReadBinaryFixture("VerificationReport/ptb.mcbor");
            var hex     = Convert.ToHexStringLower(tagged);

            Assert.That(System.Text.RegularExpressions.Regex.Count(hex, "d9acdc"), Is.EqualTo(3));
            Assert.Catch(() => Report.FromMcbor(Convert.FromHexString(hex.Replace("d9acdc", "d9acdd"))));
            Assert.Catch(() => Report.FromMcbor(ReadBinaryFixture("VerificationReport/ptb.cose")));
            Assert.Catch(() => Report.FromMcbor([]));

        }

        #endregion

        #region ASignedReportMayBeAboutInvalidDataButNotInAnotherEnvelope()

        /// <summary>
        /// VerificationReport.tests.ts:236: the signature says who wrote the report. It
        /// exists in exactly one form, with nothing in it that is not signed.
        /// </summary>
        [Test]
        public async Task ASignedReportMayBeAboutInvalidDataButNotInAnotherEnvelope()
        {

            var text       = Encoding.UTF8.GetString(Data);
            var corrupted  = text.Replace("\\\"RV\\\":1000", "\\\"RV\\\":1001");
            Assert.That(corrupted, Is.Not.EqualTo(text));

            var report     = await Create(new FileInfo(Name, Encoding.UTF8.GetBytes(corrupted)));
            Assert.That((String?) report.ToJSON()["sessions"]![0]!["dimensions"]!["signature"], Is.EqualTo("invalid"));

            using var key    = ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP384);
            using var p256   = ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
            var publicKey    = EvidenceCose.PublicKey(key);
            var signed       = EvidenceCose.SignReport(report, key);

            Assert.That(EvidenceCose.VerifyReport(report, signed, publicKey), Is.True);
            Assert.Throws<ArgumentException>(() => EvidenceCose.SignReport(report, p256));
            Assert.Throws<ArgumentException>(() => EvidenceCose.PublicKey(p256));

            // tag 18, array of 4, protected headers, unprotected headers, payload, signature
            Assert.That(signed[..3], Is.EqualTo(new Byte[] { 0xd2, 0x84, 0x58 }));
            var protectedEnd  = 4 + signed[3];
            Assert.That(signed[protectedEnd], Is.EqualTo(0xa0));
            var signature     = signed[^98..];
            var payload       = signed[(protectedEnd + 1)..^98];

            foreach (var (envelope, because) in new (Byte[], String)[] {
                         ([],                                                                                                           "nothing"),
                         (report.ToMcbor(),                                                                                             "the report itself"),
                         ([.. signed[..^1], (Byte) (signed[^1] ^ 1)],                                                                   "a changed signature"),
                         ([.. signed[..(protectedEnd + 1)], 0xf6, .. signature],                                                        "a detached payload"),
                         ([.. signed[..protectedEnd], 0xa1, 0x04, 0x41, 42, .. payload, .. signature],                                  "an unprotected header"),
                         (signed[1..],                                                                                                  "no tag"),
                         ([.. signed, 0],                                                                                               "one more byte"),
                         (EvidenceCose.Sign(report.ToMcbor(), key, EvidenceCose.ManifestType),                                          "another content type"),
                         (EvidenceCose.Sign(AuditEncoding.Mcbor(new JObject { ["bogus"] = true }), key, EvidenceCose.ReportType),       "another payload")
                     })
                Assert.That(EvidenceCose.VerifyReport(report, envelope, publicKey), Is.False, because);

        }

        #endregion

    }

}
