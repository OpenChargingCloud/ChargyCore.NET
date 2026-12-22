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

using cloud.charging.open.chargy.Formats.Alfen;

#endregion

namespace cloud.charging.open.chargy.tests.Formats
{

    /// <summary>
    /// Tests for the Alfen format, against the golden reports shared with
    /// ChargyCore.TS.
    ///
    /// These are the first tests in this port that verify a real signature over
    /// real charging data: a reading that a real energy meter really produced,
    /// and an answer that has to match the TypeScript implementation exactly.
    /// </summary>
    [TestFixture]
    public class AlfenTests : AChargyTests
    {

        #region Testdata03_SAFEXMLContainer()

        /// <summary>
        /// An Alfen charging session inside a SAFE XML container.
        /// </summary>
        [Test]
        public Task Testdata03_SAFEXMLContainer()

            => ExpectReport(
                   "ALFEN/ALFEN-Testdata-03_SAFEXMLContainer.xml",
                   "ALFEN/ALFEN-Testdata-03_SAFEXMLContainer.expected.txt"
               );

        #endregion

        #region Testdata03_AsQRCode(Fixture)

        /// <summary>
        /// The same charging session, photographed as a QR code.
        ///
        /// The image goes through the whole pipeline — decode, XML, container,
        /// Alfen, signature — and has to end at the very same report as the file.
        /// An EV driver photographing their receipt must not get a different
        /// answer from one downloading it.
        /// </summary>
        [TestCase("ALFEN/ALFEN-Testdata-03_SAFEXMLContainer_asQRCode.png")]
        [TestCase("ALFEN/ALFEN-Testdata-03_SAFEXMLContainer_asQRCode.jpg")]
        [TestCase("ALFEN/ALFEN-Testdata-03_SAFEXMLContainer_asQRCode.svg")]
        public Task Testdata03_AsQRCode(String Fixture)

            => ExpectReport(
                   Fixture,
                   "ALFEN/ALFEN-Testdata-03_SAFEXMLContainer_asQRCode.expected.txt"
               );

        #endregion

        #region Testdata03_WithChargyExtensions()

        /// <summary>
        /// The same charging session, with the Chargy extensions to the container.
        /// </summary>
        [Test]
        public Task Testdata03_WithChargyExtensions()

            => ExpectReport(
                   "ALFEN/ALFEN-Testdata-03_SAFEXMLContainer_withExtensions.xml",
                   "ALFEN/ALFEN-Testdata-03_SAFEXMLContainer_withExtensions.expected.txt"
               );

        #endregion


        #region SignedNegativeScale_ComparesTheExactDelta(Operator, Expected)

        /// <summary>
        /// The two signed mantissas lie above 2^53 and differ by exactly one, at a
        /// decimal scale of -1: a delta of 0.1 Wh. Doubles cannot tell the two
        /// readings apart, so a plausibility check computing with them would see
        /// no energy at all — "= 0.1 Wh" has to match, and "&gt; 0.1 Wh" must not.
        /// </summary>
        [TestCase("=", SessionVerificationResult.InplausibleMeasurement)]
        [TestCase(">", SessionVerificationResult.ValidSignature)]
        public async Task SignedNegativeScale_ComparesTheExactDelta(String                     Operator,
                                                                    SessionVerificationResult  Expected)
        {

            var result = await VerifyFixtures(
                                   [ "ALFEN/signed-negative-scale.alfen" ],
                                   TotalEnergyRule(Operator, "0.1", "Wh")
                               );

            Assert.That(result, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(result));

            var session      = ((ChargeTransparencyRecord) result).ChargingSessions[0];
            var measurement  = session.Measurements[0];

            Assert.Multiple(() => {
                Assert.That(measurement.Scale,                                               Is.EqualTo(-1));
                Assert.That(measurement.Values.Select(value => value.Value),                 Is.EqualTo(new[] { 9007199254740992m, 9007199254740993m }));
                Assert.That(measurement.Values.Select(value => value.Result?.Status),        Is.All.EqualTo(VerificationResult.ValidSignature));
                Assert.That(session.VerificationResult?.Status,                              Is.EqualTo(Expected));
            });

        }

        #endregion


