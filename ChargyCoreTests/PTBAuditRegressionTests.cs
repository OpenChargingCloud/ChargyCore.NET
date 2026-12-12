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

using cloud.charging.open.chargy.Formats;
using cloud.charging.open.chargy.Formats.Alfen;
using cloud.charging.open.chargy.Formats.EMH;
using cloud.charging.open.chargy.IO;

using FileInfo = cloud.charging.open.chargy.FileInfo;

#endregion

namespace cloud.charging.open.chargy.tests
{

    /// <summary>
    /// The regressions of the PTB audit hardening of ChargyCore.TS 0.19.0–0.19.2
    /// (the "PTB audit hardening regressions" of CoreBranchCoverage.tests.ts as
    /// of 0946b61): 64-bit meter readings, energy plausibility and conflicting
    /// meter keys.
    /// </summary>
    [TestFixture]
    public class PTBAuditRegressionTests : AChargyTests
    {

        #region Data

        private static readonly I18NDictionary i18n = I18NDictionary.Default();

        #endregion


        #region (private, static) WithValue(Original, Value)

        /// <summary>
        /// A copy of the given reading claiming another value, still attached to
        /// the same measurement — a reading tampered with after it was signed.
        /// </summary>
        private static MeasurementValue WithValue(MeasurementValue Original, Decimal Value)

            => new (
                   Original.Timestamp,
                   Value,
                   Original.Signatures,
                   Original.ValueDisplayPrefix,
                   Original.ValueDisplayPrecision,
                   Original.StatusMeter,
                   Original.SecondsIndex,
                   Original.PaginationId,
                   Original.LogBookIndex,
                   Original.StatusAdapter
               ) {
                   Measurement    = Original.Measurement,
                   PreviousValue  = Original.PreviousValue
               };

        #endregion


        #region SetUInt64D_and_SetInt64D_keep_their_ranges_apart(...)

        // Little-endian, as the meters write them. -1 and 2^64 - 1 share their
        // eight bytes, so each setter must refuse what belongs to the other.
        [TestCase("0",                       "0000000000000000")]
        [TestCase("18446744073709551615",    "ffffffffffffffff")]
        public void SetUInt64D_writes_the_unsigned_range(String Value, String ExpectedHEX)

            => Assert.That(ChargyLib.SetUInt64D(new Byte[8], Decimal.Parse(Value, System.Globalization.CultureInfo.InvariantCulture), 0, true), Is.EqualTo(ExpectedHEX));


        [TestCase("-1")]
        [TestCase("18446744073709551616")]
        [TestCase("1.5")]
        public void SetUInt64D_refuses_values_outside_the_unsigned_range(String Value)

            => Assert.That(() => ChargyLib.SetUInt64D(new Byte[8], Decimal.Parse(Value, System.Globalization.CultureInfo.InvariantCulture), 0, true),
                           Throws.InstanceOf<ArgumentOutOfRangeException>());


        [TestCase("-1",                      "ffffffffffffffff")]
        [TestCase("-9223372036854775808",    "0000000000000080")]
        [TestCase("9223372036854775807",     "ffffffffffffff7f")]
        public void SetInt64D_writes_the_signed_range(String Value, String ExpectedHEX)

            => Assert.That(ChargyLib.SetInt64D(new Byte[8], Decimal.Parse(Value, System.Globalization.CultureInfo.InvariantCulture), 0, true), Is.EqualTo(ExpectedHEX));


        [TestCase("9223372036854775808")]
        [TestCase("18446744073709551615")]
        [TestCase("-9223372036854775809")]
        public void SetInt64D_refuses_values_outside_the_signed_range(String Value)

            => Assert.That(() => ChargyLib.SetInt64D(new Byte[8], Decimal.Parse(Value, System.Globalization.CultureInfo.InvariantCulture), 0, true),
                           Throws.InstanceOf<ArgumentOutOfRangeException>());

        #endregion

