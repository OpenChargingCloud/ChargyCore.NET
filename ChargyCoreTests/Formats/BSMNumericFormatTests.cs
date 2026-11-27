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

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.Formats.BSM;

#endregion

namespace cloud.charging.open.chargy.tests.Formats
{

    /// <summary>
    /// The numerical fields of a BSM snapshot have to say what the meter's model
    /// says — the unit codes, the unit labels, the scale factors, the ranges —
    /// because the signed bytes are rebuilt from the model, not from the JSON.
    /// The counterpart of upstream's tests/BSMCrypt01.tests.ts.
    /// </summary>
    [TestFixture]
    public class BSMNumericFormatTests : AChargyTests
    {

        #region Data

        private const String Fixture = "chargeIT/bsm/bsm-ws36a-good.json";

        private static readonly String[] numericFields = [
            "Typ", "RCR", "TotWhImp", "W", "RCnt", "OS", "Epoch", "TZO",
            "EpochSetCnt", "EpochSetOS", "DI", "DO", "Evt"
        ];

        private static readonly String[] unscaledFields = numericFields.Except([ "RCR", "TotWhImp", "W" ]).ToArray();

        #endregion


        #region (private, static) Helpers

        private static JObject Input()
            => ChargyLib.ParseJSON(ReadTextFixture(Fixture));

        private static IEnumerable<JObject> Snapshots(JObject Input)
            => ((JArray) Input["signedMeterValues"]!).Cast<JObject>();

        private static JObject Numeric(JObject Snapshot, String Name)
            => (JObject) ((JArray) Snapshot["additionalValues"]!).
                             Cast<JObject>().
                             Single(value => value["measurand"]?["name"]?.Value<String>() == Name)
                             ["measuredValue"]!;

        /// <summary>
        /// Set a property of a JSON object, or remove it when the value is
        /// absent — the way JSON.stringify drops an undefined one upstream.
        /// </summary>
        private static void Set(JObject JSON, String Key, JToken? Value)
        {
            if (Value is null)
                JSON.Remove(Key);
            else
                JSON[Key] = Value;
        }

        private static Task<Object> VerifyInput(JObject Input)

            => Verify([
                   new FileInfo(
                       "bsm.json",
                       Encoding.UTF8.GetBytes(Input.ToString(Newtonsoft.Json.Formatting.None)),
                       "application/json"
                   )
               ]);

        private static async Task ExpectInvalidNumericInput(JObject Input)
        {

            var result = await VerifyInput(Input);

            Assert.That(result, Is.InstanceOf<SessionCryptoResult>(), VerificationReport.Format(result));

            var sessionResult = (SessionCryptoResult) result;

            Assert.Multiple(() => {
                Assert.That(sessionResult.Status,     Is.EqualTo(SessionVerificationResult.InvalidSessionFormat));
                Assert.That(sessionResult.Exception,  Is.InstanceOf<BSMValidationException>());
                Assert.That(sessionResult.Exception?.Message, Does.Contain("BSM field"));
            });

        }

        private static async Task<IReadOnlyList<MeasurementValue>> Values(JObject Input)
        {

            var result = await VerifyInput(Input);

            Assert.That(result, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(result));

            return ((ChargeTransparencyRecord) result).ChargingSessions[0].Measurements[0].Values.ToArray();

        }

        /// <summary>
        /// Sign every snapshot anew with a fresh P-256 key, with an encoder of
        /// its own that follows bsm-python's abstract representation rather than
        /// BSMCrypt01.BuildSignedData, so the verifier is checked without its writer.
        /// </summary>
        private static void Resign(JObject Input)
        {

            using var key = ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);

            String[] order = [
                "Typ", "RCR", "TotWhImp", "W", "MA1", "RCnt", "OS", "Epoch", "TZO",
                "EpochSetCnt", "EpochSetOS", "DI", "DO", "Meta1", "Meta2", "Meta3", "Evt"
            ];

            foreach (var snapshot in Snapshots(Input))
            {

                snapshot["meterInfo"]!["publicKey"] = Convert.ToHexStringLower(key.ExportSubjectPublicKeyInfo());

                var data = new List<Byte>();

                foreach (var name in order)
                {

                    var field = Numeric(snapshot, name);

                    if (field["value"]!.Type == JTokenType.String)
                    {
                        var text = Encoding.UTF8.GetBytes(field["value"]!.Value<String>()!);
                        var size = new Byte[4];
                        BinaryPrimitives.WriteUInt32BigEndian(size, (UInt32) text.Length);
                        data.AddRange(size);
                        data.AddRange(text);
                        continue;
                    }

                    var chunk = new Byte[6];

                    if (name is "W" or "TZO")
                        BinaryPrimitives.WriteInt32BigEndian (chunk, field["value"]!.Value<Int32>());
                    else
                        BinaryPrimitives.WriteUInt32BigEndian(chunk, field["value"]!.Value<UInt32>());

                    chunk[4] = (Byte) field["scale"]!.Value<SByte>();
                    chunk[5] = field["unitEncoded"]!.Value<Byte>();

                    data.AddRange(chunk);

                }

                snapshot["signature"] = Convert.ToHexStringLower(
                                            key.SignData(data.ToArray(),
                                                         HashAlgorithmName.SHA256,
                                                         DSASignatureFormat.Rfc3279DerSequence)
                                        );

            }

        }

