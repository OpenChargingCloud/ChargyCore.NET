/*
 * Copyright (c) 2018-2026 GraphDefined GmbH <achim.friedland@graphdefined.com>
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

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.Crypto;
using cloud.charging.open.chargy.EV;

using static cloud.charging.open.chargy.tests.EV.EVTestHelpers;

#endregion

namespace cloud.charging.open.chargy.tests.EV
{

    /// <summary>
    /// Importing CTR-EV files through the public importer, ported from
    /// upstream's chargyInterfaces.tests.ts (f51d7ec).
    /// </summary>
    [TestFixture]
    public class CTREVFileImportTests : AChargyTests
    {

        #region Data

        private const String BaseContext  = "https://open.charging.cloud/contexts/CTR+json";
        private const String EVContext    = ChargeTransparencyRecord.CTREVExtensionContext;

        #endregion

        #region (private) Fixture()

        private static JObject Fixture()

            => ParseJSON(ReadTextFixture("CTR-EV/signed-reading.json"));

        #endregion

        #region (private) ImportRecord(JSON)

        private static Task<Object> ImportRecord(JObject JSON)

            => Verify([ new FileInfo("session.json", Encoding.UTF8.GetBytes(JSON.ToString(Formatting.None))) ]);

        #endregion


        #region VerifiesTheSameSignedReadingForSingleAndExtendedContexts()

        /// <summary>
        /// The same signed reading verifies alike for a single and for an
        /// extended CTR context, in either order.
        /// </summary>
        [Test]
        public async Task VerifiesTheSameSignedReadingForSingleAndExtendedContexts()
        {

            var findings = new List<String>();

            foreach (var context in new JToken[] { BaseContext, new JArray(BaseContext, EVContext), new JArray(EVContext, BaseContext) })
            {

                var json    = Fixture();
                json["@context"] = context;

                var record  = await ImportRecord(json);

                Assert.That(record, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(record));

                var result  = ((ChargeTransparencyRecord) record).ChargingSessions[0].EVVerificationResult;

                Assert.That(result?.Status,                                                              Is.EqualTo(EVVerificationStatus.Warning));
                Assert.That(result?.EVMeasurementResults[0].ValueResults[0].SignatureVerification.Status,  Is.EqualTo(DocumentSignaturesStatus.AllValid));

                findings.Add(result!.ToJSON().ToString(Formatting.None));

            }

            Assert.That(findings[1],  Is.EqualTo(findings[0]));
            Assert.That(findings[2],  Is.EqualTo(findings[0]));

        }

        #endregion

        #region ImportsASessionRecordWithoutARecordLevelBegin()

        /// <summary>
        /// A record-level begin is optional since ChargyCore.TS 0.22.0.
        /// </summary>
        [Test]
        public async Task ImportsASessionRecordWithoutARecordLevelBegin()
        {

            var json = Fixture();
            json.Remove("begin");

            var record = await LoadAsRecord(json);

            Assert.Multiple(() => {
                Assert.That(record.Begin,  Is.Null);
                Assert.That(record.ChargingSessions[0].EVVerificationResult?.EVMeasurementResults[0].ValueResults[0].SignatureVerification.Status,
                            Is.EqualTo(DocumentSignaturesStatus.AllValid));
            });

        }

        #endregion

        #region ReportsMalformedCTREnvelopesForBothContextForms()

        /// <summary>
        /// A JSON file with the CTR context whose shape is not that of a record
        /// is reported as InvalidSessionFormat, not imported as it is.
        /// </summary>
        [Test]
        public async Task ReportsMalformedCTREnvelopesForBothContextForms()
        {

            foreach (var context in new JToken[] { BaseContext, new JArray(BaseContext, EVContext) })
            {
                foreach (var fields in new[] {
                             """{ }""",
                             """{ "chargingSessions": null }""",
                             """{ "chargingSessions": {} }""",
                             """{ "chargingSessions": "session" }""",
                             """{ "chargingSessions": [ null ] }""",
                             """{ "chargingSessions": [ {} ] }""",
                             """{ "chargingSessions": [ { "@id": 1 } ] }""",
                             """{ "chargingSessions": [], "begin": null }""",
                             """{ "chargingSessions": [], "begin": 1 }""",
                             """{ "chargingSessions": [], "end": {} }"""
                         })
                {

                    var json = ParseJSON(fields);
                    json["@id"]      = "urn:test:malformed";
                    json["@context"] = context.DeepClone();

                    var result = await ImportRecord(json);

                    Assert.That(result,                                   Is.InstanceOf<SessionCryptoResult>(), fields);
                    Assert.That(((SessionCryptoResult) result).Status,    Is.EqualTo(SessionVerificationResult.InvalidSessionFormat), fields);

                }
            }

            Assert.That(await ImportRecord(ParseJSON($$"""{ "@id": "urn:test:empty", "@context": "{{BaseContext}}", "chargingSessions": [] }""")),
                        Is.InstanceOf<ChargeTransparencyRecord>());

        }

        #endregion

        #region KeepsAMalformedRecordOutOfTheMergedSessionsAndReportsItsSourceFile()

        /// <summary>
        /// In a batch import a malformed record lands in the invalid data sets
        /// under its file name, and the valid records are still merged.
        /// </summary>
        [Test]
        public async Task KeepsAMalformedRecordOutOfTheMergedSessionsAndReportsItsSourceFile()
        {

            var inputs = new[] {
                             $$"""{ "@id": "urn:test:ctr-0", "@context": "{{BaseContext}}", "chargingSessions": [ { "@id": "session" } ] }""",
                             $$"""{ "@id": "urn:test:ctr-1", "@context": "{{BaseContext}}", "chargingSessions": "invalid" }"""
                         };

            var result = await Verify([ .. inputs.Select((input, index) => new FileInfo($"record-{index}.json", Encoding.UTF8.GetBytes(input))) ]);

            Assert.That(result, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(result));

            var record = (ChargeTransparencyRecord) result;

            Assert.Multiple(() => {
                Assert.That(record.ChargingSessions.Select(session => session.Id),  Is.EqualTo(new[] { "session" }));
                Assert.That(record.InvalidDataSets,                                  Has.Count.EqualTo(1));
                Assert.That(record.InvalidDataSets[0].FileInfo.Name,                 Is.EqualTo("record-1.json"));
                Assert.That((record.InvalidDataSets[0].Result as SessionCryptoResult)?.Status,
                            Is.EqualTo(SessionVerificationResult.InvalidSessionFormat));
            });

        }

        #endregion

        #region RecognizesNeitherAnExtensionOnlyNorAnUnrelatedContextArray()

        /// <summary>
        /// Neither an extension-only context array nor an unrelated one makes
        /// a CTR.
        /// </summary>
        [Test]
        public async Task RecognizesNeitherAnExtensionOnlyNorAnUnrelatedContextArray()
        {

            foreach (var context in new[] { new JArray(EVContext), new JArray("urn:test:other") })
            {

                var json = Fixture();
                json["@context"] = context;

                Assert.That(await ImportRecord(json),  Is.Not.InstanceOf<ChargeTransparencyRecord>());

            }

        }

        #endregion

        #region DiscardsStoredEVVerificationResultsWithoutEVEvidence()

        /// <summary>
        /// A stored EV verification result on a session without EV evidence is
        /// discarded.
        /// </summary>
        [Test]
        public async Task DiscardsStoredEVVerificationResultsWithoutEVEvidence()
        {

            // ChargyCore.NET requires an "@id" on every charge transparency record.
            var record = await ImportRecord(ParseJSON("""
                                                      {
                                                          "@id":      "urn:test:plain",
                                                          "@context": "https://open.charging.cloud/contexts/CTR+json",
                                                          "begin":    "2026-12-01T10:00:00Z",
                                                          "chargingSessions": [ { "@id": "session", "evVerificationResult": { "status": "valid" } } ]
                                                      }
                                                      """));

            Assert.That(record, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(record));

            var session = ((ChargeTransparencyRecord) record).ChargingSessions[0];

            Assert.That(session.EVVerificationResult,                         Is.Null);
            Assert.That(session.ToJSON().ContainsKey("evVerificationResult"),  Is.False);

        }

        #endregion

        #region ChecksTheOriginalSignedReadingBeforeRemovingStoredInlineResults()

        /// <summary>
        /// The original signed reading is checked, including a stored inline
        /// result, before that result is removed.
        /// </summary>
        [Test]
        public async Task ChecksTheOriginalSignedReadingBeforeRemovingStoredInlineResults()
        {

            var json = Fixture();

            foreach (var values in json.Descendants().OfType<JProperty>().Where(property => property.Name == "values" && property.Value is JArray).Select(property => (JArray) property.Value).ToArray())
                foreach (var sample in values.OfType<JObject>())
                    sample["result"] = new JObject(new JProperty("status", "valid"));

            var record = await ImportRecord(json);

            Assert.That(record, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(record));

            var session = ((ChargeTransparencyRecord) record).ChargingSessions[0];

            Assert.That(session.EVVerificationResult?.Status,                                                        Is.EqualTo(EVVerificationStatus.Invalid));
            Assert.That(((JObject) session.ToJSON()["evMeasurements"]![0]!["values"]![0]!).ContainsKey("result"),  Is.False);

        }

        #endregion

        #region ShowsNoStoredResultForAStationReadingNoVerifierChecked()

        /// <summary>
        /// The station readings of a record whose session names no signature
        /// format are not verified, so they show no result, whatever the file
        /// says they were found to be.
        /// </summary>
        [Test]
        public async Task ShowsNoStoredResultForAStationReadingNoVerifierChecked()
        {

            var record  = await LoadAsRecord(ParseJSON(ReadTextFixture("CTR-EV/full-session-ctr-ev.json")));
            var session = record.ChargingSessions[0];
            var values  = session.Measurements.SelectMany(measurement => measurement.Values).ToArray();

            Assert.That(session.VerificationResult?.Status,                 Is.EqualTo(SessionVerificationResult.UnknownSessionFormat));
            Assert.That(values,                                             Is.Not.Empty);
            Assert.That(values.Select(value => value.Result),               Is.All.Null);
            Assert.That(values.Select(value => value.ToJSON().ContainsKey("result")),  Is.All.False);

        }

        #endregion

        #region DoesNotTakeAStoredValidSignatureForAnOCMFSessionsVerdict()

        /// <summary>
        /// An OCMF session handed over as JSON, whose readings claim a valid
        /// signature with neither a signature, a key nor the OCMF document they
        /// would have been read from, is not a valid session.
        /// </summary>
        [Test]
        public async Task DoesNotTakeAStoredValidSignatureForAnOCMFSessionsVerdict()
        {

            var session = (await LoadAsRecord(OCMFSessionClaiming(2))).ChargingSessions[0];

            Assert.That(session.VerificationResult?.Status,                                        Is.EqualTo(SessionVerificationResult.Unvalidated));
            Assert.That(session.Measurements[0].Values.Select(value => value.Result),              Is.All.Null);

        }

        #endregion

        #region ShowsNoStoredResultForAReadingOfAMeasurementTooShortToVerify()

        /// <summary>
        /// A measurement with a single reading is not verified, so that reading
        /// shows no result either.
        /// </summary>
        [Test]
        public async Task ShowsNoStoredResultForAReadingOfAMeasurementTooShortToVerify()
        {

            var session = (await LoadAsRecord(OCMFSessionClaiming(1))).ChargingSessions[0];

            Assert.That(session.Measurements[0].Values.Single().Result,  Is.Null);

        }

        #endregion

        #region (private) OCMFSessionClaiming(Count)

        /// <summary>
        /// A record of one OCMF session whose readings claim a valid signature,
        /// with nothing that would back the claim.
        /// </summary>
        private static JObject OCMFSessionClaiming(Int32 Count)

            => new (
                   new JProperty("@id",       "urn:test:claimed"),
                   new JProperty("@context",  BaseContext),
                   new JProperty("begin",     "2026-12-01T10:00:00Z"),
                   new JProperty("end",       "2026-12-01T11:00:00Z"),
                   new JProperty("chargingSessions", new JArray(
                       new JObject(
                           new JProperty("@id",       "session"),
                           new JProperty("@context",  "https://open.charging.cloud/contexts/SessionSignatureFormats/OCMFv1.0+json"),
                           new JProperty("begin",     "2026-12-01T10:00:00Z"),
                           new JProperty("end",       "2026-12-01T11:00:00Z"),
                           new JProperty("measurements", new JArray(
                               new JObject(
                                   new JProperty("energyMeterId",  "M1"),
                                   new JProperty("name",           "ENERGY"),
                                   new JProperty("obis",           "1-b:1.8.0"),
                                   new JProperty("unit",           "kWh"),
                                   new JProperty("scale",          0),
                                   new JProperty("values", new JArray(
                                       Enumerable.Range(0, Count).Select(index => new JObject(
                                           new JProperty("timestamp",  $"2026-12-01T1{index}:00:00Z"),
                                           new JProperty("value",      (1000 + 40 * index).ToString()),
                                           new JProperty("result",     new JObject(new JProperty("status", "ValidSignature")))
                                       ))
                                   ))
                               )
                           ))
                       )
                   ))
               );

        #endregion

        #region (private) LoadAsRecord(JSON)

        private static async Task<ChargeTransparencyRecord> LoadAsRecord(JObject JSON)
        {

            var record = await ImportRecord(JSON);

            Assert.That(record, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(record));

            return (ChargeTransparencyRecord) record;

        }

        #endregion

    }

}
