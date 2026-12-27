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

using System.Globalization;
using System.Text;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using NUnit.Framework;

using Org.BouncyCastle.Crypto;

using cloud.charging.open.chargy.Formats.OCMF;

using FileInfo = cloud.charging.open.chargy.FileInfo;

#endregion

namespace cloud.charging.open.chargy.tests.Formats
{

    /// <summary>
    /// Several charging sessions within one OCMF file, gaps of the pagination
    /// counter, and single readings of a further register.
    ///
    /// Ported from upstream's OCMFTransactions.tests.ts (ChargyCore.TS abfdc36).
    /// </summary>
    [TestFixture]
    public class OCMFTransactionsTests : AChargyTests
    {

        #region (private) Helpers

        private const SessionVerificationResult Valid    = SessionVerificationResult.ValidSignature;
        private const String                    Further  = "1-b:1.9.0";

        private static readonly AsymmetricCipherKeyPair  keyPair  = OCMFTestSigner.NewKeyPair("secp256r1");
        private static readonly String                   key      = OCMFTestSigner.PublicKeyHEX(keyPair);

        private sealed record Reading(String Time, String? TX, Int32 RV, String RI = "1-b:1.8.0");

        /// <summary>
        /// Signs what a meter would, one document per call. Times are hours and minutes of one day.
        /// </summary>
        private static String Signed(String PG, Reading[] Readings, JObject? Fields = null)
        {

            var payload = new JObject {
                              ["FV"] = "1.0",  ["GI"] = "Test",     ["GS"] = "GATEWAY-1",   ["PG"] = PG,
                              ["MV"] = "Test", ["MM"] = "Meter",    ["MS"] = "METER-1",
                              ["IS"] = true,   ["IL"] = "VERIFIED", ["IF"] = new JArray(),  ["IT"] = "ISO14443", ["ID"] = "USER-1",
                              ["RD"] = new JArray(Readings.Select(reading => {

                                  var json = new JObject { ["TM"] = $"2026-01-01T{reading.Time}:00,000+0000 S" };

                                  if (reading.TX is not null)
                                      json["TX"] = reading.TX;

                                  json["RV"] = reading.RV;
                                  json["RI"] = reading.RI;
                                  json["RU"] = "kWh";
                                  json["EF"] = "";
                                  json["ST"] = "G";

                                  return json;

                              }))
                          };

            foreach (var field in Fields?.Properties() ?? [])
                payload[field.Name] = field.Value.DeepClone();

            var text = payload.ToString(Formatting.None);

            return $"OCMF|{text}|{{\"SA\":\"ECDSA-secp256r1-SHA256\",\"SD\":\"{OCMFTestSigner.Sign(keyPair, text)}\"}}";

        }

        private static async Task<ChargeTransparencyRecord> Import(String Name, String Text)
        {

            var result = await Verify([ new FileInfo(Name, Encoding.UTF8.GetBytes(Text)) ]);

            Assert.That(result, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(result));

            return (ChargeTransparencyRecord) result;

        }

        private static Task<ChargeTransparencyRecord> Parse(params String[] Documents)

            => Import(
                   "record.xml",
                   "<values>" + String.Concat(Documents.Select(document =>
                       $"<value><signedData format=\"OCMF\" encoding=\"plain\">{document}</signedData><publicKey encoding=\"plain\">{key}</publicKey></value>")) + "</values>"
               );

        private static Object ParseDirectly(Boolean ExactEnvelope, params String[] Documents)

            => new OCMFFormat(I18NDictionary.Default()).TryParse(Documents, key, "hex", null, ExactEnvelope);

        /// <summary>
        /// The readings of each session, e.g. "B 10, E 20".
        /// </summary>
        private static String[] Shown(ChargeTransparencyRecord Record)

            => [.. Record.ChargingSessions.Select(session => String.Join(", ",
                   session.Measurements.SelectMany(measurement => measurement.Values).Select(value =>
                       ((value as OCMFMeasurementValue)?.Transaction ?? value.FormatProperties?["transaction"]?.Value<String>() ?? "-") +
                       " " + value.Value.ToString(CultureInfo.InvariantCulture)))) ];

