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

using Newtonsoft.Json.Linq;

using NUnit.Framework;

#endregion

namespace cloud.charging.open.chargy.tests
{

    /// <summary>
    /// What is said about a session besides its one status: who signed what, whether
    /// both ends of the transaction are there, and whether the times are in order.
    ///
    /// Ported from upstream's SessionVerification.tests.ts, with the dimensions of
    /// PTBContainer.tests.ts and CTRJSONReverification.tests.ts.
    /// </summary>
    [TestFixture]
    public class SessionDimensionsTests : AChargyTests
    {

        #region Data

        private const String FormatContexts  = "https://open.charging.cloud/contexts/SessionSignatureFormats/";

        private const String Start           = "2026-01-01T10:00:00.001+01:00";
        private const String End             = "2026-01-01T09:00:00.002Z";

        #endregion

        #region (private) Helpers

        private static async Task<SessionDimensions> DimensionsOf(String Name, Byte[] Data, String? MIMEType = null)
        {

            var result = await Verify([ new FileInfo(Name, Data, MIMEType ?? MIMETypeOf(Name)) ]);

            Assert.That(result, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(result));

            return ((ChargeTransparencyRecord) result).ChargingSessions[0].Dimensions
                       ?? throw new AssertionException("The session has no dimensions");

        }

        private static Task<SessionDimensions> DimensionsOf(JObject Record)

            => DimensionsOf("session.json", Encoding.UTF8.GetBytes(Record.ToString()));

        private static Int32[] Counts(SessionDimensions Dimensions)

            => [ Dimensions.Readings.Count(reading => reading.Outcome == "valid"),
                 Dimensions.Readings.Count(reading => reading.Outcome == "invalid"),
                 Dimensions.Readings.Count(reading => reading.Outcome == "not-evaluated") ];

        private static JObject Record(String Format, params JObject[] Measurements)

            => new() {
                   ["@id"]               = "test",
                   ["@context"]          = "https://open.charging.cloud/contexts/CTR+json",
                   ["chargingSessions"]  = new JArray(
                                               new JObject {
                                                   ["@id"]           = "1",
                                                   ["@context"]      = FormatContexts + Format,
                                                   ["measurements"]  = new JArray(Measurements)
                                               }
                                           )
               };

        private static JObject Series(String?[] Transactions, params String[] Timestamps)
        {

            var timestamps = Timestamps.Length > 0 ? Timestamps : [ Start, End ];

            return new JObject {
                       ["energyMeterId"]  = "M1",
                       ["name"]           = "ENERGY_TOTAL",
                       ["obis"]           = "1.8.0",
                       ["unit"]           = "Wh",
                       ["scale"]          = 0,
                       ["values"]         = new JArray(Transactions.Select((transaction, i) => {

                                                var value = new JObject {
                                                                ["timestamp"]  = timestamps[i],
                                                                ["value"]      = i
                                                            };

                                                if (transaction is not null)
                                                    value["transaction"] = transaction;

                                                return value;

                                            }))
                   };

        }

        private static Task<SessionDimensions> Structural(params JObject[] Measurements)

            => DimensionsOf(Record("OCMFv1.0+json", Measurements));

        #endregion


        #region ChargePoint signs the session and not its readings

        [TestCase("0024b1000002e300_2.chargy",                     "valid",          "used")]
        [TestCase("0024b1000002e300_2_123017065_payload.tar.bz2",  "not-evaluated",  "missing")]
        public async Task SeparatesTheChargePointSessionSignatureFromTheReadings(String File, String Signature, String PublicKey)
        {

            var path        = "ChargePoint/Testdata-2020-02/" + File;
            var dimensions  = await DimensionsOf(path, ReadBinaryFixture(path));

            Assert.Multiple(() => {
                Assert.That(dimensions.SignatureScope,  Is.EqualTo("session"));
                Assert.That(dimensions.Signature,       Is.EqualTo(Signature));
                Assert.That(dimensions.PublicKey,       Is.EqualTo(PublicKey));
                Assert.That(dimensions.KeyTrust,        Is.EqualTo("not-evaluated"));
                Assert.That(Counts(dimensions),         Is.EqualTo(new[] { 0, 0, 2 }));
            });

        }

