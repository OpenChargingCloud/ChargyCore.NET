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

using System.Security.Cryptography;
using System.Text;

using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.EV;

#endregion

namespace cloud.charging.open.chargy.tests.EV
{

    /// <summary>
    /// An EV confirmation binds the station reading it confirms to the original
    /// signed bytes of an EDL40 or PCDF document, ported from upstream's
    /// EDL40.tests.ts and PCDF.tests.ts (bf7a0bc).
    /// </summary>
    [TestFixture]
    public class EVConfirmationFormatBindingTests : AChargyTests
    {

        #region (private) Confirm(Session, Value, Measurement, Reading, Format, Hash, WithPagination)

        private static EVConfirmationVerificationResult Confirm(JObject  Session,
                                                                JObject  Measurement,
                                                                JObject  Value,
                                                                String   Reading,
                                                                String   Format,
                                                                String   Hash,
                                                                Boolean  WithPagination)
        {

            var stationReadingRef = new JObject(
                                        new JProperty("energyMeterId",  Measurement["energyMeterId"]),
                                        new JProperty("timestamp",      Value["timestamp"]),
                                        new JProperty("obis",           Measurement["obis"])
                                    );

            if (WithPagination)
                stationReadingRef["paginationId"] = Value["paginationId"];

            stationReadingRef["reading"]           = Reading;
            stationReadingRef["rawPayloadFormat"]  = Format;
            stationReadingRef["rawPayloadHash"]    = "sha256:" + Hash;

            return EVConfirmationVerification.VerifyEVConfirmations(new JArray(new JObject(
                                                                        new JProperty("@id",                "confirmation"),
                                                                        new JProperty("timestamp",          Value["timestamp"]),
                                                                        new JProperty("decision",           "accepted"),
                                                                        new JProperty("stationReadingRef",  stationReadingRef)
                                                                    )),
                                                                    Session,
                                                                    new JObject())[0];

        }

        #endregion


        #region AConfirmationBindsTheEDL40Reading()

        /// <summary>
        /// A confirmation binds an EDL40 station reading by the hash of its
        /// signed data.
        /// </summary>
        [Test]
        public async Task AConfirmationBindsTheEDL40Reading()
        {

            var result       = await VerifyFixtures([ "EDL40plus/edl40plus-sml-within-safe-xml-container-01.xml" ]);

            Assert.That(result, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(result));

            var session      = EVSessionView.FromChargingSession(((ChargeTransparencyRecord) result).ChargingSessions[0]);
            var measurement  = (JObject) session["measurements"]![0]!;
            var value        = (JObject) measurement["values"]![0]!;
            var hash         = Convert.ToHexStringLower(SHA256.HashData(Convert.FromHexString(value["edl40Document"]!["signedData"]!.Value<String>()!)));

            var confirmation = Confirm(session, measurement, value, value["value"]!.ToString(Newtonsoft.Json.Formatting.None) + " kWh", "EDL40", hash, WithPagination: true);

            Assert.That(confirmation.StationReadingMatched,  Is.True, String.Join("; ", confirmation.Findings));

        }

        #endregion

        #region AConfirmationBindsThePCDFReading()

        /// <summary>
        /// A confirmation binds a PCDF station reading by the hash of its
        /// signed payload.
        /// </summary>
        [Test]
        public async Task AConfirmationBindsThePCDFReading()
        {

            var result       = await VerifyFixtures([ "PCDF/pcdf-valid-session-01.pcdf" ]);

            Assert.That(result, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(result));

            var session      = EVSessionView.FromChargingSession(((ChargeTransparencyRecord) result).ChargingSessions[0]);
            var measurement  = (JObject) session["measurements"]![0]!;
            var value        = (JObject) measurement["values"]![0]!;
            var hash         = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value["pcdfDocument"]!["signedPayload"]!.Value<String>()!)));

            var confirmation = Confirm(session, measurement, value, "12.345 kWh", "PCDF", hash, WithPagination: false);

            Assert.That(confirmation.StationReadingMatched,  Is.True, String.Join("; ", confirmation.Findings));

        }

        #endregion

    }

}
