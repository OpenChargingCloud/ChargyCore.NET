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

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using org.GraphDefined.Vanaheimr.Illias;

using cloud.charging.open.chargy.Formats.OCMF;

#endregion

namespace cloud.charging.open.chargy.tests
{

    /// <summary>
    /// A record that an application verified, wrote out as CTR JSON and later
    /// reads again — an archive, a download, a file passed on. Its readings still
    /// carry the original signed documents, so they are verified again, from
    /// those documents and never from a status the file states.
    ///
    /// Ported from upstream's CTRJSONReverification.tests.ts (ChargyCore.TS 0.22.2).
    /// </summary>
    [TestFixture]
    public class CTRJSONReverificationTests : AChargyTests
    {

        #region (private) Helpers

        private static async Task<ChargeTransparencyRecord> ImportFixture(String FixtureName)
        {

            var result = await VerifyFixtures([ FixtureName ]);

            Assert.That(result, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(result));

            return (ChargeTransparencyRecord) result;

        }

        private static async Task<ChargeTransparencyRecord> ImportAgain(JObject Exported)
        {

            var result = await Verify([ new FileInfo("exported.json", Encoding.UTF8.GetBytes(Exported.ToString(Formatting.None))) ]);

            Assert.That(result, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(result));

            return (ChargeTransparencyRecord) result;

        }

        /// <summary>
        /// The record as an application writes it out, read back as plain JSON.
        /// </summary>
        private static JObject Export(ChargeTransparencyRecord Record)

            => ChargyLib.ParseJSON(Record.ToJSON().ToString(Formatting.None));

        private static SessionVerificationResult? SessionStatus(ChargeTransparencyRecord Record)

            => Record.ChargingSessions[0].VerificationResult?.Status;

        private static VerificationResult?[] ReadingStatuses(ChargeTransparencyRecord Record)

            => [.. Record.ChargingSessions[0].Measurements.SelectMany(measurement => measurement.Values).Select(value => value.Result?.Status)];

        private static JObject[] ExportedReadings(JObject Exported)

            => [.. Exported["chargingSessions"]![0]!["measurements"]!.
                   SelectMany(measurement => measurement["values"]!.OfType<JObject>())];

        private static void AddToValue(JObject Reading, Decimal Delta)

            => Reading["value"] = ((Reading["value"]!.Type == JTokenType.String
                                        ? Decimal.Parse(Reading["value"]!.Value<String>()!, NumberStyles.Float, CultureInfo.InvariantCulture)
                                        : Reading["value"]!.Value<Decimal>()) + Delta).
                                      ToString(CultureInfo.InvariantCulture);

        #endregion


        #region OCMF

        private static async Task<JObject> ExportedOCMF()
        {

            var record = await ImportFixture("PTBContainer/ptb-ocmf-testdata-01.json");

            Assert.That(SessionStatus(record), Is.EqualTo(SessionVerificationResult.ValidSignature));

            return Export(record);

        }

        [Test]
        public async Task OCMF_VerifiesTheReadingsAgainFromTheirOriginalDocuments()
        {

            var again = await ImportAgain(await ExportedOCMF());

            Assert.Multiple(() => {
                Assert.That(SessionStatus  (again), Is.EqualTo(SessionVerificationResult.ValidSignature), VerificationReport.Format(again));
                Assert.That(ReadingStatuses(again), Is.All.EqualTo(VerificationResult.ValidSignature));
            });

        }