        private static String?[] Completeness(ChargeTransparencyRecord Record)
            => [.. Record.ChargingSessions.Select(session => session.Dimensions?.Completeness) ];

        private static SessionVerificationResult?[] Statuses(ChargeTransparencyRecord Record)
            => [.. Record.ChargingSessions.Select(session => session.VerificationResult?.Status) ];

        private static String?[] ErrorCodes(ChargeTransparencyRecord Record)
            => [.. Record.Errors.Select(error => error.Code) ];

        private static readonly Reading[] one  = [ new ("10:00", "B", 10), new ("11:00", "E", 20) ];
        private static readonly Reading[] two  = [ new ("12:00", "B", 50), new ("13:00", "E", 55) ];

        #endregion


        #region Several charging sessions within one OCMF file

        [Test]
        public async Task TwoSessionsOfTheSameUserAtTheSameMeter_AreKeptApart()
        {

            var record = await Parse(Signed("T1", one), Signed("T2", two));

            Assert.Multiple(() => {
                Assert.That(Shown       (record),  Is.EqualTo(new[] { "B 10, E 20", "B 50, E 55" }));
                Assert.That(Statuses    (record),  Is.EqualTo(new[] { Valid, Valid }));
                Assert.That(Completeness(record),  Is.EqualTo(new[] { "complete", "complete" }));
                Assert.That(record.ChargingSessions.Select(session => session.Begin), Is.EqualTo(new[] { "2026-01-01T10:00:00.000+00:00", "2026-01-01T12:00:00.000+00:00" }));
                Assert.That(record.ChargingSessions.Select(session => session.End),   Is.EqualTo(new[] { "2026-01-01T11:00:00.000+00:00", "2026-01-01T13:00:00.000+00:00" }));
                Assert.That(record.Begin,          Is.EqualTo("2026-01-01T10:00:00.000+00:00"));
                Assert.That(record.End,            Is.EqualTo("2026-01-01T13:00:00.000+00:00"));
                Assert.That(record.Status,         Is.EqualTo(Valid));
                Assert.That(record.Errors,         Is.Empty);
                Assert.That(record.ChargingStations, Has.Count.EqualTo(1), "The same station is listed once");
                Assert.That(record.ChargingSessions.All(session => ReferenceEquals(session.CTR, record)));
            });

        }

        [Test]
        public async Task TheSessionsOfEveryUser_AreShown()
        {

            var documents  = new[] {
                                 Signed("T2", two, new JObject { ["ID"] = "USER-2", ["TT"] = "two" }),
                                 Signed("T1", one, new JObject { ["TT"] = "one" })
                             };
            var record     = await Parse(documents);

            Assert.Multiple(() => {
                Assert.That(Shown(record),  Is.EqualTo(new[] { "B 50, E 55", "B 10, E 20" }));
                Assert.That(record.ChargingSessions.Select(session => session.AuthorizationStart?.Id),  Is.EqualTo(new[] { "USER-2", "USER-1" }));
                Assert.That(record.ChargingTariffs. Select(tariff  => tariff.Id),                       Is.EqualTo(new[] { "two", "one" }));
                Assert.That(record.Begin,   Is.EqualTo("2026-01-01T10:00:00.000+00:00"));
            });

            // What the sessions state differently does not describe the whole record.
            var ocmf = ((OCMFChargeTransparencyRecord) ParseDirectly(false, documents)).OCMF;

            Assert.Multiple(() => {
                Assert.That(ocmf.MeterSerial,  Is.EqualTo("METER-1"));
                Assert.That(ocmf.TariffText,   Is.Null);
            });

        }