        #region Alfen_and_EMH_refuse_tampered_readings_beyond_their_range()

        [Test]
        public async Task Alfen_and_EMH_refuse_tampered_readings_beyond_their_range()
        {

            var alfen  = await VerifyFixtures([ "ALFEN/ALFEN-Testdata-03_SAFEXMLContainer.xml" ]);
            var emh    = await VerifyFixtures([ "chargeIT/chargeIT-Testdata-02.chargy" ]);

            Assert.That(alfen, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(alfen));
            Assert.That(emh,   Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(emh));

            var alfenValue = ((ChargeTransparencyRecord) alfen).ChargingSessions[0].Measurements[0].Values[0];
            var emhValue   = ((ChargeTransparencyRecord) emh).  ChargingSessions[0].Measurements[0].Values[0];

            Assert.Multiple(() => {

                Assert.That(new AlfenCrypt01(i18n).VerifyMeasurement(WithValue(alfenValue, 18446744073709551615m)).Status,
                            Is.EqualTo(VerificationResult.InvalidMeasurement));

                Assert.That(new EMHCrypt01  (i18n).VerifyMeasurement(WithValue(emhValue,   -1m)).Status,
                            Is.EqualTo(VerificationResult.InvalidMeasurement));

            });

        }

        #endregion


        #region Verifiers_fail_closed_on_empty_sessions_and_tampered_readings()

        /// <summary>
        /// From the verifier branches of CoreBranchCoverage.tests.ts: a session
        /// without measurements is no session format at all, and a reading one
        /// unit off its signed value is an invalid signature.
        /// </summary>
        [Test]
        public async Task Verifiers_fail_closed_on_empty_sessions_and_tampered_readings()
        {

            var alfen       = (ChargeTransparencyRecord) await VerifyFixtures([ "ALFEN/ALFEN-Testdata-03_SAFEXMLContainer.xml" ]);
            var emh         = (ChargeTransparencyRecord) await VerifyFixtures([ "chargeIT/chargeIT-Testdata-02.chargy" ]);

            var alfenValue  = alfen.ChargingSessions[0].Measurements[0].Values[0];
            var emhValue    = emh.  ChargingSessions[0].Measurements[0].Values[0];

            Assert.Multiple(() => {

                Assert.That(new AlfenCrypt01(i18n).VerifyChargingSession(new ChargingSession("empty", [ "test" ])).Status,
                            Is.EqualTo(SessionVerificationResult.UnknownSessionFormat));

                Assert.That(new EMHCrypt01  (i18n).VerifyChargingSession(new ChargingSession("empty", [ "test" ])).Status,
                            Is.EqualTo(SessionVerificationResult.UnknownSessionFormat));

                Assert.That(new AlfenCrypt01(i18n, EnergyMeterIndex.Of(alfen).Get).VerifyMeasurement(WithValue(alfenValue, alfenValue.Value + 1)).Status,
                            Is.EqualTo(VerificationResult.InvalidSignature));

                Assert.That(new EMHCrypt01  (i18n, EnergyMeterIndex.Of(emh).  Get).VerifyMeasurement(WithValue(emhValue,   emhValue.  Value + 1)).Status,
                            Is.EqualTo(VerificationResult.InvalidSignature));

            });

        }

        #endregion


        #region The_total_energy_rule_applies_to_BSM_sessions()

        [Test]
        public async Task The_total_energy_rule_applies_to_BSM_sessions()
        {

            Assert.That(ValidationRules.Default.TotalEnergy?.ThresholdInKWh, Is.EqualTo(1500m));

            var strict  = await VerifyFixtures([ "chargeIT/bsm/bsm-ws36a-good.json" ], TotalEnergyRule(">", "1", "Wh"));
            var normal  = await VerifyFixtures([ "chargeIT/bsm/bsm-ws36a-good.json" ]);

            Assert.That(strict, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(strict));
            Assert.That(normal, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(normal));

            Assert.Multiple(() => {
                Assert.That(((ChargeTransparencyRecord) strict).ChargingSessions[0].VerificationResult?.Status,  Is.EqualTo(SessionVerificationResult.InplausibleMeasurement));
                Assert.That(((ChargeTransparencyRecord) normal).ChargingSessions[0].VerificationResult?.Status,  Is.EqualTo(SessionVerificationResult.ValidSignature));
            });

        }