        [Test]
        public async Task OCMF_DoesNotTakeAStoredDocumentStatusForASignatureCheck()
        {

            var exported = await ExportedOCMF();

            foreach (var reading in ExportedReadings(exported))
            {
                // Break the signature, but claim the document was verified.
                var document = (JObject) reading["ocmfDocument"]!;
                document["raw"] = Regex.Replace(
                                      document["raw"]!.Value<String>()!,
                                      "\"SD\":\"([0-9A-Fa-f]{8})",
                                      match => "\"SD\":\"" + (match.Groups[1].Value == "00000000" ? "11111111" : "00000000")
                                  );
                document["validationStatus"] = "ValidSignature";
            }

            var again = await ImportAgain(exported);

            Assert.Multiple(() => {
                Assert.That(SessionStatus  (again), Is.Not.EqualTo(SessionVerificationResult.ValidSignature));
                Assert.That(ReadingStatuses(again), Has.None.EqualTo(VerificationResult.ValidSignature));
            });

        }

        [Test]
        public async Task OCMF_RefusesADisplayedValueThatDiffersFromTheSignedReading()
        {

            var exported = await ExportedOCMF();

            AddToValue(ExportedReadings(exported)[^1], 5);

            var again = await ImportAgain(exported);

            Assert.Multiple(() => {
                Assert.That(SessionStatus  (again), Is.EqualTo(SessionVerificationResult.InvalidMeasurement));
                Assert.That(ReadingStatuses(again), Has.Some.EqualTo(VerificationResult.InvalidMeasurement));
            });

        }

        [Test]
        public async Task OCMF_RefusesADisplayedUnitThatDiffersFromTheSignedReading()
        {

            var exported     = await ExportedOCMF();
            var measurement  = (JObject) exported["chargingSessions"]![0]!["measurements"]![0]!;

            measurement["unit"] = measurement["unit"]?.Value<String>() == "MWh" ? "kWh" : "MWh";

            var again = await ImportAgain(exported);

            Assert.That(SessionStatus(again), Is.Not.EqualTo(SessionVerificationResult.ValidSignature));

        }

        [Test]
        public async Task OCMF_VerifiesEveryReadingWithTheCounterOfItsDocument()
        {

            var record = await ImportFixture("KEBA/KEBA_container.xml");

            Assert.That(SessionStatus(record), Is.EqualTo(SessionVerificationResult.ValidSignature));

            Assert.That(record.ChargingSessions, Has.Count.EqualTo(100));

            foreach (var value in record.ChargingSessions.SelectMany(session => session.Measurements).SelectMany(measurement => measurement.Values).OfType<OCMFMeasurementValue>())
                Assert.That("T" + value.Pagination, Is.EqualTo(value.Document.Payload["PG"]?.Value<String>()));

            var again = await ImportAgain(Export(record));

            Assert.That(again.ChargingSessions.Select(session => session.VerificationResult?.Status),
                        Has.Exactly(100).EqualTo(SessionVerificationResult.ValidSignature), VerificationReport.Format(again));

        }

        [Test]
        public async Task OCMF_StaysUnvalidatedWithoutAnOriginalDocument()
        {

            var exported = await ExportedOCMF();

            foreach (var reading in ExportedReadings(exported))
                reading.Remove("ocmfDocument");

            var again = await ImportAgain(exported);

            Assert.Multiple(() => {
                Assert.That(SessionStatus  (again), Is.EqualTo(SessionVerificationResult.Unvalidated));
                Assert.That(ReadingStatuses(again), Is.All.Null);
            });

        }

        #endregion

        #region EDL40

        private static async Task<JObject> ExportedEDL40()
        {

            var record = await ImportFixture("ISA_EDL40/isa-edl-40p-ok.xml");

            Assert.That(SessionStatus(record), Is.EqualTo(SessionVerificationResult.ValidSignature));

            return Export(record);

        }

        [Test]
        public async Task EDL40_VerifiesTheReadingsAgainFromTheirOriginalSignedData()
        {

            var again = await ImportAgain(await ExportedEDL40());

            Assert.Multiple(() => {
                Assert.That(SessionStatus  (again), Is.EqualTo(SessionVerificationResult.ValidSignature), VerificationReport.Format(again));
                Assert.That(ReadingStatuses(again), Is.All.EqualTo(VerificationResult.ValidSignature));
            });

        }

