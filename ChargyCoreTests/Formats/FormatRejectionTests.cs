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

using System.Text;
using System.Text.RegularExpressions;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using NUnit.Framework;

using org.GraphDefined.Vanaheimr.Illias;

using cloud.charging.open.chargy.Formats.EDL40;
using cloud.charging.open.chargy.IO;

#endregion

namespace cloud.charging.open.chargy.tests.Formats
{

    /// <summary>
    /// Original files of every format with one thing wrong in them: a signed field
    /// that was changed, a document that misses something, two documents that
    /// contradict each other. None of them may end in a valid signature, and none
    /// of them may end in an exception.
    ///
    /// Ported from upstream's CoreBranchCoverage.tests.ts and from the format tests
    /// of ChargyCore.RS.
    /// </summary>
    [TestFixture]
    public class FormatRejectionTests : AChargyTests
    {

        #region (private) Helpers

        private static FileInfo File(String Name, String Text)

            => new (Name, Encoding.UTF8.GetBytes(Text), MIMETypeOf(Name));

        private static async Task<ChargeTransparencyRecord> Record(params FileInfo[] Files)
        {

            var result = await Verify(Files);

            Assert.That(result, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(result));

            return (ChargeTransparencyRecord) result;

        }

        private static async Task<SessionVerificationResult?> Status(params FileInfo[] Files)

            => (await Record(Files)).ChargingSessions[0].VerificationResult?.Status;

        /// <summary>
        /// The text with its first occurrence replaced. A change that changes nothing
        /// would make the test meaningless, so it fails instead.
        /// </summary>
        private static String Replaced(String Text, String From, String To)
        {

            var at = Text.IndexOf(From, StringComparison.Ordinal);

            Assert.That(at, Is.GreaterThanOrEqualTo(0), $"'{From}' is not part of the fixture");

            return Text[..at] + To + Text[(at + From.Length)..];

        }

        #endregion


        #region PCDF

        /// <summary>
        /// CoreBranchCoverage.tests.ts:487. Each of them has exactly one field wrong.
        /// </summary>
        [TestCase("",        "")]
        [TestCase("HW",      null)]
        [TestCase("CS",      "zzzz")]
        [TestCase("HW",      "SHORT")]
        [TestCase("PK",      "nothex!")]
        [TestCase("PK",      "04aabb")]
        [TestCase("PK",      "0211111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111")]
        [TestCase("SG",      "020101")]
        [TestCase("SG",      "30020201")]
        [TestCase("SG",      "3004040101")]
        [TestCase("SG",      "3083010101")]
        [TestCase("SG",      "3008020100020100")]
        [TestCase("SG",      "3006020101020101ff")]
        [TestCase("ST",      "bad")]
        [TestCase("ST",      "180101120000")]
        [TestCase("ST",      "240230120000")]
        [TestCase("CT",      "200101000000")]
        [TestCase("CD",      "009999")]
        [TestCase("CD",      "abc")]
        [TestCase("TV",      "2")]
        [TestCase("CSC",     "abc")]
        [TestCase("RV",      "abc")]
        [TestCase("SI",      "onlyone")]
        [TestCase("SI",      "tag*9*tx")]
        public async Task APCDFDocumentWithAMalformedFieldIsNoRecord(String Field, String? Value)
        {

            var original  = ReadTextFixture("PCDF/pcdf-valid-session-01.pcdf");
            var changed   = Field.Length == 0
                                ? "128;0;ST:240101120000"
                                : Regex.Replace(original, $@"\({Field}:[^)]+\)", Value is null ? $"(XX:0)" : $"({Field}:{Value})");

            Assert.That(changed, Is.Not.EqualTo(original));

            Assert.That(await Verify([ File("session.pcdf", changed) ]), Is.Not.InstanceOf<ChargeTransparencyRecord>());

        }

        [Test]
        public async Task APCDFDocumentWithAChangedReadingIsInvalid()