        [Test]
        public async Task SeparateStartAndEndDocuments_ArePairedByTheirCounters()
        {

            var b1 = Signed("T9",  [ new ("10:00", "B", 10) ]);
            var e1 = Signed("T10", [ new ("11:00", "E", 20) ]);
            var b2 = Signed("T11", [ new ("12:00", "B", 50) ]);
            var e2 = Signed("T12", [ new ("13:00", "R", 55) ]);

            var ordered   = await Parse(b1, e1, b2, e2);
            var mixed     = await Parse(b2, b1, e2, e1);
            // The order within a session stays as given, and is judged as for a file of its own.
            var reversed  = await Parse(e2, b1, e1, b2);
            var alone     = await Parse(e2, b2);

            Assert.Multiple(() => {
                Assert.That(Shown   (ordered),   Is.EqualTo(new[] { "B 10, E 20", "B 50, R 55" }));
                Assert.That(Shown   (mixed),     Is.EqualTo(new[] { "B 50, R 55", "B 10, E 20" }));
                Assert.That(Statuses(mixed),     Is.EqualTo(new[] { Valid, Valid }));
                Assert.That(Shown   (reversed),  Is.EqualTo(new[] { "R 55, B 50", "B 10, E 20" }));
                Assert.That(Statuses(reversed),  Is.EqualTo(new[] { Statuses(alone)[0], Valid }));
            });

        }

        [Test]
        public async Task SessionsOfAClockThatWasNeverSet_AreSeparated()

            => Assert.That(
                   Shown(await Parse(
                       Signed("T1", [ new ("00:00", "B", 10) ]), Signed("T2", [ new ("00:00", "E", 20) ]),
                       Signed("T3", [ new ("00:00", "B", 50) ]), Signed("T4", [ new ("00:00", "E", 55) ]))),
                   Is.EqualTo(new[] { "B 10, E 20", "B 50, E 55" })
               );

        [Test]
        public async Task AStartReadingSignedAgainWithTheEnd_StaysInOneSession()

            => Assert.That(
                   Shown(await Parse(Signed("T1", [ new ("10:00", "B", 10) ]), Signed("T2", one))),
                   Is.EqualTo(new[] { "B 10, B 10, E 20" })
               );

        [Test]
        public async Task ACompleteRecordAfterItsSeparateParts_StaysInOneSession()

            => Assert.That(
                   Shown(await Parse(
                       Signed("T1", [ new ("10:00", "B", 10) ]),
                       Signed("T2", [ new ("11:00", "E", 20) ]),
                       Signed("T3", one))),
                   Has.Length.EqualTo(1)
               );

        [Test]
        public async Task ReadingsAfterAnEnd_AreNotAddedToTheSessionBefore()
        {

            var record = await Parse(Signed("T1", one), Signed("T3", [ new ("12:30", "C", 52), new ("13:00", "E", 55) ]));

            Assert.Multiple(() => {
                Assert.That(Shown       (record),  Is.EqualTo(new[] { "B 10, E 20", "C 52, E 55" }));
                Assert.That(Completeness(record),  Is.EqualTo(new[] { "complete", "incomplete" }));
            });

        }

        [Test]
        public async Task TwoBegins_AreSeparatedEvenWhenAVendorRepeatsTheCounter()
        {

            var record = await Parse(
                             Signed("T7", [ new ("10:00", "B", 10) ]), Signed("T7", [ new ("11:00", "E", 20) ]),
                             Signed("T7", [ new ("12:00", "B", 50) ]), Signed("T7", [ new ("13:00", "E", 55) ]));

            Assert.Multiple(() => {
                Assert.That(Shown       (record),  Is.EqualTo(new[] { "B 10, E 20", "B 50, E 55" }));
                Assert.That(Completeness(record),  Is.EqualTo(new[] { "complete", "complete" }));
            });

        }

        [Test]
        public async Task FiscalReadings_AreKeptOutOfSeveralSessions()
        {

            var fiscal   = Signed("F1", [ new ("11:30", null, 30) ]);
            var single   = await Parse(Signed("T1", one), fiscal);
            var several  = await Parse(Signed("T1", one), fiscal, Signed("T2", two));

            Assert.Multiple(() => {
                Assert.That(Shown(single),   Is.EqualTo(new[] { "B 10, E 20, - 30" }));
                Assert.That(Shown(several),  Is.EqualTo(new[] { "B 10, E 20", "- 30", "B 50, E 55" }));
            });

        }