        [Test]
        public async Task AChangedChargePointSessionSignatureInventsNoFailedReading()
        {

            var path      = "ChargePoint/Testdata-2020-02/0024b1000002e300_2.chargy";
            var original  = ReadTextFixture(path);
            var changed   = original.Replace("303c021c2340aa91", "303c021c2340aa92");

            Assert.That(changed, Is.Not.EqualTo(original));

            var dimensions = await DimensionsOf(path, Encoding.UTF8.GetBytes(changed));

            Assert.Multiple(() => {
                Assert.That(dimensions.SignatureScope,  Is.EqualTo("session"));
                Assert.That(dimensions.Signature,       Is.EqualTo("invalid"));
                Assert.That(Counts(dimensions),         Is.EqualTo(new[] { 0, 0, 2 }));
            });

        }

        #endregion

        #region A rejected format is no unknown one

        [Test]
        public async Task ARejectedFormatIsDifferentFromAnUnknownOne()
        {

            var rejected = await DimensionsOf(Record("EDL40+json"));

            Assert.Multiple(() => {
                Assert.That(rejected.Format,     Is.EqualTo("invalid"));
                Assert.That(rejected.Signature,  Is.EqualTo("not-evaluated"));
            });

            var unknown = await DimensionsOf(Record("SomethingElse+json", Series([ "B", "E" ])));

            Assert.Multiple(() => {
                Assert.That(unknown.Format,          Is.EqualTo("unknown"));
                Assert.That(unknown.SignatureScope,  Is.EqualTo("unknown"));
                Assert.That(unknown.Signature,       Is.EqualTo("not-evaluated"));
            });

        }

        #endregion


        // The structure is read from the values shown, whatever the signatures say about them.

        #region Both ends of an OCMF transaction

        [TestCase("E")]
        [TestCase("L")]
        [TestCase("R")]
        [TestCase("A")]
        [TestCase("P")]
        public async Task EveryOCMFEndCodeCompletesASessionWithoutMakingItAuthentic(String Stop)
        {

            var dimensions = await Structural(Series([ "B", Stop ]));

            Assert.Multiple(() => {
                Assert.That(dimensions.Completeness,    Is.EqualTo("complete"));
                Assert.That(dimensions.TimestampOrder,  Is.EqualTo("increasing"));
                Assert.That(dimensions.Signature,       Is.EqualTo("not-evaluated"));
            });

        }

        [TestCase("B")]
        [TestCase("E")]
        public async Task ASecondBoundaryInsideASeriesIsIncomplete(String Transaction)

            => Assert.That((await Structural(Series([ "B", Transaction, "E" ], Start, End, End))).Completeness,
                           Is.EqualTo("incomplete"));

        [Test]
        public async Task AMissingEndIsDifferentFromAReadingWithoutAReference()
        {

            Assert.That((await Structural(Series([ "B", null ]))).Completeness,
                        Is.EqualTo("incomplete"));

            Assert.That((await Structural(Series([ "B", null, "E" ], Start, End, "2026-01-01T10:00:00Z"))).Completeness,
                        Is.EqualTo("not-evaluated"));

        }

        #endregion

        #region The order of the times

        [TestCase("2026-01-01T12:00:00")]
        [TestCase("2026-02-30T12:00:00Z")]
        [TestCase("invalid")]
        [TestCase("2026-01-01T12:00:00.1234Z")]
        public async Task NoInstantIsInferredFrom(String Timestamp)

            => Assert.That((await Structural(Series([ "B", "E" ], Start, Timestamp))).TimestampOrder,
                           Is.EqualTo("not-evaluated"));

        /// <summary>
        /// OCMF writes a comma before the fraction and no colon in the offset.
        /// </summary>
        [TestCase("2026-01-01T12:00:00,5Z",         "increasing")]
        [TestCase("2026-01-01T12:00:00,000+0200",   "increasing")]
        [TestCase("2026-01-01T09:00:00.001+0000",   "non-increasing")]
        [TestCase("2026-01-01T10:00:00,001+0100",   "non-increasing")]
        public async Task TheTimesOfOCMFAreInstants(String Timestamp, String Order)

            => Assert.That((await Structural(Series([ "B", "E" ], "2026-01-01T10:00:00.002+01:00", Timestamp))).TimestampOrder,
                           Is.EqualTo(Order));