        [Test]
        public async Task EDL40_RefusesADisplayedValueThatDiffersFromTheSignedReadingWhateverTheDocumentClaims()
        {

            var exported  = await ExportedEDL40();
            var last      = ExportedReadings(exported)[^1];

            AddToValue(last, 5);
            last["edl40Document"]!["validationStatus"] = "ValidSignature";

            var again = await ImportAgain(exported);

            Assert.Multiple(() => {
                Assert.That(SessionStatus  (again), Is.Not.EqualTo(SessionVerificationResult.ValidSignature));
                Assert.That(ReadingStatuses(again), Has.Some.EqualTo(VerificationResult.InvalidMeasurement));
            });

        }

        [Test]
        public async Task EDL40_DoesNotTakeAStoredDocumentStatusForASignatureCheck()
        {

            var exported = await ExportedEDL40();

            foreach (var reading in ExportedReadings(exported))
            {
                // A different, well-formed key cannot have made these signatures.
                var document   = (JObject) reading["edl40Document"]!;
                var publicKey  = document["publicKey"]!.Value<String>()!;
                document["publicKey"]         = publicKey[..^2] + (publicKey.EndsWith("00") ? "01" : "00");
                document["validationStatus"]  = "ValidSignature";
            }

            var again = await ImportAgain(exported);

            Assert.Multiple(() => {
                Assert.That(SessionStatus  (again), Is.Not.EqualTo(SessionVerificationResult.ValidSignature));
                Assert.That(ReadingStatuses(again), Has.None.EqualTo(VerificationResult.ValidSignature));
            });

        }

        [Test]
        public async Task EDL40_StaysUnvalidatedWithoutTheOriginalSignedData()
        {

            var exported = await ExportedEDL40();

            foreach (var reading in ExportedReadings(exported))
                ((JObject) reading["edl40Document"]!).Remove("raw");

            var again = await ImportAgain(exported);

            Assert.Multiple(() => {
                Assert.That(SessionStatus  (again), Is.Not.EqualTo(SessionVerificationResult.ValidSignature));
                Assert.That(ReadingStatuses(again), Has.None.EqualTo(VerificationResult.ValidSignature));
            });

        }

        #endregion

        #region PCDF

        private static async Task<JObject> ExportedPCDF()
        {

            var record = await ImportFixture("PCDF/pcdf-valid-session-01.pcdf");

            Assert.That(SessionStatus(record), Is.EqualTo(SessionVerificationResult.ValidSignature));

            return Export(record);

        }

        [Test]
        public async Task PCDF_VerifiesTheReadingAgainFromItsOriginalDocument()
        {

            var again = await ImportAgain(await ExportedPCDF());

            Assert.That(SessionStatus(again), Is.EqualTo(SessionVerificationResult.ValidSignature), VerificationReport.Format(again));

        }

        [Test]
        public async Task PCDF_RefusesADisplayedValueThatDiffersFromTheSignedReadingWhateverTheDocumentClaims()
        {

            var exported  = await ExportedPCDF();
            var reading   = ExportedReadings(exported)[0];

            AddToValue(reading, 5);
            reading["pcdfDocument"]!["validationStatus"] = "ValidSignature";

            var again = await ImportAgain(exported);

            Assert.Multiple(() => {
                Assert.That(SessionStatus  (again), Is.EqualTo(SessionVerificationResult.InvalidMeasurement));
                Assert.That(ReadingStatuses(again), Has.Some.EqualTo(VerificationResult.InvalidMeasurement));
            });

        }