        #endregion


        #region KeepsBothOriginalMeterSignaturesValid()

        /// <summary>
        /// The fixture as the meter signed it passes the stricter reading.
        /// </summary>
        [Test]
        public async Task KeepsBothOriginalMeterSignaturesValid()
        {

            var values = await Values(Input());

            Assert.That(values.Select(value => value.Result?.Status),
                        Is.EqualTo(new VerificationResult?[] { VerificationResult.ValidSignature, VerificationResult.ValidSignature }));

        }

        #endregion

        #region RejectsAnAlteredUnitCode(Name)

        /// <summary>
        /// A unit code other than the model's is refused for every numerical field.
        /// </summary>
        [TestCaseSource(nameof(numericFields))]
        public Task RejectsAnAlteredUnitCode(String Name)
        {

            var input = Input();

            foreach (var snapshot in Snapshots(input))
            {
                Numeric(snapshot, Name)["unitEncoded"] = 31;
                if (Name == "RCR")
                    snapshot["value"]!["measuredValue"]!["unitEncoded"] = 31;
            }

            return ExpectInvalidNumericInput(input);

        }

        #endregion

        #region VerifiesNegativeScalesAndNegativePowerForEachSnapshot()

        /// <summary>
        /// Negative scale factors and a negative power, different in every
        /// snapshot, signed independently, verify — and each snapshot keeps its
        /// own power scale.
        /// </summary>
        [Test]
        public async Task VerifiesNegativeScalesAndNegativePowerForEachSnapshot()
        {

            var input = Input();
            var index = 0;

            foreach (var snapshot in Snapshots(input))
            {
                Numeric(snapshot, "RCR")["scale"]       = -1;
                snapshot["value"]!["measuredValue"]!["scale"] = -1;
                Numeric(snapshot, "TotWhImp")["scale"]  = -1;
                Numeric(snapshot, "W")["scale"]         = -2 - index;
                Numeric(snapshot, "W")["value"]         = -17 * (index + 1);
                index++;
            }

            Resign(input);

            var values = await Values(input);

            Assert.Multiple(() => {

                Assert.That(values.Select(value => value.Result?.Status),
                            Is.EqualTo(new VerificationResult?[] { VerificationResult.ValidSignature, VerificationResult.ValidSignature }));

                // Upstream compares the trace of the power field; these are its bytes.
                Assert.That(values.Select(value => Convert.ToHexStringLower(BSMCrypt01.BuildSignedData((BSMMeasurementValue) value).AsSpan(18, 6))),
                            Is.EqualTo(new[] { "ffffffeffe1b", "ffffffdefd1b" }));

                Assert.That(values.Select(value => ((BSMMeasurementValue) value).RCRScale),
                            Is.EqualTo(new[] { -1, -1 }));

            });

        }

        #endregion

        #region RejectsAChangedScaleWithoutAMatchingSignature(Name)

        /// <summary>
        /// A scale factor within range but not the one signed is read, and fails
        /// the signature.
        /// </summary>
        [TestCase("RCR")]
        [TestCase("TotWhImp")]
        [TestCase("W")]
        public async Task RejectsAChangedScaleWithoutAMatchingSignature(String Name)
        {

            var input = Input();

            foreach (var snapshot in Snapshots(input))
            {
                Numeric(snapshot, Name)["scale"] = 2;
                if (Name == "RCR")
                    snapshot["value"]!["measuredValue"]!["scale"] = 2;
            }

            var values = await Values(input);

            Assert.That(values.Select(value => value.Result?.Status),
                        Is.EqualTo(new VerificationResult?[] { VerificationResult.InvalidSignature, VerificationResult.InvalidSignature }));

        }

        #endregion

        #region RejectsANonzeroScaleOnAnUnscaledField(Name)

        /// <summary>
        /// A field the model gives no scale factor may state none, or zero.
        /// </summary>
        [TestCaseSource(nameof(unscaledFields))]
        public Task RejectsANonzeroScaleOnAnUnscaledField(String Name)
        {

            var input = Input();

            foreach (var snapshot in Snapshots(input))
                Numeric(snapshot, Name)["scale"] = 1;

            return ExpectInvalidNumericInput(input);

        }