            => Assert.That(await Status(File("session.pcdf", Replaced(ReadTextFixture("PCDF/pcdf-valid-session-01.pcdf"), "0012.345*kWh", "9999.999*kWh"))),
                           Is.EqualTo(SessionVerificationResult.InvalidSignature));

        #endregion

        #region SAFE XML

        private static String SAFE(String Content)

            => $"<values xmlns=\"http://www.safe-ev.de/spec/safe-transparencysoftware\">{Content}</values>";

        /// <summary>
        /// CoreBranchCoverage.tests.ts:566. The documents of one container are one
        /// session: one format, one encoding and one public key.
        /// </summary>
        private static readonly Dictionary<String, String> badContainers = new() {
            { "no container",              "<notSafe/>"                                                                                                                                       },
            { "no value",                  SAFE("")                                                                                                                                           },
            { "two charging stations",     SAFE("<chargingStation/><chargingStation/>")                                                                                                       },
            { "an unknown format",         SAFE("<value><signedData format=\"UNKNOWN\">abc</signedData></value>")                                                                             },
            { "no signed data",            SAFE("<value/>")                                                                                                                                   },
            { "two formats",               SAFE("<value><signedData format=\"OCMF\" encoding=\"plain\">a</signedData></value><value><signedData format=\"ALFEN\" encoding=\"plain\">b</signedData></value>") },
            { "two encodings",             SAFE("<value><signedData format=\"OCMF\" encoding=\"plain\">a</signedData></value><value><signedData format=\"OCMF\" encoding=\"base64\">Yg==</signedData></value>") },
            { "empty signed data",         SAFE("<value><signedData format=\"OCMF\" encoding=\"plain\">   </signedData></value>")                                                             },
            { "two encodings of the key",  SAFE("<value><signedData format=\"OCMF\" encoding=\"plain\">a</signedData><publicKey encoding=\"hex\">aa</publicKey></value><value><signedData format=\"OCMF\" encoding=\"plain\">b</signedData><publicKey encoding=\"base64\">aa</publicKey></value>") },
            { "two keys",                  SAFE("<value><signedData format=\"OCMF\" encoding=\"plain\">a</signedData><publicKey encoding=\"hex\">aa</publicKey></value><value><signedData format=\"OCMF\" encoding=\"plain\">b</signedData><publicKey encoding=\"hex\">bb</publicKey></value>") },
            { "an unknown encoding",       SAFE("<value><signedData format=\"OCMF\" encoding=\"rot13\">abc</signedData></value>")                                                             }
        };

        private static IEnumerable<String> BadContainers => badContainers.Keys;

        [TestCaseSource(nameof(BadContainers))]
        public async Task ASAFEContainerIsRefusedWith(String Reason)

            => Assert.That(await Verify([ File("session.xml", badContainers[Reason]) ]), Is.Not.InstanceOf<ChargeTransparencyRecord>());

        /// <summary>
        /// The same with real documents, so that nothing else could be the reason.
        /// </summary>
        [Test]
        public async Task TwoValidDocumentsWithContradictoryKeysOrEncodingsAreNoContainer()
        {

            var original = ReadTextFixture("SAFE/SAFE-Testdata-02_emptyXMLNamespace.xml");

            Assert.That(await Status(File("session.xml", original)), Is.EqualTo(SessionVerificationResult.ValidSignature));

            var key       = Regex.Match(original, "<publicKey[^>]*>([0-9A-Fa-f]+)</publicKey>").Groups[1].Value;
            var otherKey  = Replaced(original, key, key[..^2] + (key.EndsWith("00", StringComparison.Ordinal) ? "01" : "00"));

            Assert.That(await Verify([ File("session.xml", otherKey) ]), Is.Not.InstanceOf<ChargeTransparencyRecord>());

        }

        #endregion

        #region The Chargy extensions of a SAFE container

        private const String Extensions = "SAFE/withChargyExtensions/";