        [Test]
        public async Task ASession_HasTheSameIdWithinAFileAndOnItsOwn()
        {

            var documents  = new[] { Signed("T1", one), Signed("T2", two) };
            var together   = await Parse(documents);
            var first      = await Parse(documents[0]);
            var second     = await Parse(documents[1]);
            var ids        = together.ChargingSessions.Select(session => session.Id).ToArray();

            Assert.Multiple(() => {
                Assert.That(ids, Is.EqualTo(new[] { first.ChargingSessions[0].Id, second.ChargingSessions[0].Id }));
                Assert.That(ids, Is.Unique);
            });

        }

        [Test]
        public async Task EachSession_IsVerifiedOnItsOwn()
        {

            var record = await Parse(Signed("T1", one), Signed("T2", two).Replace("\"RV\":55", "\"RV\":95"));

            Assert.Multiple(() => {
                Assert.That(Statuses(record),  Is.EqualTo(new[] { Valid, SessionVerificationResult.InvalidSignature }));
                Assert.That(record.Status,     Is.Not.EqualTo(Valid));
            });

        }

        [Test]
        public async Task SessionsThatCannotBeRead_AreReportedInsteadOfDropped()
        {

            var record = await Parse(Signed("T1", one), Signed("T2", two, new JObject { ["FV"] = "9.9" }));

            Assert.Multiple(() => {
                Assert.That(Shown     (record),  Is.EqualTo(new[] { "B 10, E 20" }));
                Assert.That(ErrorCodes(record),  Is.EqualTo(new[] { "OCMF_RECORDS_UNREADABLE" }));
                Assert.That(record.Errors[0].ToJSON()["message"]?["de"]?.Value<String>(), Does.Contain("Nicht alle OCMF-Datensätze"));
            });

        }

        /// <summary>
        /// Upstream has refused unknown versions since before this port, which read them.
        /// </summary>
        [Test]
        public void AnUnknownOCMFVersion_IsRefused()
        {

            foreach (var version in new JToken[] { "9.9", "", 1.0 })
                Assert.That(ParseDirectly(false, Signed("T1", one, new JObject { ["FV"] = version })),
                            Is.InstanceOf<SessionCryptoResult>().With.Property("Status").EqualTo(SessionVerificationResult.InvalidSessionFormat));

        }

        [Test]
        public async Task DataThatIsNoCompleteDocument_IsReportedBesideAReadableSession()
        {

            var good      = Signed("T1", one);
            var next      = Signed("T2", two);
            var unsigned  = next[..next.LastIndexOf('|')];
            var alone     = await Parse(good);

            Assert.That(alone.Errors, Is.Empty);

            foreach (var rest in new[] { unsigned, "garbage" })
            {

                var record = await Parse(good, rest);

                Assert.Multiple(() => {
                    Assert.That(ErrorCodes(record),              Is.EqualTo(new[] { "OCMF_RECORDS_UNREADABLE" }));
                    Assert.That(record.ChargingSessions[0].Id,   Is.EqualTo(alone.ChargingSessions[0].Id));
                });

            }

            static Int32 Errors(params String[] Documents)
                => ((ChargeTransparencyRecord) ParseDirectly(false, Documents)).Errors.Count;

            Assert.Multiple(() => {
                Assert.That(Errors(good + "\n" + next),                         Is.Zero);
                Assert.That(Errors(good + "\n" + unsigned),                     Is.EqualTo(1));
                Assert.That(Errors("Your receipt:\n" + good + "\n", " "),       Is.Zero);
            });

        }

        [Test]
        public void AnInvalidCounter_IsNamedInsteadOfGuessingAnOrder()

            => Assert.That(ParseDirectly(false, Signed("T1", one), Signed("X2", two)),
                           Is.InstanceOf<SessionCryptoResult>().With.Property("Status").EqualTo(SessionVerificationResult.InvalidSessionFormat));