        [Test]
        public async Task PCDF_DoesNotTakeAStoredDocumentStatusForASignatureCheck()
        {

            var exported  = await ExportedPCDF();
            var document  = (JObject) ExportedReadings(exported)[0]["pcdfDocument"]!;

            // Change the signed reading inside the original document.
            var raw       = document["raw"]!.Value<String>()!;
            var changed   = Regex.Replace(
                                raw,
                                @"\(RV:(\d+)\.(\d+)",
                                match => {
                                    var fraction = match.Groups[2].Value;
                                    var next     = (Int64.Parse(fraction, CultureInfo.InvariantCulture) + 1) % (Int64) Math.Pow(10, fraction.Length);
                                    return $"(RV:{match.Groups[1].Value}.{next.ToString(CultureInfo.InvariantCulture).PadLeft(fraction.Length, '0')}";
                                },
                                RegexOptions.None,
                                TimeSpan.FromSeconds(1)
                            );

            Assert.That(changed, Is.Not.EqualTo(raw));

            document["raw"]               = changed;
            document["validationStatus"]  = "ValidSignature";

            var again = await ImportAgain(exported);

            Assert.Multiple(() => {
                Assert.That(SessionStatus  (again), Is.Not.EqualTo(SessionVerificationResult.ValidSignature));
                Assert.That(ReadingStatuses(again), Has.None.EqualTo(VerificationResult.ValidSignature));
            });

        }

        #endregion

        #region BSM

        private static async Task<JObject> ExportedBSM()
        {

            var record = await ImportFixture("chargeIT/bsm/bsm-ws36a-good.json");

            Assert.That(SessionStatus(record), Is.EqualTo(SessionVerificationResult.ValidSignature));

            return Export(record);

        }

        [Test]
        public async Task BSM_VerifiesTheReadingsAgainFromTheirSignedData()
        {

            var again = await ImportAgain(await ExportedBSM());

            Assert.That(SessionStatus(again), Is.EqualTo(SessionVerificationResult.ValidSignature), VerificationReport.Format(again));

        }

        [Test]
        public async Task BSM_RefusesADisplayedValueThatDiffersFromTheSignedRCR()
        {

            var exported = await ExportedBSM();

            AddToValue(ExportedReadings(exported)[^1], 5);

            var again = await ImportAgain(exported);

            Assert.Multiple(() => {
                Assert.That(SessionStatus  (again), Is.Not.EqualTo(SessionVerificationResult.ValidSignature));
                Assert.That(ReadingStatuses(again), Has.Some.EqualTo(VerificationResult.InvalidMeasurement));
            });

        }

        #endregion

        #region What an earlier import found

        private const String Unreadable = "Parts of the file were unreadable";

        [Test]
        public async Task ErrorsAndWarningsOfTheRecord_AreKept()
        {

            var exported = await ExportedOCMF();

            exported["errors"]   = JArray.Parse($$"""
                [
                    { "level": "medium", "message": { "en": "{{Unreadable}}", "de": "Teile der Datei waren unlesbar" }, "code": "Some_Code", "details": "line 4" },
                    { "message": "a plain text" },
                    "no object at all"
                ]
                """);
            exported["warnings"] = JArray.Parse("""[ { "level": "high", "message": { "en": "Suspicious" } }, { "level": "unknown", "message": { "en": "Odd" } } ]""");

            var again    = await ImportAgain(exported);
            var twice    = await ImportAgain(Export(again));

            foreach (var record in new[] { again, twice })
                Assert.Multiple(() => {

                    Assert.That(record.Errors.Select(error => (error.Level, error.Message.FirstText(), error.Code, error.Details)), Is.EqualTo(new[] {
                        (SeverityLevel.Medium, Unreadable,         "Some_Code", "line 4"),
                        (SeverityLevel.High,   "a plain text",     null,        null),
                        (SeverityLevel.High,   "no object at all", (String?) null, (String?) null)
                    }));

                    Assert.That(record.Errors[0].Message[Languages.de], Is.EqualTo("Teile der Datei waren unlesbar"));

                    Assert.That(record.Warnings.Select(warning => (warning.Level, warning.Message.FirstText())), Is.EqualTo(new[] {
                        (SeverityLevel.High, "Suspicious"),
                        (SeverityLevel.Low,  "Odd")
                    }));

                    // What the file states is no verdict about its sessions.
                    Assert.That(SessionStatus(record), Is.EqualTo(SessionVerificationResult.ValidSignature));

                });

            var report = await Audit.VerificationReport.Create(
                                   [ new FileInfo("exported.json", Encoding.UTF8.GetBytes(exported.ToString(Formatting.None))) ],
                                   ValidationRules.Default
                               );

            Assert.That((Int32) report.ToJSON()["recordErrorCount"]!,    Is.EqualTo(3));
            Assert.That((Int32) report.ToJSON()["recordWarningCount"]!,  Is.EqualTo(2));

        }