        [Test]
        public Task OCMFWithExtensionsAgainstItsGoldenReport()

            => ExpectReport(
                   Extensions + "SAFE-Testdata-01_OCMFv0.1_withExtensions.xml",
                   Extensions + "SAFE-Testdata-01_OCMFv0.1_withExtensions.expected.txt"
               );

        [Test]
        public async Task TheExtensionsDescribeTheChargingStationAndItsEVSE()
        {

            var record   = (ChargeTransparencyRecord) await VerifyFixtures([ Extensions + "SAFE-Testdata-01_OCMFv0.1_withExtensions.xml" ]);
            var station  = record.ToJSON()["chargingStations"]!.Single();
            var evse     = station["EVSEs"]!.Single();

            Assert.Multiple(() => {
                Assert.That((String?) station["@id"],                        Is.EqualTo("DE*GEF*STATION*CI*TESTS*1*A"));
                Assert.That((String?) station["description"]!["en"],         Is.EqualTo("GraphDefined Charging Station - CI-Tests Pool 1 / Station A"));
                Assert.That((String?) station["firmware"]!["version"],       Is.EqualTo("3.0.25.2089"));
                Assert.That((Decimal) station["geoLocation"]!["lat"]!,       Is.EqualTo(50.387945m).Within(0.000000001m));
                Assert.That((Decimal) station["geoLocation"]!["lng"]!,       Is.EqualTo(10.4304m).Within(0.000000001m));
                Assert.That((String?) evse["@id"],                           Is.EqualTo("DE*GEF*EVSE*CI*TESTS*1*A*1"));
                Assert.That((String?) evse["description"]!["en"],            Is.EqualTo("GraphDefined EVSE - CI-Tests Pool 1 / Station A / EVSE 1"));
                Assert.That((String?) evse["connectors"]!.Single()["@id"],   Is.EqualTo("1"));
                Assert.That((String?) evse["connectors"]!.Single()["type"],  Is.EqualTo("Type-2"));
            });

        }

        /// <summary>
        /// The extensions are not signed. What is wrong with them is a warning and
        /// says nothing about the readings.
        /// </summary>
        [TestCase("SAFE-Testdata-02.xml",                                "Type-2",  null)]
        [TestCase("SAFE-Testdata-02_multipleEVSEs_shouldFail.xml",       "Type-1",  "Only one EVSE element is allowed within the given SAFE XML chargingStation element!")]
        [TestCase("SAFE-Testdata-02_multipleConnectors_shouldFail.xml",  "Type-2",  "Only one connector element is allowed within the given SAFE XML EVSE element!")]
        public async Task TooManyEVSEsOrConnectorsAreAWarningOnly(String Fixture, String ConnectorType, String? Warning)
        {

            var record   = (ChargeTransparencyRecord) await VerifyFixtures([ Extensions + Fixture ]);
            var session  = record.ChargingSessions.Single();
            var json     = record.ToJSON();

            Assert.Multiple(() => {
                Assert.That(session.VerificationResult?.Status,                                      Is.EqualTo(SessionVerificationResult.ValidSignature));
                Assert.That(session.ChargingStationId?.ToString(),                                   Is.EqualTo("DE*GEF*STATION*CI*TESTS*1*A"));
                Assert.That(session.EVSEId,                                                          Is.EqualTo("DE*GEF*EVSE*CI*TESTS*1*A*1"));
                Assert.That(session.ConnectorId,                                                     Is.EqualTo("1"));
                Assert.That(session.Connector?.Type,                                                 Is.EqualTo(ConnectorType));
                Assert.That((String?) json.SelectToken("chargingStations[0].EVSEs[0].connectors[0].type"),  Is.EqualTo(ConnectorType));
                Assert.That(json.SelectTokens("chargingStations[*].EVSEs[*]").Count(),               Is.EqualTo(1));
                Assert.That(record.Warnings.Select(warning => (warning.Level, warning.Message[Languages.en])),
                            Is.EqualTo(Warning is null ? Array.Empty<(SeverityLevel, String)>() : [ (SeverityLevel.Low, Warning) ]));
            });

        }