        [Test]
        public async Task AnOCPIEnvelope_DescribesOneSessionAndRefusesTwo()
        {

            var documents  = new[] { Signed("T1", one), Signed("T2", two) };

            var envelope   = new JObject {
                                 ["encoding_method"]  = "OCMF",
                                 ["public_key"]       = key,
                                 ["signed_values"]    = new JArray(documents.Select(document => new JObject {
                                                            ["nature"] = "", ["plain_data"] = "", ["signed_data"] = document
                                                        }))
                             };

            var result     = await Verify([ new FileInfo("cdr.json", Encoding.UTF8.GetBytes(envelope.ToString(Formatting.None))) ]);

            Assert.Multiple(() => {
                Assert.That(ParseDirectly(true, documents[0]),  Is.InstanceOf<ChargeTransparencyRecord>());
                Assert.That(ParseDirectly(true, documents),     Is.InstanceOf<SessionCryptoResult>().With.Property("Status").EqualTo(SessionVerificationResult.InvalidSessionFormat));
                Assert.That(result,                             Is.Not.InstanceOf<ChargeTransparencyRecord>());
            });

        }

        [Test]
        public async Task EverySession_IsVerifiedAgainAfterAnExportAsCTRJSON()
        {

            var record  = await Parse(Signed("T1", one), Signed("T2", two, new JObject { ["ID"] = "USER-2" }));
            var again   = await Import("exported.json", record.ToJSON().ToString(Formatting.None));

            Assert.Multiple(() => {
                Assert.That(Shown       (again),  Is.EqualTo(new[] { "B 10, E 20", "B 50, E 55" }));
                Assert.That(Statuses    (again),  Is.EqualTo(new[] { Valid, Valid }));
                Assert.That(Completeness(again),  Is.EqualTo(new[] { "complete", "complete" }));
            });

        }

        #endregion

        #region Pagination

        [Test]
        public async Task AMissingDocument_MakesASessionIncompleteWhileItsSignaturesStayValid()
        {

            var begin    = Signed("T4", [ new ("10:00", "B", 10) ]);
            var between  = Signed("T5", [ new ("10:30", "C", 15) ]);
            var end      = Signed("T6", [ new ("11:00", "E", 20) ]);

            var whole    = await Parse(begin, between, end);
            var gap      = await Parse(begin, end);
            var again    = await Import("exported.json", gap.ToJSON().ToString(Formatting.None));

            Assert.Multiple(() => {
                Assert.That(Completeness(whole),  Is.EqualTo(new[] { "complete" }));
                Assert.That(Completeness(gap),    Is.EqualTo(new[] { "incomplete" }));
                Assert.That(Statuses    (gap),    Is.EqualTo(new[] { Valid }));
                Assert.That(gap.ChargingSessions[0].Dimensions?.Signature, Is.EqualTo("valid"));
                Assert.That(Completeness(again),  Is.EqualTo(new[] { "incomplete" }));
            });

        }

        [Test]
        public async Task TheDocumentsOfTheSession_CountNotThoseOfASingleRegister()
        {

            const String other = "1-b:2.8.0";

            var record = await Parse(
                             Signed("T4", [ new ("10:00", "B", 10), new ("10:00", "B", 1, other) ]),
                             Signed("T5", [ new ("10:30", "C", 15) ]),
                             Signed("T6", [ new ("11:00", "E", 20), new ("11:00", "E", 2, other) ]));

            Assert.That(Completeness(record), Is.EqualTo(new[] { "complete" }));

        }

        [Test]
        public async Task ADocumentWithoutATransactionReference_CountsButNoFiscalOne()
        {

            var begin        = Signed("T4", [ new ("10:00", "B", 10) ]);
            var end          = Signed("T6", [ new ("11:00", "E", 20) ]);
            var transaction  = await Parse(begin, Signed("T5", [ new ("10:30", null, 15) ]), end);
            var fiscal       = await Parse(begin, Signed("F5", [ new ("10:30", null, 15) ]), end);

            Assert.Multiple(() => {
                Assert.That(Completeness(transaction),  Is.EqualTo(new[] { "not-evaluated" }));
                Assert.That(Completeness(fiscal),       Is.EqualTo(new[] { "incomplete" }));
            });

        }

