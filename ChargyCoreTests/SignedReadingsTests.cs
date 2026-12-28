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

using System.Numerics;

using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.Formats;

#endregion

namespace cloud.charging.open.chargy.tests
{

    /// <summary>
    /// Whether a signed field holds a shown value unchanged and completely.
    ///
    /// Ported from the "Signed fields" part of upstream's TamperedRecords.tests.ts.
    /// </summary>
    [TestFixture]
    public class SignedReadingsTests
    {

        #region (private) JSON(Value)

        private static JToken? JSON(Object? Value)

            => Value is null
                   ? JValue.CreateNull()
                   : JToken.FromObject(Value);

        #endregion

        #region HoldANumberOnlyWithinTheirWidth()

        [Test]
        public void HoldANumberOnlyWithinTheirWidth()
        {

            Assert.Multiple(() => {

                foreach (var value in new Object[] { 0, 255, "255", 255.0 })
                    Assert.That(SignedReadings.FitsUnsigned(JSON(value), 8),  Is.True,   $"{value}");

                foreach (var value in new Object?[] { -1, 256, 1.5, Double.NaN, null, "1x", "-1", "", " 1", "+1", "1.0", true })
                    Assert.That(SignedReadings.FitsUnsigned(JSON(value), 8),  Is.False,  $"{value}");

                foreach (var value in new Object[] { -128, 0, 127 })
                    Assert.That(SignedReadings.FitsSigned  (JSON(value), 8),  Is.True,   $"{value}");

                foreach (var value in new Object?[] { -129, 128, 0.5, Double.NaN, "1", null })
                    Assert.That(SignedReadings.FitsSigned  (JSON(value), 8),  Is.False,  $"{value}");

                Assert.That(SignedReadings.FitsUnsigned(null, 8),             Is.False);
                Assert.That(SignedReadings.FitsSigned  (null, 8),             Is.False);

            });

        }

        #endregion

        #region HoldATextOnlyWithinTheirWidth()

        [Test]
        public void HoldATextOnlyWithinTheirWidth()
        {

            Assert.Multiple(() => {

                Assert.That(SignedReadings.FitsHex(JSON("0aFF"), 2),      Is.True);

                foreach (var value in new Object?[] { "0aF", "0aFFF", "0aFg", "", 10, null })
                    Assert.That(SignedReadings.FitsHex(JSON(value), 2),   Is.False,  $"{value}");

                Assert.That(SignedReadings.FitsText(JSON("äb"), 3),       Is.True);

                foreach (var value in new Object?[] { "äbc", 1, null })
                    Assert.That(SignedReadings.FitsText(JSON(value), 3),  Is.False,  $"{value}");

            });

        }

        #endregion

        #region HoldATimeOnlyWithin32Bits()

        [Test]
        public void HoldATimeOnlyWithin32Bits()
        {

            Assert.Multiple(() => {

                foreach (var value in new[] { "1969-12-31T23:00:00Z", "2020-01-01T00:00:00+02:00", "2106-02-07T06:28:15Z" })
                    Assert.That(SignedReadings.FitsTime32(JSON(value)),   Is.True,   value);

                foreach (var value in new Object?[] { "1960-01-01T00:00:00Z", "2107-01-01T00:00:00Z", "?", 5, null })
                    Assert.That(SignedReadings.FitsTime32(JSON(value)),   Is.False,  $"{value}");

            });

        }

        #endregion

        #region HoldAnOBISCodeOnlyAsAWhole()

        [Test]
        public void HoldAnOBISCodeOnlyAsAWhole()
        {

            Assert.Multiple(() => {

                foreach (var value in new[] { "1-0:1.8.0*255", "1.8.0", "128.8.0" })
                    Assert.That(SignedReadings.IsWholeOBIS(JSON(value)),  Is.True,   value);

                foreach (var value in new Object?[] { "1-0:1.8.0*256", "x1-0:1.8.0", "1-0:1.8.0*255x", "1-0:1.8.0\n", "", null })
                    Assert.That(SignedReadings.IsWholeOBIS(JSON(value)),  Is.False,  $"{value}");

            });

        }

        #endregion

        #region NameTheUnitOfTheirCode()

        [TestCase("Wh",         30,  true)]
        [TestCase("WATT_HOUR",  30,  true)]
        [TestCase(null,         30,  true)]
        [TestCase(" ",          30,  true)]
        [TestCase("J",          22,  true)]
        [TestCase("J",          25,  true)]
        [TestCase("W",          27,  true)]
        [TestCase("Watt",       27,  true)]
        [TestCase("var",        29,  true)]
        [TestCase("kWh",         0,  true)]
        [TestCase("kWh",       255,  true)]
        [TestCase("kWh",        30,  false)]
        [TestCase("J",          30,  false)]
        [TestCase("xyz",        30,  false)]
        [TestCase(5,            30,  false)]
        [TestCase("kJ",         25,  false)]
        [TestCase("Wh",         22,  false)]
        [TestCase("kW",         27,  false)]
        [TestCase("Wh",         27,  false)]
        [TestCase("Wh",         29,  false)]
        public void NameTheUnitOfTheirCode(Object? Unit, Int32 Code, Boolean Expected)

            => Assert.That(SignedReadings.IsUnitOfCode(JSON(Unit), new BigInteger(Code)), Is.EqualTo(Expected));

        #endregion

    }

}
