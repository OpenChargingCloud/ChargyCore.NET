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

using Newtonsoft.Json.Linq;

using org.GraphDefined.Vanaheimr.Illias;

using cloud.charging.open.chargy.IO;

using FileInfo = cloud.charging.open.chargy.FileInfo;

#endregion

namespace cloud.charging.open.chargy.tests.IO
{

    /// <summary>
    /// Merging charge transparency records, and keeping parallel imports apart
    /// (chargyInterfaces.tests.ts as of ChargyCore.TS 0946b61).
    /// </summary>
    [TestFixture]
    public class ChargeTransparencyRecordMergerTests : AChargyTests
    {

        #region (private, static) RecordsJSON()

        /// <summary>
        /// Two records whose time intervals are written in different time zones:
        /// the first begins at 10:00 UTC, the second at 11:00 UTC. Compared as
        /// strings, the second would wrongly come first.
        /// </summary>
        private static JObject[] RecordsJSON()

            => [.. new[] { "2026-10-15T12:00:00+02:00", "2026-10-15T11:00:00Z" }.Select((time, index) => new JObject(
                   new JProperty("@id",               index.ToString()),
                   new JProperty("@context",          "https://open.charging.cloud/contexts/CTR+json"),
                   new JProperty("begin",             time),
                   new JProperty("end",               time),
                   new JProperty("certainty",         1),
                   new JProperty("description",       new JObject(new JProperty("en", index.ToString()))),
                   new JProperty("chargingSessions",  new JArray(new JObject(new JProperty("@id", "session-"  + index)))),
                   new JProperty("contracts",         new JArray(new JObject(new JProperty("@id", "contract-" + index)))),
                   new JProperty("publicKeys",        new JArray(new JObject(
                                                          new JProperty("subject",    "meter"),
                                                          new JProperty("algorithm",  "test"),
                                                          new JProperty("value",      index.ToString())
                                                      )))
               ))];

        #endregion


        #region Both_merge_paths_keep_the_inputs_the_keys_and_the_actual_interval()

        [Test]
        public async Task Both_merge_paths_keep_the_inputs_the_keys_and_the_actual_interval()
        {

            var json     = RecordsJSON();
            var records  = json.Select(record => {
                               Assert.That(ChargeTransparencyRecord.TryParse(record, out var parsed), Is.True);
                               return parsed!;
                           }).ToArray();

            var before   = records.Select(record => record.ToJSON().ToString()).ToArray();
            var merged   = ChargeTransparencyRecordMerger.Merge(records);

            Assert.That(records.Select(record => record.ToJSON().ToString()), Is.EqualTo(before));

            var imported = await Verify(json.Select(record => new FileInfo(
                                                                  record["@id"] + ".json",
                                                                  Encoding.UTF8.GetBytes(record.ToString()),
                                                                  ContentTypes.JSON
                                                              )));

            Assert.That(imported, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(imported));

            Assert.Multiple(() => {

                foreach (var result in new[] { merged, (ChargeTransparencyRecord) imported })
                {
                    Assert.That(result.Begin,                                       Is.EqualTo("2026-10-15T12:00:00+02:00"));
                    Assert.That(result.End,                                         Is.EqualTo("2026-10-15T11:00:00Z"));
                    Assert.That(result.PublicKeys.      Select(key     => key.Value),  Is.EqualTo(new[] { "0", "1" }));
                    Assert.That(result.Contracts.       Select(contract => contract.Id), Is.EqualTo(new[] { "contract-0", "contract-1" }));
                    Assert.That(result.ChargingSessions.Select(session  => session.Id),  Is.EqualTo(new[] { "session-0", "session-1" }));
                    Assert.That(result.Description?[Languages.en],                  Is.EqualTo("0"));
                    Assert.That(result.Description?.Count,                          Is.EqualTo(1));
                }

            });

        }

        #endregion

        #region InstantForMerge_reads_bare_timestamps_as_UTC(...)

        [TestCase("2026-10-15T12:00:00+02:00",  "2026-10-15T10:00:00Z")]
        [TestCase("2026-10-15T11:00:00",        "2026-10-15T11:00:00Z")]
        [TestCase("2026-10-15T11:00:00,500Z",   "2026-10-15T11:00:00.5Z")]
        public void InstantForMerge_reads_bare_timestamps_as_UTC(String Timestamp, String ExpectedUTC)

            => Assert.That(ChargeTransparencyRecordMerger.InstantForMerge(Timestamp),
                           Is.EqualTo(DateTimeOffset.Parse(ExpectedUTC, System.Globalization.CultureInfo.InvariantCulture)));

        #endregion


        #region Parallel_imports_keep_each_session_bound_to_its_own_meter()

        [Test]
        public async Task Parallel_imports_keep_each_session_bound_to_its_own_meter()
        {

            String[] fixtures = [ "chargeIT/chargeIT-Testdata-02.chargy", "chargeIT/bsm/bsm-ws36a-good.json" ];

            var results = await Task.WhenAll(fixtures.Select(fixture => VerifyFixtures([ fixture ])));

            Assert.That(results[0], Is.Not.SameAs(results[1]));

            var identities = results.Select(result => {

                                 Assert.That(result, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(result));

                                 var record   = (ChargeTransparencyRecord) result;
                                 var session  = record.ChargingSessions[0];

                                 Assert.That(session.CTR,                         Is.SameAs(record));
                                 Assert.That(session.VerificationResult?.Status,  Is.EqualTo(SessionVerificationResult.ValidSignature));

                                 return new[] { session.Id, session.Measurements[0].EnergyMeterId };

                             }).ToArray();

            Assert.That(identities, Is.EqualTo(new[] {
                                        new[] { "1546961267168:463645022654661183:1", "0901454D4800007F9F3E" },
                                        new[] { "001BZR1521070003-1638272327",        "001BZR1521070003"     }
                                    }));

        }

        #endregion

    }

}