        #region Testdata04_SignedYetImplausible()

        /// <summary>
        /// A correctly signed charging session that nevertheless claims 2.1 MWh.
        ///
        /// The signature is genuine, so the cryptography has nothing to object to
        /// — and that is exactly why the plausibility rules exist. A meter can be
        /// broken, or misread, and still sign what it believes.
        /// </summary>
        [Test]
        public Task Testdata04_SignedYetImplausible()

            => ExpectReport(
                   "ALFEN/ALFEN-Testdata-04_2_1MWh_SAFEXMLContainer.xml",
                   "ALFEN/ALFEN-Testdata-04_2_1MWh_SAFEXMLContainer.expected.txt"
               );

        #endregion

        #region Testdata05_EightIntermediateValues()

        /// <summary>
        /// A charging session with eight intermediate readings.
        /// </summary>
        [Test]
        public Task Testdata05_EightIntermediateValues()

            => ExpectReport(
                   "ALFEN/ALFEN-Testdata-05_1_9MWh_8Intermediates_SAFEXMLContainer.xml",
                   "ALFEN/ALFEN-Testdata-05_1_9MWh_8Intermediates_SAFEXMLContainer.expected.txt"
               );

        #endregion


        #region ASignatureBeginningWith0x30_Verifies()

        /// <summary>
        /// A reading whose signature begins with 0x30, as one Alfen signature in
        /// 256 does.
        ///
        /// The signature is r and s side by side, 48 bytes on secp192r1, and an r
        /// beginning with the byte that begins every DER SEQUENCE made it look
        /// like one. It was read as DER, and a genuine reading was reported as
        /// signed invalidly.
        ///
        /// Written by the Modbus/TLS energy meter simulator, whose tests found
        /// this (OpenChargingCloud/ModbusTLSEnergyMeter): its Alfen writer signs
        /// on secp192r1 with a key of its own, and this record is one whose
        /// signature happens to begin with 0x30.
        /// </summary>
        [Test]
        public void ASignatureBeginningWith0x30_Verifies()
        {

            const String record = "AP;0;3;AKNLSR2RNJASZAVKXX4RWLWGM4PB5SCEI75NWLVA;" +
                                  "BIFQYDIOB4IBCEQTOYYS4MFLZUAQEAYEAUDAOCAJBIAAAAAA5ABQAAGACC2WUAIAAEEAAAA6ABAOEAIAAAAAAACUIVJVIVCBI4YDCAAAAAAAAAAAAAAAAAAHAAAAAAIAAAAA====;" +
                                  "GCNYRNJLOZGYGS5WSHKR5RVPECFUQ4LFKRHZQPTO6YPBPQGDXMVELH5ZK3JRXV6GNKADORTPZTN2E===;";

            var i18n    = I18NDictionary.Default();
            var parsed  = new AlfenFormat(i18n).TryParseText(record);

            Assert.That(parsed, Is.InstanceOf<ChargeTransparencyRecord>());

            var transparencyRecord  = (ChargeTransparencyRecord) parsed;
            var value               = transparencyRecord.ChargingSessions.First().Measurements.First().Values.First();
            var energyMeter         = transparencyRecord.ChargingStations.First().EVSEs.First().EnergyMeters.First();

            var verdict             = new AlfenCrypt01(i18n, _ => energyMeter).VerifyMeasurement(value);

            Assert.Multiple(() => {

                Assert.That(record.Split(';')[5].FromBASE32()[0],  Is.EqualTo(0x30),  "the case this is about");

                Assert.That(verdict.Status,                        Is.EqualTo(VerificationResult.ValidSignature),
                            String.Join("; ", verdict.Errors.Select(problem => problem.ToString())));

            });

        }

        #endregion

        #region Prices of the container stay outside the signature

        private static FileInfo PriceContainer(Int32 Total)