        [Test]
        public async Task AFailureIsKeptAcrossOtherSeriesInEitherOrder()
        {

            JObject Good()     => Series([ "B", "E" ]);
            JObject Skipped()  => Series([ "B" ]);
            JObject Bad()      => Series([ "E", "B" ], End, Start);

            foreach (var order in new JObject[][] { [ Good(), Skipped(), Bad() ], [ Bad(), Skipped(), Good() ] })
            {

                var dimensions = await Structural(order);

                Assert.Multiple(() => {
                    Assert.That(dimensions.Completeness,    Is.EqualTo("incomplete"));
                    Assert.That(dimensions.TimestampOrder,  Is.EqualTo("non-increasing"));
                    Assert.That(Counts(dimensions),         Is.EqualTo(new[] { 0, 0, 5 }));
                });

            }

        }

        #endregion


        #region A signed OCMF session

        private const String CompletedSession = "POISession/completed-session-with-evse-proof.chargy";

        private static async Task<ChargingSession> Session(JObject Container, ValidationRules? Rules = null)
        {

            var result = await Verify([ new FileInfo("session.json", Encoding.UTF8.GetBytes(Container.ToString(Newtonsoft.Json.Formatting.None)), "application/json") ], Rules);

            Assert.That(result, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(result));

            return ((ChargeTransparencyRecord) result).ChargingSessions.Single();

        }

        /// <summary>
        /// PTBContainer.tests.ts:105: the digests were computed without Chargy.
        /// </summary>
        [Test]
        public async Task ACompleteSessionAgainstAnIndependentCheckOfItsSignatures()
        {

            var container  = ChargyLib.ParseJSON(ReadTextFixture(CompletedSession));
            var session    = await Session(container);
            var values     = session.Measurements.Single().Values;

            using var key = System.Security.Cryptography.ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String((String) container["publicKey"]!), out _);

            foreach (var (field, index, digest) in new[] {
                         ("ocmfBegin", 0, "d19a88d74b7c9a87635dec91595270d67678fdba1ed1d05dd0caaa93ca544212"),
                         ("ocmfEnd",   1, "5c46b318d4b3231c227df585f1065da465e3b28acab3e39e56365297f02874dc")
                     })
            {

                var raw        = (String) container[field]!;
                var split      = raw.LastIndexOf('|');
                var payload    = Encoding.UTF8.GetBytes(raw["OCMF|".Length..split]);
                var signature  = Convert.FromHexString((String) ChargyLib.ParseJSON(raw[(split + 1)..])["SD"]!);

                Assert.Multiple(() => {
                    Assert.That(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(payload)),  Is.EqualTo(digest));
                    Assert.That(key.VerifyData(payload, signature, System.Security.Cryptography.HashAlgorithmName.SHA256,
                                               System.Security.Cryptography.DSASignatureFormat.Rfc3279DerSequence),  Is.True);
                    Assert.That(values[index].Result?.Status,                                                     Is.EqualTo(VerificationResult.ValidSignature));
                });

            }

            var dimensions = session.Dimensions!;