        /// <summary>
        /// Both implementations count alike in their reports, or neither could replay the other's.
        /// </summary>
        [Test]
        public async Task AWarningOfTheFile_DoesNotReplaceTheOneOfThisImport()
        {

            var rules    = ValidationRules.Parse(JObject.Parse("""{ "chargingSession": { "totalEnergy": { "rule": [ ">=", "648.4", "Wh" ], "level": "low" } } }"""));

            async Task<ChargeTransparencyRecord> Import(String Name, Byte[] Data)
                => (ChargeTransparencyRecord) await new chargy.IO.ContentFormatDetector(
                                                       I18NDictionary.Default(),
                                                       chargy.IO.ChargeTransparencyFormats.All(I18NDictionary.Default()),
                                                       ValidationRules: rules
                                                   ).DetectAndConvertContentFormat([ new FileInfo(Name, Data) ]);

            var record   = await Import("a.chargy",   ReadBinaryFixture("chargeIT/chargeIT-Testdata-02.chargy"));
            var again    = await Import("again.json", Encoding.UTF8.GetBytes(Export(record).ToString(Formatting.None)));

            Assert.Multiple(() => {
                Assert.That(SessionStatus(record),   Is.EqualTo(SessionVerificationResult.InplausibleMeasurement));
                Assert.That(record.Warnings.Count,   Is.EqualTo(1));
                Assert.That(again. Warnings.Count,   Is.EqualTo(2));
            });

        }

        /// <summary>
        /// One signed snapshot of this file is there twice. Every signature holds,
        /// so without the stored errors the exported record would look better than the original.
        /// </summary>
        [Test]
        public async Task BSM_ReadingsThatContradictEachOther_DoNotBecomeValid()
        {

            var original = ChargyLib.ParseJSON(ReadTextFixture("chargeIT/bsm/bsm-ws36a-good.json"));

            foreach (var values in original.Descendants().OfType<JProperty>().Where(property => property.Name == "signedMeterValues").ToArray())
                ((JArray) values.Value).First!.AddAfterSelf(values.Value.First!.DeepClone());

            var result   = await Verify([ new FileInfo("repeated.json", Encoding.UTF8.GetBytes(original.ToString(Formatting.None))) ]);

            Assert.That(result, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(result));

            var record   = (ChargeTransparencyRecord) result;
            var again    = await ImportAgain(Export(record));

            Assert.Multiple(() => {
                // The second snapshot is not of the type CURRENT. An export keeps the reason and does not repeat it.
                Assert.That(record.Errors.Count,      Is.EqualTo(1));
                Assert.That(record.Errors[0].Message[Languages.en],  Does.Contain("2"));
                Assert.That(again. Errors.Select(error => error.Message.FirstText()),
                            Is.EqualTo(record.Errors.Select(error => error.Message.FirstText())));
                Assert.That(ReadingStatuses(record),  Has.Some.EqualTo(VerificationResult.ValidationError));
                Assert.That(ReadingStatuses(again),   Is.EqualTo(ReadingStatuses(record)));
                Assert.That(SessionStatus  (again),   Is.EqualTo(SessionStatus  (record)));
                Assert.That(SessionStatus  (again),   Is.Not.EqualTo(SessionVerificationResult.ValidSignature));
            });

        }