        #endregion

        #region Alfen

        private const String AlfenLines = "ALFEN/signed-negative-scale.alfen";

        /// <summary>
        /// The plausibility of 2.1 MWh depends on the rules of the application.
        /// </summary>
        [Test]
        public async Task TwoMWhAreValidWithRelaxedValidationRules()
        {

            var result = await VerifyFixtures([ "ALFEN/ALFEN-Testdata-04_2_1MWh_SAFEXMLContainer.xml" ],
                                              ValidationRules.Parse(JObject.Parse(ReadTextFixture("validationRules/validationRules_5MWh.json"))));

            AssertReportLines(VerificationReport.Format(result),
                              ReadExpectedReport("ALFEN/ALFEN-Testdata-04_2_1MWh_SAFEXMLContainer_relaxedValidationRules.expected.txt"));

        }

        [Test]
        public async Task ASingleAlfenReadingIsNotVerified()
        {

            var record = await Record(File("session.alfen", ReadTextFixture(AlfenLines).Split('\n')[0].Trim()));

            Assert.Multiple(() => {
                Assert.That(record.ChargingSessions[0].VerificationResult?.Status,     Is.EqualTo(SessionVerificationResult.AtLeastTwoMeasurementsRequired));
                Assert.That(record.ChargingSessions[0].Dimensions?.Signature,          Is.EqualTo("not-evaluated"));
                Assert.That(record.ChargingSessions[0].Measurements.SelectMany(measurement => measurement.Values).Select(value => value.Result?.Status),
                            Has.None.EqualTo(VerificationResult.ValidSignature));
            });

        }

        [Test]
        public async Task AlfenDataSetsThatDoNotBelongTogetherAreNoRecord()
        {

            var lines     = ReadTextFixture(AlfenLines).Split('\n').Select(line => line.Trim()).ToArray();
            var otherKey  = lines[1].Split(';');
            otherKey[3]   = "B" + otherKey[3][1..];

            Assert.That(await Status(File("session.alfen", String.Join("\n", lines))), Is.EqualTo(SessionVerificationResult.ValidSignature));

            foreach (var changed in new[] {
                         lines[0] + "\n" + String.Join(";", otherKey),
                         lines[0] + "\nAP;1;3",
                         Replaced(lines[0], ";3;", ";4;") + "\n" + lines[1],
                         Replaced(lines[0], "AP;", "AP;1;") + "\n" + lines[1],
                         "XX;0;3;AA;BB;CC",
                         "bad;data"
                     })
                Assert.That(await Verify([ File("session.alfen", changed) ]), Is.Not.InstanceOf<ChargeTransparencyRecord>(), changed);

        }

        [TestCase("value",         "9007199254740999")]
        [TestCase("timestamp",     "2020-01-01T00:00:00.000Z")]
        [TestCase("statusMeter",   "0100")]
        [TestCase("secondsIndex",  "1")]
        public async Task OnlyTheChangedAlfenReadingIsInvalid(String Field, String Value)
        {

            var exported = (await Record(File("session.alfen", ReadTextFixture(AlfenLines)))).ToJSON();
            exported["chargingSessions"]![0]!["measurements"]![0]!["values"]![1]![Field] = Value;

            var session = (await Record(File("session.json", exported.ToString(Formatting.None)))).ChargingSessions.Single();

            Assert.Multiple(() => {
                Assert.That(session.VerificationResult?.Status,                                      Is.EqualTo(SessionVerificationResult.InvalidSignature));
                Assert.That(session.Measurements.Single().Values.Select(value => value.Result?.Status),
                            Is.EqualTo(new VerificationResult?[] { VerificationResult.ValidSignature, VerificationResult.InvalidSignature }));
            });

        }