            Assert.Multiple(() => {
                Assert.That(values.Select(value => value.Value),  Is.EqualTo(new[] { 1000m, 1011m }));
                Assert.That(dimensions.VerifierStatus,            Is.EqualTo(SessionVerificationResult.ValidSignature));
                Assert.That(dimensions.Format,                    Is.EqualTo("recognized"));
                Assert.That(dimensions.Completeness,              Is.EqualTo("complete"));
                Assert.That(dimensions.TimestampOrder,            Is.EqualTo("increasing"));
                Assert.That(dimensions.SignatureScope,            Is.EqualTo("readings"));
                Assert.That(dimensions.Signature,                 Is.EqualTo("valid"));
                Assert.That(dimensions.PublicKey,                 Is.EqualTo("used"));
                Assert.That(Counts(dimensions),                   Is.EqualTo(new[] { 2, 0, 0 }));
            });

        }

        [TestCase(">",   "10",     "kWh",  true)]
        [TestCase(">",   "11",     "kWh",  false)]
        [TestCase(">=",  "11000",  "Wh",   true)]
        [TestCase(">",   "1500",   "kWh",  false)]
        public async Task TheEnergyRuleDoesNotTouchTheSignatures(String Operator, String Threshold, String Unit, Boolean Implausible)
        {

            var session = await Session(ChargyLib.ParseJSON(ReadTextFixture(CompletedSession)), TotalEnergyRule(Operator, Threshold, Unit));

            Assert.Multiple(() => {
                Assert.That(session.VerificationResult?.Status,             Is.EqualTo(Implausible ? SessionVerificationResult.InplausibleMeasurement : SessionVerificationResult.ValidSignature));
                Assert.That(session.Dimensions!.VerifierStatus,             Is.EqualTo(SessionVerificationResult.ValidSignature));
                Assert.That(session.Dimensions. Signature,                  Is.EqualTo("valid"));
                Assert.That(session.Dimensions. TotalEnergyPlausibility,    Is.EqualTo(Implausible ? "implausible" : "plausible"));
                Assert.That(Counts(session.Dimensions),                     Is.EqualTo(new[] { 2, 0, 0 }));
            });

        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task AMissingOrUnusableEnergyRuleIsNoPassedCheck(Boolean Unusable)
        {

            var session = await Session(ChargyLib.ParseJSON(ReadTextFixture(CompletedSession)),
                                        Unusable ? TotalEnergyRule(">", "10", "kW") : ValidationRules.Parse(new JObject()));

            Assert.Multiple(() => {
                Assert.That(session.VerificationResult?.Status,             Is.EqualTo(SessionVerificationResult.ValidSignature));
                Assert.That(session.Dimensions!.Signature,                  Is.EqualTo("valid"));
                Assert.That(session.Dimensions. TotalEnergyPlausibility,    Is.EqualTo("not-evaluated"));
            });

        }

        [TestCase("ocmfBegin")]
        [TestCase("ocmfEnd")]
        public async Task TheOtherReadingStaysValidWhenOneWasChanged(String Field)
        {

            var container  = ChargyLib.ParseJSON(ReadTextFixture(CompletedSession));
            var changed    = System.Text.RegularExpressions.Regex.Replace((String) container[Field]!, "\"RV\":\\d+", "\"RV\":1001");
            Assert.That(changed, Is.Not.EqualTo((String) container[Field]!));
            container[Field] = changed;

            var session     = await Session(container);
            var dimensions  = session.Dimensions!;

            Assert.Multiple(() => {
                Assert.That(session.VerificationResult?.Status,           Is.EqualTo(SessionVerificationResult.InvalidSignature));
                Assert.That(dimensions.Signature,                         Is.EqualTo("invalid"));
                Assert.That(dimensions.Completeness,                      Is.EqualTo("complete"));
                Assert.That(dimensions.TotalEnergyPlausibility,           Is.EqualTo("not-evaluated"));
                Assert.That(Counts(dimensions),                           Is.EqualTo(new[] { 1, 1, 0 }));
                Assert.That(session.Measurements.Single().Values.Select(value => value.Result?.Status),
                            Is.EqualTo(new VerificationResult?[] {
                                Field == "ocmfBegin" ? VerificationResult.InvalidSignature : VerificationResult.ValidSignature,
                                Field == "ocmfEnd"   ? VerificationResult.InvalidSignature : VerificationResult.ValidSignature
                            }));
            });

        }

        /// <summary>
        /// A record as an application writes it out, where one reading has lost its
        /// signed document. It is not counted as valid at either position.
        /// </summary>
        [TestCase(0)]
        [TestCase(1)]
        public async Task AReadingWithoutItsDocumentIsNeverCountedAsValid(Int32 Index)
        {

            var record    = (ChargeTransparencyRecord) await VerifyFixtures([ CompletedSession ]);
            var exported  = ChargyLib.ParseJSON(record.ToJSON().ToString(Newtonsoft.Json.Formatting.None));
            ((JObject) exported["chargingSessions"]![0]!["measurements"]![0]!["values"]![Index]!).Remove("ocmfDocument");

            var session     = await Session(exported);
            var dimensions  = session.Dimensions!;

            Assert.Multiple(() => {
                Assert.That(session.VerificationResult?.Status,    Is.Not.EqualTo(SessionVerificationResult.ValidSignature));
                Assert.That(dimensions.Signature,                  Is.EqualTo("partial"));
                Assert.That(Counts(dimensions),                    Is.EqualTo(new[] { 1, 0, 1 }));
                Assert.That(dimensions.Readings[Index].Outcome,    Is.EqualTo("not-evaluated"));
            });

        }

        [Test]
        public async Task ARepeatedStartDocumentIsNoCompleteTransaction()
        {

            var dimensions = await DimensionsOf("PTBContainer/ptb-ocmf-testdata-01.json", ReadBinaryFixture("PTBContainer/ptb-ocmf-testdata-01.json"));

            Assert.Multiple(() => {
                Assert.That(dimensions.Signature,       Is.EqualTo("valid"));
                Assert.That(dimensions.Completeness,    Is.EqualTo("incomplete"));
                Assert.That(dimensions.TimestampOrder,  Is.EqualTo("non-increasing"));
            });

        }

        #endregion

    }

}