        #endregion

        #region chargeIT EMH records read again as CTR JSON (ChargyCore.TS cd39980)

        private static async Task<JObject> ExportedEMH()
        {

            var record = await ImportFixture("chargeIT/chargeIT-Testdata-02.chargy");

            Assert.That(SessionStatus(record), Is.EqualTo(SessionVerificationResult.ValidSignature));

            return Export(record);

        }

        private static JObject ExportedMeasurement(JObject Exported)
            => (JObject) Exported["chargingSessions"]![0]!["measurements"]![0]!;

        [Test]
        public async Task EMH_VerifiesTheReadingsAgainWithTheSignedUnitCodeAndScale()
        {

            var exported = await ExportedEMH();

            Assert.Multiple(() => {
                Assert.That(ExportedMeasurement(exported)["unitEncoded"]?.Value<Int32>(),          Is.EqualTo(30));
                Assert.That(ExportedMeasurement(exported)["scale"]?.Value<Int32>(),                Is.EqualTo(-1));
                Assert.That(ExportedReadings(exported)[0]["emhUnit"]?["unitEncoded"]?.Value<Int32>(), Is.EqualTo(30));
                Assert.That(ExportedReadings(exported)[0]["emhUnit"]?["scale"]?.Value<Int32>(),       Is.EqualTo(-1));
            });

            var again = await ImportAgain(exported);

            Assert.Multiple(() => {
                Assert.That(SessionStatus  (again), Is.EqualTo(SessionVerificationResult.ValidSignature), VerificationReport.Format(again));
                Assert.That(ReadingStatuses(again), Has.All.EqualTo(VerificationResult.ValidSignature));
            });

        }

        // The displayed energy is value * 10^measurement.scale. A per-reading
        // descriptor that keeps the signed scale must not let the displayed one move.
        [TestCase("scale",        0)]
        [TestCase("unitEncoded", 31)]
        public async Task EMH_RefusesADisplayedDescriptorThatDiffersFromTheSignedReading(String Property, Int32 Value)
        {

            var exported = await ExportedEMH();

            ExportedMeasurement(exported)[Property] = Value;

            var again = await ImportAgain(exported);

            Assert.Multiple(() => {
                Assert.That(SessionStatus  (again), Is.Not.EqualTo(SessionVerificationResult.ValidSignature));
                Assert.That(ReadingStatuses(again), Has.None.EqualTo(VerificationResult.ValidSignature));
                Assert.That(ReadingStatuses(again), Has.Some.EqualTo(VerificationResult.InvalidMeasurement));
            });

        }

        [Test]
        public async Task EMH_RefusesAPerReadingDescriptorThatDiffersFromTheMeasurement()
        {

            var exported = await ExportedEMH();

            ExportedReadings(exported)[0]["emhUnit"]!["scale"] = 0;

            var again = await ImportAgain(exported);

            Assert.Multiple(() => {
                Assert.That(SessionStatus  (again),    Is.Not.EqualTo(SessionVerificationResult.ValidSignature));
                Assert.That(ReadingStatuses(again)[0], Is.EqualTo(VerificationResult.InvalidMeasurement));
                Assert.That(again.ChargingSessions[0].Measurements[0].Values[0].Result?.Errors.FirstOrDefault()?.Code,
                                                       Is.EqualTo("Verification_UnitDescriptorMismatch"));
            });

        }

        [Test]
        public async Task EMH_SignsTheMeasurementDescriptorWhenNoPerReadingDescriptorIsStored()
        {

            var exported = await ExportedEMH();

            foreach (var reading in ExportedReadings(exported))
                reading.Remove("emhUnit");

            var again = await ImportAgain(exported);

            Assert.That(SessionStatus(again), Is.EqualTo(SessionVerificationResult.ValidSignature), VerificationReport.Format(again));

        }

        #endregion

    }

}