        /// <summary>
        /// The signature of a reading covers who was charging.
        /// </summary>
        [Test]
        public async Task AnotherAlfenUserInvalidatesEveryReading()
        {

            var exported = (await Record(File("session.alfen", ReadTextFixture(AlfenLines)))).ToJSON();
            exported["chargingSessions"]![0]!["authorizationStart"]!["@id"] = "someone else";

            var session = (await Record(File("session.json", exported.ToString(Formatting.None)))).ChargingSessions.Single();

            Assert.That(session.Measurements.Single().Values.Select(value => value.Result?.Status), Is.All.EqualTo(VerificationResult.InvalidSignature));

        }

        /// <summary>
        /// The chargeIT containers carry data sets of other meters as well. Their
        /// signatures are checked like everywhere else.
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public async Task AChangedAlfenSignatureWithinAChargeITContainerIsInvalid(Boolean NewerContainer)
        {

            var container  = NewerContainer
                                 ? new JObject { ["@context"] = "https://www.chargeit-mobility.com/contexts/charging-station-json-v1", ["@id"] = "1" }
                                 : ChargyLib.ParseJSON(ReadTextFixture("chargeIT/chargeIT-Testdata-02.chargy"));
            var lines      = Regex.Matches(ReadTextFixture("ALFEN/ALFEN-Testdata-03_SAFEXMLContainer_withExtensions.xml"), "AP;[^<]+").Select(match => match.Value.Trim()).ToArray();
            var readings   = new JArray(lines.Select(line => new JObject { ["@context"] = "ALFEN", ["payload"] = line }));
            container["signedMeterValues"] = readings;

            Assert.That(readings, Has.Count.EqualTo(2));
            Assert.That(await Status(File("session.json", container.ToString(Formatting.None))), Is.EqualTo(SessionVerificationResult.ValidSignature));

            var parts  = lines[1].Split(';');
            parts[5]   = (parts[5][0] == 'A' ? "B" : "A") + parts[5][1..];
            container["signedMeterValues"]![1]!["payload"] = String.Join(";", parts);

            Assert.That(await Status(File("session.json", container.ToString(Formatting.None))), Is.EqualTo(SessionVerificationResult.InvalidSignature));

        }

        #endregion

        #region Mennekes

        [TestCase("<NotMennekes/>")]
        [TestCase("<Billing/>")]
        [TestCase("<Billing><ChargingProcesses/></Billing>")]
        public async Task AnEmptyMennekesRootIsNoRecord(String XML)

            => Assert.That(await Verify([ File("session.xml", XML) ]), Is.Not.InstanceOf<ChargeTransparencyRecord>());

        /// <summary>
        /// The meter signs an integer.
        /// </summary>
        [Test]
        public async Task AMennekesReadingWithAFractionIsNoRecord()

            => Assert.That(await Verify([ File("session.xml", Replaced(ReadTextFixture("Mennekes/test1.xml"), "<Value>519116", "<Value>519116.5")) ]),
                           Is.Not.InstanceOf<ChargeTransparencyRecord>());

        /// <summary>
        /// Every one of these fields is covered by the signature of the first reading.
        /// </summary>
        [TestCase("<Value>519116",              "<Value>519117")]
        [TestCase("<Scaler>-1",                 "<Scaler>0")]
        [TestCase("<Pagination>25",             "<Pagination>24")]
        [TestCase("<CustomerIdent>874AD0FE",    "<CustomerIdent>874AD0FF")]
        [TestCase("2018-09-04T12:22:14+02:00",  "2018-09-04T12:22:15+02:00")]
        [TestCase("<SecondIndex>74650",         "<SecondIndex>74651")]
        [TestCase("<EventCounter>8",            "<EventCounter>9")]
        [TestCase("<ServerId>0901",             "<ServerId>0902")]
        public async Task AMennekesDocumentWithAChangedSignedFieldIsNotValid(String From, String To)
        {

            var session = (await Record(File("session.xml", Replaced(ReadTextFixture("Mennekes/test1.xml"), From, To)))).ChargingSessions.Single();

            Assert.That(session.VerificationResult?.Status,                                  Is.EqualTo(SessionVerificationResult.InvalidSignature));
            Assert.That(session.Measurements.Single().Values[0].Result?.Status,              Is.EqualTo(VerificationResult.InvalidSignature));

        }

