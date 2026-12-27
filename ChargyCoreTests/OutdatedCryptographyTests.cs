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

using NUnit.Framework;

using cloud.charging.open.chargy.tests.Formats;

using FileInfo = cloud.charging.open.chargy.FileInfo;

#endregion

namespace cloud.charging.open.chargy.tests
{

    /// <summary>
    /// Valid signatures on 192 and 224 bit curves stay valid and get a warning.
    ///
    /// Ported from upstream's OutdatedCryptography.tests.ts (ChargyCore.TS abfdc36).
    /// </summary>
    [TestFixture]
    public class OutdatedCryptographyTests : AChargyTests
    {

        #region (private) Helpers

        private const SessionVerificationResult  Valid  = SessionVerificationResult.ValidSignature;
        private const String                     Code   = "Verification_OutdatedCryptography";
        private const String                     P192   = "ECDSA-secp192r1-SHA256";

        private static ChargeTransparencyRecord Record(Object Result)
        {
            Assert.That(Result, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(Result));
            return (ChargeTransparencyRecord) Result;
        }

        private static async Task<ChargeTransparencyRecord> Fixture(String Name)
            => Record(await VerifyFixtures([ Name ]));

        private static async Task<ChargeTransparencyRecord> Import(String Name, String Text)
            => Record(await Verify([ new FileInfo(Name, Encoding.UTF8.GetBytes(Text)) ]));

        private static SessionVerificationResult?[] Statuses(ChargeTransparencyRecord Record)
            => [.. Record.ChargingSessions.Select(session => session.VerificationResult?.Status) ];

        private static String?[] Algorithms(ChargeTransparencyRecord Record)
            => [.. Record.ChargingSessions.Select(session => session.VerificationResult?.Warnings.SingleOrDefault(warning => warning.Code == Code)?.Details) ];

        private static (String Document, String Key) SignedOCMF(String Curve, String SA)
        {

            const String payload = "{\"FV\":\"1.0\",\"GI\":\"Test\",\"GS\":\"GATEWAY-1\",\"PG\":\"T1\",\"MV\":\"Test\",\"MM\":\"Meter\",\"MS\":\"METER-1\"," +
                                   "\"IS\":true,\"IL\":\"VERIFIED\",\"IF\":[],\"IT\":\"ISO14443\",\"ID\":\"USER-1\",\"RD\":[" +
                                   "{\"TM\":\"2026-01-01T10:00:00,000+0000 S\",\"TX\":\"B\",\"RV\":10,\"RI\":\"1-b:1.8.0\",\"RU\":\"kWh\",\"EF\":\"\",\"ST\":\"G\"}," +
                                   "{\"TM\":\"2026-01-01T11:00:00,000+0000 S\",\"TX\":\"E\",\"RV\":20,\"RI\":\"1-b:1.8.0\",\"RU\":\"kWh\",\"EF\":\"\",\"ST\":\"G\"}]}";

            var (key, signature) = OCMFTestSigner.Sign(Curve, payload);

            return ($"OCMF|{payload}|{{\"SA\":\"{SA}\",\"SD\":\"{signature}\"}}", key);

        }

        private static String XML(String Document, String Key)
            => $"<values><value><signedData format=\"OCMF\" encoding=\"plain\">{Document}</signedData><publicKey encoding=\"plain\">{Key}</publicKey></value></values>";

        #endregion


        #region OCMF on 192 bit curves

        [TestCase("secp192k1", "ECDSA-secp192k1-SHA256")]
        [TestCase("secp192r1", P192)]
        public async Task OCMF_IsVerifiedAndGetsAWarning(String Curve, String SA)
        {

            var (document, key)  = SignedOCMF(Curve, SA);
            var record           = await Import("record.xml", XML(document, key));

            Assert.That(Statuses(record), Is.EqualTo(new[] { Valid }));

            var warning  = record.ChargingSessions[0].VerificationResult!.Warnings.Single().ToJSON();
            var again    = await Import("exported.json", record.ToJSON().ToString(Formatting.None));

            Assert.Multiple(() => {
                Assert.That(warning["level"]?.  Value<String>(),        Is.EqualTo("medium"));
                Assert.That(warning["code"]?.   Value<String>(),        Is.EqualTo(Code));
                Assert.That(warning["details"]?.Value<String>(),        Is.EqualTo(SA));
                Assert.That(warning["message"]?["de"]?.Value<String>(), Does.Contain("veralteten"));
                Assert.That(warning["message"]?["en"]?.Value<String>(), Does.Contain("outdated"));
                // The counters of a verification report cover the warnings of the record.
                Assert.That(record.Warnings,    Is.Empty);
                Assert.That(Statuses  (again),  Is.EqualTo(new[] { Valid }));
                Assert.That(Algorithms(again),  Is.EqualTo(new[] { SA }));
            });

        }

