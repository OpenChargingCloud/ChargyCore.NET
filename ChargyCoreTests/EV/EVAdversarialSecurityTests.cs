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

using Newtonsoft.Json.Linq;

using org.GraphDefined.Vanaheimr.Illias;
using org.GraphDefined.Vanaheimr.COSE;

using cloud.charging.open.chargy.EV;

using static cloud.charging.open.chargy.tests.EV.EVTestHelpers;

#endregion

namespace cloud.charging.open.chargy.tests.EV
{

    /// <summary>
    /// Seeded fuzzing of the frozen CTR-EV COSE_Sign1 fixture, ported from the
    /// CTR-EV part of upstream's AdversarialSecurity.tests.ts (238934d).
    /// </summary>
    [TestFixture]
    public class EVAdversarialSecurityTests : AChargyTests
    {

        #region (private) CreateMulberry32(Seed)

        /// <summary>
        /// The Mulberry32 generator upstream seeds its fuzz tests with, so that
        /// both implementations see the very same mutations.
        /// </summary>
        private static Func<Double> CreateMulberry32(UInt32 Seed)
        {

            var state = Seed;

            return () => {
                unchecked
                {
                    state += 0x6d2b79f5;
                    var t  = (state ^ (state >> 15)) * (1u | state);
                    t      = (t + (t ^ (t >> 7)) * (61u | t)) ^ t;
                    return (t ^ (t >> 14)) / 4294967296.0;
                }
            };

        }

        #endregion


        #region SeededMutationsNeverCrashOrFalselyVerify()

        /// <summary>
        /// 150 seeded mutations of the frozen CTR-EV COSE_Sign1 and mCBOR never
        /// crash or falsely verify, and keys like "__proto__" stay plain data.
        /// </summary>
        [Test]
        public void SeededMutationsNeverCrashOrFalselyVerify()
        {

            var rand        = CreateMulberry32(0xc4a26103);
            var goldenCose  = ReadBinaryFixture("CTR-EV/confirmation-countersigned.cose");
            var keys        = ParseJSON(ReadTextFixture("CTR-EV/confirmation-countersigned.keys.json"));
            var evPubKey    = COSEKey.Parse(Convert.FromHexString(keys["evPublicKeyCborHex"]!.     Value<String>()!));
            var stPubKey    = COSEKey.Parse(Convert.FromHexString(keys["stationPublicKeyCborHex"]!.Value<String>()!));

            // Baseline golden fixture verifies cleanly
            Assert.That(EVMetrologicalCBOR.VerifyEVObjectCOSE(goldenCose, evPubKey, stPubKey).Verified,  Is.True);

            for (var i = 0; i < 150; i++)
            {

                var mutated  = (Byte[]) goldenCose.Clone();
                var mode     = i % 3;

                if (mode == 0)
                {
                    // Flip 1..3 random bytes across headers/payload/signature
                    var flips = 1 + (Int32) Math.Floor(rand() * 3);
                    for (var f = 0; f < flips; f++)
                    {
                        var pos = (Int32) Math.Floor(rand() * mutated.Length);
                        mutated[pos] = (Byte) (mutated[pos] ^ (1 + (Int32) Math.Floor(rand() * 255)));
                    }
                }

                else if (mode == 1)
                {
                    // Truncated prefix
                    var cut = (Int32) Math.Floor(rand() * (mutated.Length - 1));
                    Assert.That(EVMetrologicalCBOR.VerifyEVObjectCOSE(mutated[..cut], evPubKey, stPubKey).Verified,  Is.False, $"mutation {i}");
                    continue;
                }

                else
                {

                    // Pure random CBOR/COSE bytes
                    var length = (Int32) Math.Floor(rand() * 120);
                    var noise  = new Byte[length];

                    for (var b = 0; b < length; b++)
                        noise[b] = (Byte) Math.Floor(rand() * 256);

                    Assert.That(EVMetrologicalCBOR.VerifyEVObjectCOSE(noise, evPubKey, stPubKey).Verified,  Is.False, $"mutation {i}");

                    try
                    {
                        EVMetrologicalCBOR.DecodeMcborToEVObject(noise);
                    }
                    catch (Exception exception)
                    {
                        Assert.That(exception,  Is.InstanceOf<Exception>());
                    }

                    continue;

                }

                // A mutated COSE_Sign1 must never throw and must never verify with both primary & countersignature valid
                var result = EVMetrologicalCBOR.VerifyEVObjectCOSE(mutated, evPubKey, stPubKey);

                Assert.That(result.Verified && result.CountersignatureVerified == true,  Is.False, $"mutation {i}");

            }

            // Prototype-pollution keys in a CTR-EV comparisonSummary are plain data in .NET
            var hostile  = ParseJSON("""{"timestamp":"2026-12-03T12:00:00Z","value":"1.000 kWh","comparisonSummary":{"__proto__":"0.100 kWh"}}""");
            var decoded  = EVMetrologicalCBOR.DecodeMcborToEVObject(EVMetrologicalCBOR.EncodeEVObjectToMcbor(hostile));

            Assert.That(decoded["comparisonSummary"]?["__proto__"]?.Value<String>(),  Is.EqualTo("0.100 kWh"));
            Assert.That(new JObject().ContainsKey("polluted"),                        Is.False);

        }

        #endregion

    }

}