        #endregion

        #region RejectsAnInvalidEnergyScale(Scale)

        private static IEnumerable<JToken?> InvalidEnergyScales() => [
            null, JValue.CreateNull(), "0", 0.5, -129, 128, 256
        ];

        /// <summary>
        /// The energy scale is required, a whole number and a signed byte.
        /// </summary>
        [TestCaseSource(nameof(InvalidEnergyScales))]
        public Task RejectsAnInvalidEnergyScale(JToken? Scale)
        {

            var input = Input();

            foreach (var snapshot in Snapshots(input))
            {
                Set(Numeric(snapshot, "RCR"), "scale", Scale?.DeepClone());
                Set((JObject) snapshot["value"]!["measuredValue"]!, "scale", Scale?.DeepClone());
            }

            return ExpectInvalidNumericInput(input);

        }

        #endregion

        #region RejectsAnInvalidPowerUnitCode(UnitCode)

        private static IEnumerable<JToken?> InvalidPowerUnitCodes() => [
            null, JValue.CreateNull(), "27", 27.5, -229, 283
        ];

        /// <summary>
        /// The unit code is exactly the model's — not a string, not a fraction,
        /// and not a number whose low byte happens to be it.
        /// </summary>
        [TestCaseSource(nameof(InvalidPowerUnitCodes))]
        public Task RejectsAnInvalidPowerUnitCode(JToken? UnitCode)
        {

            var input = Input();

            foreach (var snapshot in Snapshots(input))
                Set(Numeric(snapshot, "W"), "unitEncoded", UnitCode?.DeepClone());

            return ExpectInvalidNumericInput(input);

        }

        #endregion

        #region RejectsAMalformedCounterScale(Scale)

        private static IEnumerable<JToken> MalformedCounterScales() => [
            JValue.CreateNull(), "0", 0.5, 256
        ];

        /// <summary>
        /// An unscaled field may leave its scale out, but not state a malformed one.
        /// </summary>
        [TestCaseSource(nameof(MalformedCounterScales))]
        public Task RejectsAMalformedCounterScale(JToken Scale)
        {

            var input = Input();

            foreach (var snapshot in Snapshots(input))
                Numeric(snapshot, "RCnt")["scale"] = Scale.DeepClone();

            return ExpectInvalidNumericInput(input);

        }

        #endregion

        #region RejectsANonUInt32EnergyValue(Value)

        private static IEnumerable<JToken?> NonUInt32Values() => [
            null, JValue.CreateNull(), "1", 1.5, -1, 4294967296
        ];

        /// <summary>
        /// The lifetime energy is an unsigned 32 bit number, or the snapshot is not read.
        /// </summary>
        [TestCaseSource(nameof(NonUInt32Values))]
        public Task RejectsANonUInt32EnergyValue(JToken? Value)
        {

            var input = Input();

            foreach (var snapshot in Snapshots(input))
                Set(Numeric(snapshot, "TotWhImp"), "value", Value?.DeepClone());

            return ExpectInvalidNumericInput(input);

        }

        #endregion

        #region RejectsAUnitLabelContradictingItsCode()

        /// <summary>
        /// The unit label has to agree with the unit code.
        /// </summary>
        [Test]
        public Task RejectsAUnitLabelContradictingItsCode()
        {

            var input = Input();

            foreach (var snapshot in Snapshots(input))
                Numeric(snapshot, "W")["unit"] = "WATT_HOUR";

            return ExpectInvalidNumericInput(input);

        }

        #endregion

        #region DoesNotReuseANumericFieldFromThePrecedingSnapshot()

        /// <summary>
        /// A field missing from one snapshot is not taken from another one.
        /// </summary>
        [Test]
        public Task DoesNotReuseANumericFieldFromThePrecedingSnapshot()
        {

            var input     = Input();
            var snapshot  = Snapshots(input).ElementAt(1);

            ((JArray) snapshot["additionalValues"]!).
                Cast<JObject>().
                Single(value => value["measurand"]?["name"]?.Value<String>() == "TotWhImp").
                Remove();

            return ExpectInvalidNumericInput(input);

        }

        #endregion

        #region RejectsDuplicateNumericFields()

        /// <summary>
        /// Two fields of the same name leave open which one the meter signed.
        /// </summary>
        [Test]
        public Task RejectsDuplicateNumericFields()
        {

            var input             = Input();
            var additionalValues  = (JArray) Snapshots(input).First()["additionalValues"]!;

            additionalValues.Add(
                additionalValues.Cast<JObject>().
                                 Single(value => value["measurand"]?["name"]?.Value<String>() == "W").
                                 DeepClone()
            );

            return ExpectInvalidNumericInput(input);

        }

        #endregion

    }

}