        [Test]
        public async Task EveryProcessOfAMennekesBillingIsVerified()
        {

            var process   = ReadTextFixture("Mennekes/test1.xml");
            var both      = await Record(File("session.xml", $"<Billing>{process}{process}</Billing>"));
            var changed   = await Record(File("session.xml", $"<Billing>{process}{Replaced(process, "<Value>519116", "<Value>519117")}</Billing>"));

            Assert.That(both.   ChargingSessions.Select(session => session.VerificationResult?.Status),
                        Is.EqualTo(new SessionVerificationResult?[] { SessionVerificationResult.ValidSignature, SessionVerificationResult.ValidSignature }));

            Assert.That(changed.ChargingSessions.Select(session => session.VerificationResult?.Status),
                        Is.EqualTo(new SessionVerificationResult?[] { SessionVerificationResult.ValidSignature, SessionVerificationResult.InvalidSignature }));

        }

        /// <summary>
        /// Both signatures hold, but the end comes before the begin.
        /// </summary>
        [Test]
        public async Task ValidMennekesSignaturesInTheWrongOrderAreNoValidSession()
        {

            var swapped  = ReadTextFixture("Mennekes/test1.xml").Replace("MeasurementStart>", "Other>").
                                                                 Replace("MeasurementEnd>",   "MeasurementStart>").
                                                                 Replace("Other>",            "MeasurementEnd>");
            var session  = (await Record(File("session.xml", swapped))).ChargingSessions.Single();

            Assert.Multiple(() => {
                Assert.That(session.VerificationResult?.Status,                                                Is.EqualTo(SessionVerificationResult.InvalidMeasurement));
                Assert.That(session.Measurements.Single().VerificationResult?.Errors,                          Has.Count.EqualTo(2));
            });

        }

        #endregion

        #region EDL40

        private const String EDL40 = "EDL40plus/edl40plus-sml-within-safe-xml-container-01.xml";

        /// <summary>
        /// The value, the pagination and the signature within the original SML of the
        /// meter.
        /// </summary>
        [TestCase("000001e9d4",    "000001e9d5",    VerificationResult.InvalidSignature)]
        [TestCase("000000dd",      "000000de",      VerificationResult.InvalidSignature)]
        [TestCase("04d2c65603b2",  "04d2c65603b3",  VerificationResult.InvalidSignature)]
        public async Task AChangedSMLDocumentIsNotValid(String From, String To, VerificationResult Expected)
        {

            var original = ReadTextFixture(EDL40);

            Assert.That(await Status(File("session.xml", original)), Is.EqualTo(SessionVerificationResult.ValidSignature));

            var changed  = await Record(File("session.xml", Replaced(original, From, To)));

            Assert.That(changed.ChargingSessions[0].VerificationResult?.Status,                        Is.Not.EqualTo(SessionVerificationResult.ValidSignature));
            Assert.That(changed.ChargingSessions[0].Measurements[0].Values[0].Result?.Status,          Is.EqualTo(Expected));

        }

        /// <summary>
        /// A reading that is no Wh, a message that holds no list, and a container that
        /// states another key than the meter.
        /// </summary>
        [TestCase("621e52",                  "621d52")]
        [TestCase("8c5e765f2f",              "8c5e765f2e")]
        [TestCase("7605000000026200620072",  "0505000000026200620072")]
        public async Task AnSMLMessageWithoutAnEnergyReadingIsNoRecord(String From, String To)