        #endregion

        #region A_negative_energy_delta_is_implausible_even_when_every_signature_verifies()

        /// <summary>
        /// ChargyCore.TS turns the readings around in the JSON of the parsed record
        /// and imports that JSON again. This port cannot take that route: its
        /// charge transparency record JSON carries neither the Alfen adapter
        /// identification nor readings beyond 2^53 exactly (see PORTING_PLAN.md
        /// §8), so the round trip would fail the signatures rather than the
        /// plausibility. Handing the two signed data sets over in reverse order
        /// yields the same record: both readings still verify, and the session
        /// runs backwards by 0.1 Wh.
        /// </summary>
        [Test]
        public async Task A_negative_energy_delta_is_implausible_even_when_every_signature_verifies()
        {

            var lines     = ReadTextFixture("ALFEN/signed-negative-scale.alfen").Trim().Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

            Assert.That(lines, Has.Length.EqualTo(2));

            var reversed  = await Verify([ new FileInfo("reversed.alfen", Encoding.UTF8.GetBytes(String.Join("\r\n", lines.Reverse())), ContentTypes.Text) ]);

            Assert.That(reversed, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(reversed));

            var session   = ((ChargeTransparencyRecord) reversed).ChargingSessions[0];
            var values    = session.Measurements[0].Values;

            Assert.Multiple(() => {
                Assert.That(values.Select(value => value.Value),           Is.EqualTo(new[] { 9007199254740993m, 9007199254740992m }));
                Assert.That(values.Select(value => value.Result?.Status),  Is.All.EqualTo(VerificationResult.ValidSignature));
                Assert.That(session.VerificationResult?.Status,            Is.EqualTo(SessionVerificationResult.InplausibleMeasurement));
            });

        }

        #endregion

        #region Two_records_claiming_one_meter_with_different_keys_fail_closed()

        [TestCase(false)]
        [TestCase(true)]
        public async Task Conflicts_between_originals_do_not_change_individual_verification(Boolean reverse)
        {

            var firstRaw  = ReadTextFixture("chargeIT/chargeIT-Testdata-02.chargy");
            var second    = JObject.Parse(firstRaw);
            var entries   = second["signedMeterValues"] as JArray;

            Assert.That(entries, Is.Not.Null.And.Not.Empty);

            foreach (var entry in entries!.OfType<JObject>())
                if (entry["meterInfo"] is JObject meterInfo)
                    meterInfo["publicKey"] = "04" + String.Concat(Enumerable.Repeat("ff", 48));

            FileInfo[] files = [
                             new FileInfo("first.chargy",  Encoding.UTF8.GetBytes(firstRaw),           ContentTypes.JSON),
                             new FileInfo("second.chargy", Encoding.UTF8.GetBytes(second.ToString()),  ContentTypes.JSON)
                         ];
            var result = await Verify(reverse ? files.Reverse() : files);

            Assert.That(result, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(result));

            var record = (ChargeTransparencyRecord) result;

            Assert.Multiple(() => {

                Assert.That(record.Errors, Is.Not.Empty);

                Assert.That(record.Originals, Has.Count.EqualTo(2));
                foreach (var original in record.Originals)
                {
                    Assert.That(original.MeterIndex.ConflictingMeterIds, Is.Empty);
                    var status = original.Sessions.Single().VerificationResult?.Status;
                    Assert.That(status == SessionVerificationResult.ValidSignature, Is.EqualTo(original.Name == "first.chargy"));
                }

            });

        }

        #endregion

    }

}