        [Test]
        public async Task DocumentsOfOneSession_MayShareACounter()

            => Assert.That(
                   Completeness(await Parse(Signed("T42", [ new ("10:00", "B", 10) ]), Signed("T42", [ new ("11:00", "E", 20) ]))),
                   Is.EqualTo(new[] { "complete" })
               );

        #endregion

        #region A single reading of a further register

        [Test]
        public async Task AKEBARecordOnItsOwn_IsValidAndComplete()
        {

            var text    = ReadTextFixture("KEBA/KEBA_container.xml");
            var record  = await Import("keba.xml", text[..(text.IndexOf("</value>", StringComparison.Ordinal) + "</value>".Length)] + "</values>");

            Assert.Multiple(() => {
                Assert.That(Shown       (record),  Is.EqualTo(new[] { "B 1234.56, E 1234.56, E 0" }));
                Assert.That(Statuses    (record),  Is.EqualTo(new[] { Valid }));
                Assert.That(Completeness(record),  Is.EqualTo(new[] { "complete" }));
            });

        }

        [Test]
        public async Task AFurtherReading_NeedsTheBeginAndTheEndInTheSameSignedDocument()
        {

            var separate  = await Parse(Signed("T1", [ new ("10:00", "B", 10) ]),
                                        Signed("T2", [ new ("11:00", "E", 20), new ("11:00", "E", 0, Further) ]));
            var divided   = await Parse(Signed("T1", [ new ("10:00", "B", 10), new ("11:00", "E", 0, Further) ]));

            Assert.Multiple(() => {
                Assert.That(Statuses    (separate),  Is.EqualTo(new[] { SessionVerificationResult.AtLeastTwoMeasurementsRequired }));
                Assert.That(Completeness(separate),  Is.EqualTo(new[] { "incomplete" }));
                Assert.That(Statuses    (divided),   Is.EqualTo(new[] { SessionVerificationResult.AtLeastTwoMeasurementsRequired }));
            });

        }

        [Test]
        public async Task AReadingRemovedFromAnExportedRecord_IsNotExcused()
        {

            var record    = await Parse(Signed("T1", [ .. one, new ("10:00", "B", 1, Further), new ("11:00", "E", 2, Further) ]));

            Assert.That(Statuses(record), Is.EqualTo(new[] { Valid }));

            var exported  = ChargyLib.ParseJSON(record.ToJSON().ToString(Formatting.None));
            var series    = (JArray) exported["chargingSessions"]![0]!["measurements"]!.Single(measurement => measurement["obis"]!.Value<String>() == Further)["values"]!;

            series.RemoveAt(0);
            // The unsigned copy of the payload in the file claims that nothing is missing.
            ((JArray) series[0]["ocmfDocument"]!["payload"]!["RD"]!).RemoveAt(2);

            var again     = await Import("exported.json", exported.ToString(Formatting.None));

            Assert.Multiple(() => {
                Assert.That(Shown       (again),  Is.EqualTo(new[] { "B 10, E 20, E 2" }));
                Assert.That(Statuses    (again),  Is.EqualTo(new[] { SessionVerificationResult.AtLeastTwoMeasurementsRequired }));
                Assert.That(Completeness(again),  Is.EqualTo(new[] { "incomplete" }));
            });

        }

        [Test]
        public async Task AChangedFurtherReading_IsNotAccepted()
        {

            var changed = Signed("T1", [ .. one, new ("11:00", "E", 0, Further) ]).Replace("\"RV\":0,", "\"RV\":7,");

            Assert.That(changed,                         Does.Contain("\"RV\":7,"));
            Assert.That(Statuses(await Parse(changed)),  Is.EqualTo(new[] { SessionVerificationResult.InvalidSignature }));

        }

        #endregion

    }

}
