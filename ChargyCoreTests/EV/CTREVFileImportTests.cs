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

        #region KeepsTheStoredResultsOfStationReadings()

        /// <summary>
        /// The station readings of a record whose session names no format keep
        /// the result they were stored with, as in ChargyCore.TS; a status that
        /// is not one of the known names is not kept.
        /// </summary>
        [Test]
        public async Task KeepsTheStoredResultsOfStationReadings()
        {

            var record = await LoadAsRecord(ParseJSON(ReadTextFixture("CTR-EV/full-session-ctr-ev.json")));
            var values = record.ChargingSessions[0].Measurements[0].Values;

            Assert.That(values,                                         Is.Not.Empty);
            Assert.That(values.Select(value => value.Result?.Status),   Is.All.EqualTo(VerificationResult.ValidSignature));

            var json = ParseJSON(ReadTextFixture("CTR-EV/full-session-ctr-ev.json"));

            foreach (var value in ((JArray) json["chargingSessions"]![0]!["measurements"]![0]!["values"]!).OfType<JObject>())
                value["result"] = new JObject(new JProperty("status", "1"));

            Assert.That((await LoadAsRecord(json)).ChargingSessions[0].Measurements[0].Values.Select(value => value.Result),  Is.All.Null);

        }

        private static async Task<ChargeTransparencyRecord> LoadAsRecord(JObject JSON)
        {

            var record = await ImportRecord(JSON);

            Assert.That(record, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(record));

            return (ChargeTransparencyRecord) record;

        }

        #endregion

    }

}