            => new (
                   "session.chargy",
                   Encoding.UTF8.GetBytes(new JObject(
                       new JProperty("placeInfo",          new JObject(
                           new JProperty("evseId",      "DE*BDO*74778874*1"),
                           new JProperty("geoLocation", new JObject(new JProperty("lat", 48), new JProperty("lon", 10))),
                           new JProperty("address",     new JObject(new JProperty("street", "Test"), new JProperty("zipCode", "12345"), new JProperty("town", "Test")))
                       )),
                       new JProperty("signedMeterValues",  new JArray(
                           ReadTextFixture("ALFEN/signed-negative-scale.alfen").
                               Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).
                               Select(payload => new JObject(new JProperty("@context", "ALFEN"), new JProperty("payload", payload)))
                       )),
                       new JProperty("chargingTariffs",    new JArray(new JObject(new JProperty("@id", "T1")))),
                       new JProperty("chargingPeriods",    new JArray(new JObject(new JProperty("tariffId", "T1")))),
                       new JProperty("totalCosts",         new JObject(new JProperty("currency", "EUR"), new JProperty("total", Total))),
                       new JProperty("costEvidence",       new JObject(new JProperty("verification", "valid"), new JProperty("meterSignature", "covered")))
                   ).ToString())
               );

        /// <summary>
        /// Changing only the outer price leaves both Alfen signatures valid and
        /// the costs unverified: whoever wrote the wrapper can write any price
        /// into it, and Chargy has to say so (ChargyCore.TS 0.26.0).
        /// </summary>
        [TestCase(1)]
        [TestCase(900)]
        public async Task ThePriceOfTheContainer_IsKeptAndNeverVerified(Int32 Price)
        {

            var file     = PriceContainer(Price);
            var record   = (ChargeTransparencyRecord) await Verify([ file ]);
            var session  = record.ChargingSessions.Single();

            Assert.Multiple(() => {

                Assert.That(session.Measurements[0].Values.Select(value => value.Result?.Status),
                            Is.EqualTo(new[] { VerificationResult.ValidSignature, VerificationResult.ValidSignature }));

                Assert.That(session.Dimensions?.Signature,             Is.EqualTo("valid"));
                Assert.That(session.TotalCosts?.Total,                 Is.EqualTo((Decimal) Price));
                Assert.That(session.SourceFile?.Data.ToArray(),        Is.EqualTo(file.Data.ToArray()));

                Assert.That(session.CostEvidence(),                    Is.EqualTo(new[] {
                                                                           new SessionCostEvidence("chargingTariffs", "alfen-container", "not-covered"),
                                                                           new SessionCostEvidence("chargingPeriods", "alfen-container", "not-covered"),
                                                                           new SessionCostEvidence("totalCosts",      "alfen-container", "not-covered")
                                                                       }));

            });

            // A price that was put there later did not come from the container.
            session.TotalCosts = new ChargingCosts(42, "EUR");
            Assert.That(session.CostEvidence()[^1],  Is.EqualTo(new SessionCostEvidence("totalCosts", "session", "not-evaluated")));

            // ..., and a document cannot claim a provenance for itself.
            Assert.That(ChargingSession.TryParse(new JObject(
                            new JProperty("@id",           "detached"),
                            new JProperty("totalCosts",    new JObject(new JProperty("currency", "EUR"), new JProperty("total", Price))),
                            new JProperty("costEvidence",  new JObject(new JProperty("source", "alfen-container"), new JProperty("verification", "valid")))
                        ), out var detached),        Is.True);
            Assert.That(detached!.CostEvidence(),    Is.EqualTo(new[] { new SessionCostEvidence("totalCosts", "session", "not-evaluated") }));

        }

        /// <summary>
        /// The provenance stays with its own session when files are imported together.
        /// </summary>
        [Test]
        public async Task CostProvenance_StaysWithItsSessionAcrossAJointImport([Values] Boolean Reversed)
        {

            var files   = new[] { PriceContainer(2), new FileInfo("bare.alfen", ReadBinaryFixture("ALFEN/signed-negative-scale.alfen")) };

            if (Reversed)
                Array.Reverse(files);

            var record  = (ChargeTransparencyRecord) await Verify(files);

            Assert.That(record.ChargingSessions.Select(session => String.Join(",", session.CostEvidence().Select(evidence => evidence.Source))),
                        Is.EqualTo(files.Select(file => file.Name == "bare.alfen" ? "" : "alfen-container,alfen-container,alfen-container")));

        }

        #endregion


    }

}