            => Assert.That(await Verify([ File("session.xml", Replaced(ReadTextFixture(EDL40), From, To)) ]), Is.Not.InstanceOf<ChargeTransparencyRecord>());

        /// <summary>
        /// Values that end too early, and lengths that no file could contain.
        /// </summary>
        [TestCase("")]
        [TestCase("0501")]
        [TestCase("80")]
        [TestCase("8000")]
        [TestCase("2201")]
        [TestCase("7f01")]
        [TestCase("f7ffffffffffff0f01")]
        [TestCase("ffffffffffffff0f")]
        [TestCase("f2808080800001")]
        [TestCase("f180808080808080005242")]
        [TestCase("8180808080808080800caabb")]
        public void AMalformedSMLValueIsRefused(String HEX)

            => Assert.That(() => SmlReader.ReadTLV(Convert.FromHexString(HEX), 0), Throws.Exception);

        /// <summary>A few bytes can claim a list of millions of items. Nothing is reserved for it.</summary>
        [Test]
        public void ALengthBeyondTheDataReservesNothing()
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            Assert.Throws<EDL40ValidationException>(() => SmlReader.ReadTLV(Convert.FromHexString("f280808080800001"), 0));
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.LessThan(1_000_000));
        }

        [Test]
        public void SixtyFourSMLListsWithinEachOtherAreReadAndNoMore()
        {
            static Byte[] Nested(Int32 Depth) => [.. Enumerable.Repeat((Byte) 0x71, Depth), 0x01];
            Assert.DoesNotThrow(() => SmlReader.ReadTLV(Nested(64), 0));
            Assert.Throws<EDL40ValidationException>(() => SmlReader.ReadTLV(Nested(65), 0));
        }

        private static String NestedXML(Int32 Depth, String Inner = "")
            => String.Concat(Enumerable.Repeat("<a>", Depth)) + Inner + String.Concat(Enumerable.Repeat("</a>", Depth));

        private static String AttributesXML(Int32 Count)
            => "<a " + String.Join(" ", Enumerable.Range(0, Count).Select(i => $"b{i}='1'")) + "/>";

        /// <summary>An element that closes itself opens no further level (checkXMLLimits in src/ResourceLimits.ts).</summary>
        [Test]
        public void XMLIsReadWithinItsLimitsOnly()
        {
            Assert.DoesNotThrow(() => XMLLimits.Load(NestedXML(100)));
            Assert.DoesNotThrow(() => XMLLimits.Load(NestedXML(100, "<b/>")));
            Assert.DoesNotThrow(() => XMLLimits.Load(AttributesXML(128)));
            Assert.Throws<System.Xml.XmlException>(() => XMLLimits.Load(NestedXML(101)));
            Assert.Throws<System.Xml.XmlException>(() => XMLLimits.Load(AttributesXML(129)));

            foreach (var part in new[] { "<!-- </a> -->", "<?x </a> ?>", "<![CDATA[</a>]]>", "<b c='&lt;/a>'/>" })
                Assert.Throws<System.Xml.XmlException>(() => XMLLimits.Load(String.Concat(Enumerable.Repeat("<a>" + part, 101)) + String.Concat(Enumerable.Repeat("</a>", 101))), part);

            Assert.Throws<System.Xml.XmlException>(() => XMLLimits.Load($"<!DOCTYPE a [<!ENTITY e \"{NestedXML(100)}\">]><a>&e;</a>"));
        }

        /// <summary>Building a document from these took minutes. The second one is looked at as a calibration certificate first.</summary>
        [TestCase("")]
        [TestCase("<!-- digitalCalibrationCertificate -->")]
        public async Task DeeplyNestedXMLIsRefusedAtOnce(String Prefix)
        {
            var watch  = System.Diagnostics.Stopwatch.StartNew();
            var result = await Verify([ File("session.xml", Prefix + NestedXML(200_000)) ]);
            Assert.That(result,               Is.InstanceOf<SessionCryptoResult>());
            Assert.That(((SessionCryptoResult) result).Status, Is.EqualTo(SessionVerificationResult.InvalidSessionFormat));
            Assert.That(watch.Elapsed,        Is.LessThan(TimeSpan.FromSeconds(10)));
        }

        /// <summary>
        /// A hundred thousand lists within each other must not exhaust the stack,
        /// which no handler could catch.
        /// </summary>
        [Test]
        public async Task DeeplyNestedSMLListsAreRefused()
        {

            Assert.That(() => SmlReader.ReadTLV([.. Enumerable.Repeat((Byte) 0x71, 100_000)], 0),
                        Throws.TypeOf<EDL40ValidationException>());

            Assert.That(await Verify([ File("session.xml", SAFE($"<value><signedData encoding=\"plain\" format=\"SML_EDL40_P\">1b1b1b1b01010101{String.Concat(Enumerable.Repeat("71", 100_000))}</signedData></value>")) ]),
                        Is.Not.InstanceOf<ChargeTransparencyRecord>());

        }

        [Test]
        public void TheSMLTransportFrameIsUnquoted()
        {

            static Byte[] Frame(params Byte[] Inner)
                => [ 9, 0x1b, 0x1b, 0x1b, 0x1b, 1, 1, 1, 1, .. Inner, 0x1b, 0x1b, 0x1b, 0x1b, 0x1a, 0, 1, 2 ];

            Assert.Multiple(() => {
                Assert.That(SmlReader.StripTransport(Frame(1, 2, 3)),                                                        Is.EqualTo(new Byte[] { 1, 2, 3 }));
                Assert.That(SmlReader.StripTransport(Frame(5, 0x1b, 0x1b, 0x1b, 0x1b, 0x1b, 0x1b, 0x1b, 0x1b, 6)),           Is.EqualTo(new Byte[] { 5, 0x1b, 0x1b, 0x1b, 0x1b, 6 }));
                Assert.That(SmlReader.StripTransport([ 1, 2 ]),                                                              Is.EqualTo(new Byte[] { 1, 2 }));
            });

        }

        /// <summary>
        /// Who was charging is read from the signed data, not from the record beside it.
        /// </summary>
        [Test]
        public async Task TheEDL40ContractIsReadFromTheSignedData()
        {

            var exported  = (await Record(File("session.xml", ReadTextFixture(EDL40)))).ToJSON();
            var document  = (JObject) exported["chargingSessions"]![0]!["measurements"]![0]!["values"]![0]!["edl40Document"]!;
            var contract  = (String?) document["contractId"];
            document["contractId"] = "00";

            var again     = (await Record(File("session.json", exported.ToString(Formatting.None)))).ToJSON();

            Assert.That(contract, Is.Not.Null.And.Not.EqualTo("00"));
            Assert.That((String?) again["chargingSessions"]![0]!["measurements"]![0]!["values"]![0]!["edl40Document"]!["contractId"], Is.EqualTo(contract));

        }

        #endregion

        #region BSM

        /// <summary>
        /// The value a snapshot shows beside its signed registers is not part of the
        /// signature. When it differs, this one reading is not valid.
        /// </summary>
        [Test]
        public async Task AnUnsignedBSMValueThatDiffersIsAValidationError()
        {

            var container = ChargyLib.ParseJSON(ReadTextFixture("chargeIT/bsm/bsm-ws36a-good.json"));
            container["signedMeterValues"]![1]!["value"]!["measuredValue"]!["value"] = 4711;

            var session   = ((ChargeTransparencyRecord) await Verify([ File("bsm.json", container.ToString()) ])).ChargingSessions.Single();

            Assert.That(session.Measurements[0].Values.Select(value => value.Result?.Status), Is.EqualTo(new[] { VerificationResult.ValidSignature, VerificationResult.ValidationError }));
            Assert.That(session.VerificationResult?.Status, Is.EqualTo(SessionVerificationResult.InvalidSignature));

        }

        #endregion

    }

}