        [TestCase("secp192k1", "secp192r1", "ECDSA-secp192k1-SHA256")]
        [TestCase("secp192r1", "secp192k1", P192)]
        public async Task OCMF_RefusesChangedDataAndForeignKeys(String Curve, String OtherCurve, String SA)
        {

            var (document, key)  = SignedOCMF(Curve, SA);
            var changed          = await Import("record.xml", XML(document.Replace("\"RV\":20", "\"RV\":21"), key));
            var foreign          = await Import("record.xml", XML(document, SignedOCMF(Curve, SA).Key));

            Assert.Multiple(() => {
                Assert.That(Statuses  (changed),  Is.EqualTo(new[] { SessionVerificationResult.InvalidSignature }));
                Assert.That(Algorithms(changed),  Is.EqualTo(new String?[] { null }));
                Assert.That(Statuses  (foreign),  Is.EqualTo(new[] { SessionVerificationResult.InvalidSignature }));
            });

            // The two curves have keys of the same length. The second key is no point of its curve.
            foreach (var wrong in new[] { SignedOCMF(OtherCurve, SA).Key, key[..^2] + (key.EndsWith("00", StringComparison.Ordinal) ? "01" : "00") })
                Assert.That(Statuses(await Import("record.xml", XML(document, wrong))), Is.EqualTo(new[] { SessionVerificationResult.InvalidPublicKey }));

        }

        [Test]
        public async Task TheSAFETestDataSignedOnSecp192k1_IsVerified()
        {

            var record = await Fixture("SAFE/SAFE-Testdata-04.xml");

            Assert.Multiple(() => {
                Assert.That(Statuses  (record),  Is.EqualTo(new[] { Valid, Valid }));
                Assert.That(Algorithms(record),  Is.EqualTo(new[] { "ECDSA-secp192k1-SHA256", "ECDSA-secp192k1-SHA256" }));
            });

        }

        #endregion

        #region Other formats

        [TestCase("ALFEN/ALFEN-Testdata-03_SAFEXMLContainer.xml",               P192)]
        [TestCase("chargeIT/chargeIT-Testdata-02.chargy",                       P192)]
        [TestCase("EDL40plus/edl40plus-sml-within-safe-xml-container-01.xml",   P192)]
        [TestCase("format-audit/edl.xml",                                       P192)]
        [TestCase("Mennekes/test1.xml",                                         P192)]
        [TestCase("ChargePoint/Testdata-2020-02/0024b1000002e300_2.chargy",     "ECDSA-secp224k1-SHA256")]
        public async Task OtherFormats_StayValidAndGetTheWarning(String Name, String Algorithm)
        {

            var record = await Fixture(Name);

            Assert.Multiple(() => {
                Assert.That(Statuses  (record),  Is.EqualTo(new[] { Valid }));
                Assert.That(Algorithms(record),  Is.EqualTo(new[] { Algorithm }));
            });

        }

        [TestCase("ISA_EDL40/isa-edl-40p-ok.xml")]
        [TestCase("PCDF/pcdf-valid-session-01.pcdf")]
        [TestCase("POISession/completed-session-with-evse-proof.chargy")]
        [TestCase("SAFE/SAFE-Testdata-02_withXMLNamespace.xml")]
        public async Task ASessionOn256Bits_GetsNoWarning(String Name)
        {

            var record = await Fixture(Name);

            Assert.Multiple(() => {
                Assert.That(Statuses(record),                                         Is.EqualTo(new[] { Valid }));
                Assert.That(record.ChargingSessions[0].VerificationResult!.Warnings,  Is.Empty);
            });

        }

        [Test]
        public async Task AFile_CannotStateOrRemoveTheWarning()
        {

            var record    = await Fixture("POISession/completed-session-with-evse-proof.chargy");
            var exported  = ChargyLib.ParseJSON(record.ToJSON().ToString(Formatting.None));

            exported["chargingSessions"]![0]!["verificationResult"] = new JObject {
                ["status"]    = Valid.AsText(),
                ["warnings"]  = new JArray(new JObject { ["level"] = "high", ["message"] = new JObject { ["en"] = "forged" }, ["code"] = Code })
            };

            var again     = await Import("exported.json", exported.ToString(Formatting.None));

            Assert.That(again.ChargingSessions[0].VerificationResult!.Warnings, Is.Empty);

        }

        #endregion

    }

}
