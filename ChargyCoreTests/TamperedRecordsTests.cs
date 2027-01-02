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

using System.Globalization;
using System.Security.Cryptography;
using System.Text;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Utilities;

using cloud.charging.open.chargy.Formats.Mennekes;
using cloud.charging.open.chargy.tests.Formats;

#endregion

namespace cloud.charging.open.chargy.tests
{

    /// <summary>
    /// An application exports a verified record as CTR JSON, someone edits what it
    /// shows, and another application opens it. The signatures still hold, because
    /// they cover the original bytes, so the verifiers must compare what is shown.
    ///
    /// Ported from upstream's TamperedRecords.tests.ts.
    /// </summary>
    [TestFixture]
    public class TamperedRecordsTests : AChargyTests
    {

        #region Data

        /// <summary>
        /// One change of an exported record.
        /// </summary>
        private delegate void Change(JObject Measurement, JObject[] Readings, JObject Session, JObject Record);

        private static readonly Dictionary<String, String> fixtures = new() {
            { "Alfen",        "ALFEN/ALFEN-Testdata-03_SAFEXMLContainer.xml"           },
            { "BSM",          "chargeIT/bsm/bsm-ws36a-good.json"                       },
            { "ChargePoint",  "ChargePoint/Testdata-2020-02/0024b1000002e300_2.chargy" },
            { "EDL",          "format-audit/edl.xml"                                   },
            { "EDL40",        "ISA_EDL40/isa-edl-40p-ok.xml"                           },
            { "EMH",          "chargeIT/chargeIT-Testdata-02.chargy"                   },
            { "Mennekes",     "Mennekes/test1.xml"                                     },
            { "OCMF",         "SAFE/SAFE-Testdata-02_emptyXMLNamespace.xml"            },
            { "PCDF",         "PCDF/pcdf-valid-session-01.pcdf"                        }
        };

        #endregion

        #region (private) Helpers

        private static async Task<ChargeTransparencyRecord> Import(FileInfo File)
        {

            var result = await Verify([ File ]);

            Assert.That(result, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(result));

            return (ChargeTransparencyRecord) result;

        }

        /// <summary>
        /// The verified record of a format as an application writes it out.
        /// </summary>
        private static async Task<JObject> Exported(String Format)
        {

            var record = await Import(
                                   new FileInfo(
                                       fixtures[Format],
                                       ReadBinaryFixture(fixtures[Format]),
                                       MIMETypeOf(fixtures[Format])
                                   )
                               );

            Assert.That(StatusOf(record), Is.EqualTo(SessionVerificationResult.ValidSignature), VerificationReport.Format(record));

            return ChargyLib.ParseJSON(record.ToJSON().ToString(Formatting.None));

        }

        private static async Task<ChargeTransparencyRecord> Changed(String Format, Change Change)
        {

            var record       = await Exported(Format);
            var session      = (JObject) record["chargingSessions"]![0]!;
            var measurement  = (JObject) session["measurements"]![0]!;

            Change(measurement, [.. measurement["values"]!.Cast<JObject>()], session, record);

            return await Import(
                             new FileInfo(
                                 "changed.chargy",
                                 Encoding.UTF8.GetBytes(record.ToString(Formatting.None)),
                                 "application/json"
                             )
                         );

        }

        private static SessionVerificationResult? StatusOf(ChargeTransparencyRecord Record)

            => Record.ChargingSessions[0].VerificationResult?.Status;

        private static IReadOnlyList<MeasurementValue> ReadingsOf(ChargeTransparencyRecord Record)

            => Record.ChargingSessions[0].Measurements[0].Values;

        /// <summary>
        /// Add to a number, whether the record writes it as a number or as text.
        /// </summary>
        private static void Add(JObject Target, String Field, Decimal Amount)
        {

            var isText = Target[Field]!.Type == JTokenType.String;
            var sum    = Decimal.Parse(Target[Field]!.ToString(Formatting.None).Trim('"'), NumberStyles.Float, CultureInfo.InvariantCulture) + Amount;

            Target[Field] = isText
                                ? sum.ToString(CultureInfo.InvariantCulture)
                                : sum == Decimal.Truncate(sum)
                                      ? (JToken) (Int64) sum
                                      : sum;

        }

        private static void Append(JObject Target, String Field, String Text)

            => Target[Field] = Target[Field]!.Value<String>() + Text;

        private static JObject Phenomenon(JObject Measurement, Int32 Index = 0)

            => (JObject) Measurement["phenomena"]![Index]!;

        private static String TimeOf(Int64 UnixSeconds)

            => DateTimeOffset.FromUnixTimeSeconds(UnixSeconds).
                              ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

        /// <summary>
        /// Rename the meter wherever the record names it, so that its key is still found.
        /// </summary>
        private static Change RenameMeter(Func<String, String> Rename)

            => (measurement, _, _, record) => {

                   var id = measurement["energyMeterId"]!.Value<String>()!;

                   void Walk(JToken Token)
                   {

                       foreach (var property in Token is JObject json ? json.Properties().ToArray() : [])
                       {

                           if (property.Name.EndsWith("Document", StringComparison.Ordinal))
                               continue;

                           if (property.Value.Type == JTokenType.String && property.Value.Value<String>() == id)
                               property.Value = Rename(id);
                           else
                               Walk(property.Value);

                       }

                       foreach (var item in Token is JArray array ? array.ToArray() : [])
                           Walk(item);

                   }

                   Walk(record);

               };

        /// <summary>
        /// The public key of an OCMF document in the form ChargyCore.TS writes it:
        /// the text together with its coordinates.
        /// </summary>
        private static JObject OCMFKeyWithCoordinates(JObject Reading)
        {

            var document  = (JObject) Reading["ocmfDocument"]!;
            var value     = document["publicKey"]!.Value<String>()!;
            var key       = new JObject(
                                new JProperty("algorithm",  "secp256r1"),
                                new JProperty("encoding",   "hex"),
                                new JProperty("format",     "XY"),
                                new JProperty("value",      value),
                                new JProperty("x",          value[^128..^64].ToLowerInvariant()),
                                new JProperty("y",          value[^64..].    ToLowerInvariant())
                            );

            document["publicKey"]          = key;
            document["publicKeyEncoding"]  = "";

            return key;

        }

        #endregion

        #region (private) Changes

        private static Dictionary<String, Change> Common => new() {
            { "the value",                     (_, readings, _, _)    => Add(readings[^1], "value", 100) },
            { "the timestamp",                 (_, readings, _, _)    => readings[^1]["timestamp"] = "2035-01-01T00:00:00Z" },
            { "the scale",                     (measurement, _, _, _) => measurement["scale"] = 3 },
            { "the OBIS code",                 (measurement, _, _, _) => measurement["obis"]  = "1-0:2.8.0*255" },
            { "the meter",                     RenameMeter(id => (id.StartsWith('1') ? "2" : "1") + id[1..]) },
            { "the unit",                      (measurement, _, _, _) => measurement["unit"]  = measurement["unit"]?.Value<String>() == "kWh" ? "Wh" : "kWh" },
            { "the meter of the session",      (_, _, session, _)     => session["meterId"] = "00000000000000000000" }
        };

        private static Dictionary<String, Change> Phenomena => new() {
            { "an additional phenomenon",      (measurement, _, _, _) => measurement["phenomena"] = new JArray(
                                                                                                        new JObject(
                                                                                                            new JProperty("value", "value"),
                                                                                                            new JProperty("unit",  "kWh"),
                                                                                                            new JProperty("scale", 3)
                                                                                                        )
                                                                                                    ) },
            { "a phenomenon in no array",      (measurement, _, _, _) => measurement["phenomena"] = JObject.Parse("""{ "0": { "unit": "kWh" }, "length": 1 }""") }
        };

        private static Dictionary<String, Change> Scaled => new() {
            { "a flag that drops the scale",   (measurement, _, _, _) => measurement["alreadyScaled"] = true },
            { "a flag that is no boolean",     (measurement, _, _, _) => measurement["alreadyScaled"] = "true" }
        };

        private static Dictionary<String, Change> LaterTime => new() {
            { "a time 2^32 seconds later",     (_, readings, _, _)    => readings[^1]["timestamp"] = TimeOf(ChargyLib.ParseUTC(readings[^1]["timestamp"]!.Value<String>()!).ToUnixTimeSeconds() + (1L << 32)) }
        };

        private static Dictionary<String, Change> Wraps(Int32 Bits, params String[] Fields)

            => Fields.ToDictionary(field => $"{field} + 2^{Bits}",
                                   field => (Change) ((_, readings, _, _) => Add(readings[^1], field, 1L << Bits)));

        /// <summary>
        /// Numbers the typed properties of a measurement cannot hold, or would
        /// quietly make fit.
        /// </summary>
        private static Dictionary<String, Change> Numbers => new() {
            { "a scale that is no integer",    (measurement, _, _, _) => measurement["scale"]       = measurement["scale"]!.Value<Decimal>() + 0.4m },
            { "a scale that is a text",        (measurement, _, _, _) => measurement["scale"]       = measurement["scale"]!.ToString() },
            { "a scale of 2^32",               (measurement, _, _, _) => measurement["scale"]       = 1L << 32 }
        };

        private static readonly Dictionary<String, Dictionary<String, Change>[]> changes = new() {

            { "Alfen", [ Common, Phenomena, Scaled, LaterTime, Numbers, Wraps(32, "secondsIndex", "paginationId"), new() {
                { "the unit code + 256",               (measurement, _, _, _)  => Add   (measurement, "unitEncoded",      256) },
                { "the unit code + 2^16",              (measurement, _, _, _)  => Add   (measurement, "unitEncoded",      65536) },
                { "the scale + 256",                   (measurement, _, _, _)  => Add   (measurement, "scale",            256) },
                { "text after the OBIS code",          (measurement, _, _, _)  => Append(measurement, "obis",             "x") },
                { "a longer firmware version",         (measurement, _, _, _)  => Append(measurement, "adapterFWVersion", "x") },
                { "another adapter",                   (measurement, _, _, _)  => measurement["adapterId"] = "00000000000000000000" },
                { "a shorter meter status",            (_, readings, _, _)     => readings[^1]["statusMeter"] = "1" },
                { "the session counter",               (_, _, session, _)      => Add   (session, "internalSessionId", 1L << 32) },
                { "a longer meter id",                 RenameMeter(id => id + "FF") },
                { "a letter after the meter id",       RenameMeter(id => id + "x") }
            } ] },

            { "BSM", [ Common, Scaled, LaterTime, Numbers,
                       Wraps(32, "Typ", "RCR", "TotWhImp", "RCnt", "OS", "Epoch", "EpochSetCnt", "EpochSetOS", "DI", "DO", "Evt", "W", "TZO"), new() {
                { "a phenomenon in no array",          Phenomena["a phenomenon in no array"] },
                { "RCR and the value + 2^32",          (_, readings, _, _)     => { Add(readings[^1], "RCR", 1L << 32); Add(readings[^1], "value", 1L << 32); } },
                { "Epoch and the time + 2^32",         (_, readings, _, _)     => {
                                                                                      Add(readings[^1], "Epoch", 1L << 32);
                                                                                      readings[^1]["timestamp"] = TimeOf(readings[^1]["Epoch"]!.Value<Int64>());
                                                                                  } },
                { "the unit of the phenomenon",        (measurement, _, _, _)  => Phenomenon(measurement)["unit"]        = "kWh" },
                { "the unit code of the phenomenon",   (measurement, _, _, _)  => Phenomenon(measurement)["unitEncoded"] = 22 },
                { "the scale of the phenomenon",       (measurement, _, _, _)  => Add(Phenomenon(measurement), "scale", 1) },
                { "the OBIS code of the phenomenon",   (measurement, _, _, _)  => Phenomenon(measurement)["obis"]        = "1-0:2.8.0*255" },
                { "the register of the phenomenon",    (measurement, _, _, _)  => Phenomenon(measurement)["value"]       = "TotWhImp" },
                { "an unknown register",               (measurement, _, _, _)  => Phenomenon(measurement, 1)["value"]    = "constructor" },
                { "the unit of the total register",    (measurement, _, _, _)  => Phenomenon(measurement, 1)["unit"]     = "kWh" },
                { "the scale of the total register",   (measurement, _, _, _)  => Phenomenon(measurement, 1)["scale"]    = 3 },
                { "the order of the phenomena",        (measurement, _, _, _)  => measurement["phenomena"] = new JArray(measurement["phenomena"]!.Reverse()) },
                { "an entry that is no phenomenon",    (measurement, _, _, _)  => ((JArray) measurement["phenomena"]!).Add("x") },
                { "the scale factor + 256",            (_, readings, _, _)     => Add(readings[^1], "RCR_SF", 256) },
                // The signed meter id is MA1. All other places, the key included, can be renamed together.
                { "the meter except its signed id",    (measurement, readings, session, record) => {
                                                                                      var signed = readings.Select(reading => reading["MA1"]!.Value<String>()).ToArray();
                                                                                      RenameMeter(id => (id.StartsWith('1') ? "2" : "1") + id[1..])(measurement, readings, session, record);
                                                                                      foreach (var (index, reading) in readings.Index())
                                                                                          reading["MA1"] = signed[index];
                                                                                  } },
                { "the scale factor + 2^32",           (_, readings, _, _)     => Add(readings[^1], "RCR_SF", 1L << 32) },
                { "the unit of RCR",                   (_, readings, _, _)     => readings[^1]["RCR_Unit"] = "kWh" },
                { "the unit of the power",             (_, readings, _, _)     => readings[^1]["W_Unit"]   = "kW" }
            } ] },

            { "ChargePoint", [ Common, Phenomena, Scaled, LaterTime, Numbers, new() {
                { "the first value",                   (_, readings, _, _)     => Add(readings[0], "value", -10) },
                { "an additional reading",             (measurement, readings, _, _) => ((JArray) measurement["values"]!).Add(readings[^1].DeepClone()) },
                { "the order of the readings",         (measurement, _, _, _)  => measurement["values"] = new JArray(measurement["values"]!.Reverse()) },
                { "no unit",                           (measurement, _, _, _)  => measurement.Remove("unit") }
            } ] },

            { "EDL", [ Common, Phenomena, Scaled, LaterTime, Numbers, Wraps(32, "secondsIndex") ] },

            { "EDL40", [ Common, Phenomena, Numbers, new() {
                { "the unit code",                     (measurement, _, _, _)  => measurement["unitEncoded"] = 22 },
                { "the server id",                     (measurement, _, _, _)  => measurement["serverId"]    = "00000000000000000000" },
                { "the public key",                    (measurement, _, _, _)  => measurement["publicKey"]   = "00" },
                { "no flag for the scaled value",      (measurement, _, _, _)  => measurement.Remove("alreadyScaled") }
            } ] },

            { "EMH", [ Common, Phenomena, Scaled, LaterTime, Numbers, Wraps(32, "secondsIndex"), new() {
                { "a unit of no energy",               (measurement, _, _, _)  => measurement["unit"] = "xyz" },
                { "a unit that is no text",            (measurement, _, _, _)  => measurement["unit"] = 5 },
                { "a unit code that is a text",        (measurement, _, _, _)  => measurement["unitEncoded"] = "30" },
                { "the unit of a reading",             (_, readings, _, _)     => readings[^1]["emhUnit"]!["unit"] = "kWh" },
                { "text after the OBIS code",          (measurement, _, _, _)  => Append(measurement,  "obis",         "x") },
                { "a longer pagination",               (_, readings, _, _)     => Append(readings[^1], "paginationId", "F") },
                { "another status beside the signed",  (_, readings, _, _)     => { readings[^1]["statusMeter"] = readings[^1]["infoStatus"] ?? readings[^1]["statusMeter"]; readings[^1]["infoStatus"] = "00"; } },
                { "a longer meter id",                 RenameMeter(id => id + "FF") }
            } ] },

            { "Mennekes", [ Common, Phenomena, Scaled, LaterTime, Numbers, Wraps(32, "secondsIndex", "paginationId"), new() {
                { "the unit code",                     (measurement, _, _, _)  => measurement["unitEncoded"] = 22 },
                { "the scale + 256",                   (measurement, _, _, _)  => Add(measurement, "scale", 256) },
                { "the meter status shown",            (_, readings, _, _)     => readings[^1]["statusMeter"]  = "1" },
                { "the logbook index shown",           (_, readings, _, _)     => readings[^1]["logBookIndex"] = "1" },
                { "the event counter + 2^16",          (_, readings, _, _)     => {
                                                                                      foreach (var reading in readings)
                                                                                      {
                                                                                          Add(reading, "eventCounter", 65536);
                                                                                          Add(reading, "logBookIndex", 65536);
                                                                                      }
                                                                                  } }
            } ] },

            { "OCMF", [ Common, Phenomena, Numbers, new() {
                // The last reading had no result, and the session took over that of the reading before.
                { "a value without its signed document", (_, readings, _, _)   => { Add(readings[^1], "value", 500); readings[^1].Remove("ocmfDocument"); } },
                { "a value without its signed text",     (_, readings, _, _)   => { Add(readings[^1], "value", 500); ((JObject) readings[^1]["ocmfDocument"]!).Remove("raw"); } },
                { "the public key shown",                (_, readings, _, _)   => {
                                                                                      var key  = OCMFKeyWithCoordinates(readings[^1]);
                                                                                      var text = key["value"]!.Value<String>()!;
                                                                                      key["value"] = text[..^4] + (text.EndsWith("AAAA", StringComparison.Ordinal) ? "BBBB" : "AAAA");
                                                                                  } },
                { "a public key that is no text",        (_, readings, _, _)   => OCMFKeyWithCoordinates(readings[^1])["value"] = 5 }
            } ] },

            { "PCDF", [ Common, Phenomena, Numbers ] }

        };

        private static IEnumerable<TestCaseData> Formats

            => fixtures.Keys.Select(format => new TestCaseData(format));

        private static IEnumerable<TestCaseData> Tamperings

            => changes.SelectMany(format => format.Value.SelectMany(group => group.Keys.Select(change => new TestCaseData(format.Key, change))));

        #endregion


        #region KeepsAnUnchangedRecordValid(Format)

        [TestCaseSource(nameof(Formats))]
        public async Task KeepsAnUnchangedRecordValid(String Format)
        {

            var record = await Changed(Format, (_, _, _, _) => { });

            Assert.Multiple(() => {

                Assert.That(StatusOf(record), Is.EqualTo(SessionVerificationResult.ValidSignature), VerificationReport.Format(record));

                Assert.That(ReadingsOf(record).Select(value => value.Result?.Status),
                            Is.All.EqualTo(VerificationResult.ValidSignature).
                               Or.EqualTo(VerificationResult.StartValue).
                               Or.EqualTo(VerificationResult.StopValue));

            });

        }

        #endregion

        #region RefusesARecordWithAChangeOf(Format, Name)

        [TestCaseSource(nameof(Tamperings))]
        public async Task RefusesARecordWithAChangeOf(String Format, String Name)
        {

            var record = await Changed(Format, changes[Format].First(group => group.ContainsKey(Name))[Name]);

            Assert.Multiple(() => {

                Assert.That(StatusOf(record), Is.Not.Null.And.Not.EqualTo(SessionVerificationResult.ValidSignature), VerificationReport.Format(record));

                Assert.That(ReadingsOf(record).All(value => value.Result?.Status == VerificationResult.ValidSignature), Is.False);

            });

        }

        #endregion


#region SaysWhatIsMissing(Format, Missing, Status, Signature, PublicKey, Readings)

        private static readonly Dictionary<String, Change> missing = new() {
            { "noKeys",      (_, _, _, record)      => EveryKeyList(record, keys => keys.Clear())                                                               },
            { "shortKey",    (_, _, _, record)      => EveryKeyList(record, keys => SetValue(keys, _ => "aabb"))                                                },
            { "offCurve",    (_, _, _, record)      => EveryKeyList(record, keys => SetValue(keys, key => "04" + String.Concat(Enumerable.Repeat("01", (key.Length - 2) / 2)))) },
            { "otherMeter",  (measurement, _, _, _) => measurement["energyMeterId"] = "NONEXISTENT"                                                             },
            { "oneReading",         (_, readings, _, _)    => readings[^1].Remove()                                                                                    },
            { "noReadings",       (_, _, session, _)     => session["measurements"] = new JArray()                                                                   }
        };

        private static void EveryKeyList(JObject Record, Action<JArray> Change)
        {
            foreach (var keys in Record.DescendantsAndSelf().OfType<JObject>().Select(item => item["publicKeys"]).OfType<JArray>().ToArray())
                Change(keys);
        }

        private static void SetValue(JArray Keys, Func<String, String> Change)
        {
            foreach (var key in Keys.OfType<JObject>())
                key["value"] = Change(key["value"]!.Value<String>()!);
        }

        /// <summary>
        /// A record without its keys, with keys that are none, that names a meter it
        /// does not describe, or without one or all of its readings. The documents of
        /// OCMF, EDL40 and PCDF carry their own key.
        /// </summary>
        [TestCase("Alfen",        "noKeys",       "InvalidSignature",                "not-evaluated",  "missing",        "PublicKeyNotFound,PublicKeyNotFound")]
        [TestCase("Alfen",        "shortKey",     "InvalidSignature",                "not-evaluated",  "invalid",        "InvalidPublicKey,InvalidPublicKey")]
        [TestCase("Alfen",        "offCurve",     "InvalidSignature",                "not-evaluated",  "invalid",        "InvalidPublicKey,InvalidPublicKey")]
        [TestCase("Alfen",        "otherMeter",   "InvalidSignature",                "not-evaluated",  "not-evaluated",  "EnergyMeterNotFound,EnergyMeterNotFound")]
        [TestCase("Alfen",        "oneReading",          "AtLeastTwoMeasurementsRequired",  "not-evaluated",  "not-evaluated",  "")]
        [TestCase("Alfen",        "noReadings",        "UnknownSessionFormat",            "not-evaluated",  "not-evaluated",  "")]
        [TestCase("BSM",          "noKeys",       "InvalidSignature",                "not-evaluated",  "missing",        "PublicKeyNotFound,PublicKeyNotFound")]
        [TestCase("BSM",          "shortKey",     "InvalidSignature",                "not-evaluated",  "invalid",        "InvalidPublicKey,InvalidPublicKey")]
        [TestCase("BSM",          "offCurve",     "InvalidSignature",                "not-evaluated",  "invalid",        "InvalidPublicKey,InvalidPublicKey")]
        [TestCase("BSM",          "otherMeter",   "InvalidSignature",                "not-evaluated",  "not-evaluated",  "EnergyMeterNotFound,EnergyMeterNotFound")]
        [TestCase("BSM",          "oneReading",          "AtLeastTwoMeasurementsRequired",  "not-evaluated",  "not-evaluated",  "")]
        [TestCase("BSM",          "noReadings",        "UnknownSessionFormat",            "not-evaluated",  "not-evaluated",  "")]
        [TestCase("ChargePoint",  "noKeys",       "PublicKeyNotFound",               "not-evaluated",  "missing",        "")]
        [TestCase("ChargePoint",  "offCurve",     "InvalidSignature",                "invalid",        "not-evaluated",  "StartValue,StopValue")]
        [TestCase("ChargePoint",  "otherMeter",   "InvalidMeasurement",              "not-evaluated",  "not-evaluated",  "InvalidMeasurement,InvalidMeasurement")]
        [TestCase("ChargePoint",  "oneReading",          "AtLeastTwoMeasurementsRequired",  "not-evaluated",  "not-evaluated",  "")]
        [TestCase("ChargePoint",  "noReadings",        "ValidSignature",                  "valid",          "used",           "")]
        [TestCase("EDL",          "noKeys",       "InvalidSignature",                "not-evaluated",  "missing",        "PublicKeyNotFound,PublicKeyNotFound")]
        [TestCase("EDL",          "shortKey",     "InvalidSignature",                "not-evaluated",  "invalid",        "InvalidPublicKey,InvalidPublicKey")]
        [TestCase("EDL",          "offCurve",     "InvalidSignature",                "not-evaluated",  "invalid",        "InvalidPublicKey,InvalidPublicKey")]
        [TestCase("EDL",          "otherMeter",   "InvalidSignature",                "not-evaluated",  "not-evaluated",  "EnergyMeterNotFound,EnergyMeterNotFound")]
        [TestCase("EDL",          "oneReading",          "AtLeastTwoMeasurementsRequired",  "not-evaluated",  "not-evaluated",  "")]
        [TestCase("EDL",          "noReadings",        "UnknownSessionFormat",            "not-evaluated",  "not-evaluated",  "")]
        [TestCase("EDL40",        "noKeys",       "ValidSignature",                  "valid",          "used",           "ValidSignature,ValidSignature")]
        [TestCase("EDL40",        "shortKey",     "ValidSignature",                  "valid",          "used",           "ValidSignature,ValidSignature")]
        [TestCase("EDL40",        "offCurve",     "ValidSignature",                  "valid",          "used",           "ValidSignature,ValidSignature")]
        [TestCase("EDL40",        "otherMeter",   "InvalidSignature",                "not-evaluated",  "not-evaluated",  "InvalidMeasurement,InvalidMeasurement")]
        [TestCase("EDL40",        "oneReading",          "ValidSignature",                  "valid",          "used",           "ValidSignature")]
        [TestCase("EDL40",        "noReadings",        "InvalidSessionFormat",            "not-evaluated",  "not-evaluated",  "")]
        [TestCase("EMH",          "noKeys",       "InvalidSignature",                "not-evaluated",  "missing",        "PublicKeyNotFound,PublicKeyNotFound")]
        [TestCase("EMH",          "shortKey",     "InvalidSignature",                "not-evaluated",  "invalid",        "InvalidPublicKey,InvalidPublicKey")]
        [TestCase("EMH",          "offCurve",     "InvalidSignature",                "not-evaluated",  "invalid",        "InvalidPublicKey,InvalidPublicKey")]
        [TestCase("EMH",          "otherMeter",   "InvalidSignature",                "not-evaluated",  "not-evaluated",  "EnergyMeterNotFound,EnergyMeterNotFound")]
        [TestCase("EMH",          "oneReading",          "AtLeastTwoMeasurementsRequired",  "not-evaluated",  "not-evaluated",  "")]
        [TestCase("EMH",          "noReadings",        "UnknownSessionFormat",            "not-evaluated",  "not-evaluated",  "")]
        [TestCase("Mennekes",     "noKeys",       "InvalidSignature",                "not-evaluated",  "missing",        "PublicKeyNotFound,PublicKeyNotFound")]
        [TestCase("Mennekes",     "shortKey",     "InvalidSignature",                "not-evaluated",  "invalid",        "InvalidPublicKey,InvalidPublicKey")]
        [TestCase("Mennekes",     "offCurve",     "InvalidSignature",                "not-evaluated",  "invalid",        "InvalidPublicKey,InvalidPublicKey")]
        [TestCase("Mennekes",     "otherMeter",   "InvalidSignature",                "not-evaluated",  "not-evaluated",  "EnergyMeterNotFound,EnergyMeterNotFound")]
        [TestCase("Mennekes",     "oneReading",          "AtLeastTwoMeasurementsRequired",  "not-evaluated",  "not-evaluated",  "")]
        [TestCase("Mennekes",     "noReadings",        "UnknownSessionFormat",            "not-evaluated",  "not-evaluated",  "")]
        [TestCase("OCMF",         "noKeys",       "ValidSignature",                  "valid",          "used",           "ValidSignature,ValidSignature,ValidSignature")]
        [TestCase("OCMF",         "shortKey",     "ValidSignature",                  "valid",          "used",           "ValidSignature,ValidSignature,ValidSignature")]
        [TestCase("OCMF",         "offCurve",     "ValidSignature",                  "valid",          "used",           "ValidSignature,ValidSignature,ValidSignature")]
        [TestCase("OCMF",         "otherMeter",   "InvalidMeasurement",              "not-evaluated",  "not-evaluated",  "InvalidMeasurement,InvalidMeasurement,InvalidMeasurement")]
        [TestCase("OCMF",         "oneReading",          "ValidSignature",                  "valid",          "used",           "ValidSignature,ValidSignature")]
        [TestCase("OCMF",         "noReadings",        "Unvalidated",                     "not-evaluated",  "not-evaluated",  "")]
        [TestCase("PCDF",         "noKeys",       "ValidSignature",                  "valid",          "used",           "ValidSignature")]
        [TestCase("PCDF",         "otherMeter",   "InvalidMeasurement",              "not-evaluated",  "not-evaluated",  "InvalidMeasurement")]
        [TestCase("PCDF",         "oneReading",          "InvalidSessionFormat",            "not-evaluated",  "not-evaluated",  "")]
        [TestCase("PCDF",         "noReadings",        "InvalidSessionFormat",            "not-evaluated",  "not-evaluated",  "")]
        public async Task SaysWhatIsMissing(String Format, String Missing, String Status, String Signature, String PublicKey, String Readings)
        {

            var record      = await Changed(Format, missing[Missing]);
            var session     = record.ChargingSessions[0];
            var dimensions  = session.Dimensions!;
            var statuses    = session.Measurements.SelectMany(measurement => measurement.Values).Select(value => value.Result?.Status);

            Assert.Multiple(() => {
                Assert.That(StatusOf(record)?.ToString(),  Is.EqualTo(Status), VerificationReport.Format(record));
                Assert.That(dimensions.Signature,          Is.EqualTo(Signature));
                Assert.That(dimensions.PublicKey,          Is.EqualTo(PublicKey));

                // Without a check of the readings upstream leaves their status out.
                Assert.That(statuses.Any(status => status is not null && status != VerificationResult.Unvalidated) ? String.Join(",", statuses) : "",
                            Is.EqualTo(Readings));
            });

        }

        #endregion

        #region DoesNotKeepTheResultARecordClaimsForASeries(Format)

        /// <summary>
        /// The result of a series is a result of this run, or it is none.
        /// </summary>
        [TestCase("Alfen")]
        [TestCase("BSM")]
        [TestCase("ChargePoint")]
        [TestCase("EDL")]
        [TestCase("EDL40")]
        [TestCase("EMH")]
        [TestCase("Mennekes")]
        [TestCase("OCMF")]
        [TestCase("PCDF")]
        public async Task DoesNotKeepTheResultARecordClaimsForASeries(String Format)
        {

            var record = await Changed(Format, (measurement, readings, _, _) => {
                             measurement["verificationResult"] = new JObject { ["status"] = "ValidSignature" };
                             Add(readings[^1], "value", 100);
                         });

            Assert.That(record.ChargingSessions[0].Measurements[0].VerificationResult?.Status,
                        Is.Not.EqualTo(VerificationResult.ValidSignature));

            Assert.That(record.ToJSON()["chargingSessions"]![0]!["measurements"]![0]!["verificationResult"]?["status"]?.Value<String>(),
                        Is.Not.EqualTo("ValidSignature"));

        }

        #endregion

        #region NamesTheUnitAsTheReason()

        [Test]
        public async Task NamesTheUnitAsTheReason()
        {

            var record = await Changed("Mennekes", (measurement, _, _, _) => measurement["unit"] = "kWh");
            var result = ReadingsOf(record)[0].Result;

            Assert.Multiple(() => {
                Assert.That(result?.Status,                               Is.EqualTo(VerificationResult.InvalidMeasurement));
                Assert.That(result?.Errors.Select(error => error.Code),   Is.EqualTo(new[] { "Verification_UnitDescriptorMismatch" }));
            });

        }

        #endregion

        #region NamesTheReason(...)

        private const String unitMismatch       = "Verification_UnitDescriptorMismatch";
        private const String signatureMismatch  = "Verification_SignatureMismatch";

        private static IEnumerable<String?> CodesOf(ChargeTransparencyRecord Record)

            => ReadingsOf(Record)[^1].Result?.Errors.Select(error => error.Code) ?? [];

        private static readonly Dictionary<String, (String Code, Change Change)> reasons = new() {
            { "the unit",                 (unitMismatch,       Common["the unit"]) },
            { "the scale",                (unitMismatch,       (measurement, _, _, _) => measurement["scale"] = 5) },
            { "a phenomenon",             (unitMismatch,       Phenomena["an additional phenomenon"]) },
            { "the unit and the value",   (unitMismatch,       (measurement, readings, session, record) => {
                                                                   Common["the unit"] (measurement, readings, session, record);
                                                                   Common["the value"](measurement, readings, session, record);
                                                               }) },
            { "the timestamp",            (signatureMismatch,  Common["the timestamp"]) },
            { "the OBIS code",            (signatureMismatch,  Common["the OBIS code"]) },
            { "the meter of the session", (signatureMismatch,  Common["the meter of the session"]) }
        };

        private static IEnumerable<TestCaseData> Reasons

            => new[] { "OCMF", "EDL40", "PCDF" }.SelectMany(format => reasons.Keys.Select(change => new TestCaseData(format, change)));

        [TestCaseSource(nameof(Formats))]
        public async Task NamesTheReasonWhenTheValueWasChanged(String Format)
        {

            var record = await Changed(Format, Common["the value"]);

            Assert.That(CodesOf(record), Is.EqualTo(new[] { signatureMismatch }), VerificationReport.Format(record));

        }

        /// <summary>
        /// The signature of these documents is valid, but the reading shown is not the one
        /// they sign. A changed unit or scale is named first, even beside a changed value.
        /// </summary>
        [TestCaseSource(nameof(Reasons))]
        public async Task NamesTheReasonWhenTheDocumentSignsAnotherReading(String Format, String Name)
        {

            var record = await Changed(Format, reasons[Name].Change);

            Assert.Multiple(() => {
                Assert.That(ReadingsOf(record)[^1].Result?.Status,  Is.EqualTo(VerificationResult.InvalidMeasurement));
                Assert.That(CodesOf(record),                        Is.EqualTo(new[] { reasons[Name].Code }));
            });

        }

        /// <summary>
        /// The reasons found when the document is verified again are not lost.
        /// </summary>
        [TestCase("the signature",  "InvalidSignature",  signatureMismatch)]
        [TestCase("the key",        "InvalidPublicKey",  "Verification_PublicKeyDecodingFailed")]
        public async Task KeepsTheReasonOfAnInvalidOCMFDocument(String Name, String Status, String Code)
        {

            var record = await Changed("OCMF", Name == "the key"
                                                   ? changes["OCMF"][^1]["the public key shown"]
                                                   : (_, readings, _, _) => {

                                                         foreach (var reading in readings)
                                                         {
                                                             var document  = (JObject) reading["ocmfDocument"]!;
                                                             var raw       = document["raw"]!.Value<String>()!;
                                                             var end       = raw.LastIndexOf('"') - 1;
                                                             document["raw"] = raw[..end] + (raw[end] == '1' ? "2" : "1") + raw[(end + 1)..];
                                                         }

                                                     });

            Assert.Multiple(() => {
                Assert.That(ReadingsOf(record)[^1].Result?.Status.ToString(),  Is.EqualTo(Status));
                Assert.That(CodesOf(record),                                   Is.EqualTo(new[] { Code }));
            });

        }

        [TestCase("OCMF")]
        [TestCase("EDL40")]
        [TestCase("PCDF")]
        public async Task StatesNoReasonInAnUnchangedRecord(String Format)

            => Assert.That(CodesOf(await Changed(Format, (_, _, _, _) => { })), Is.Empty);

        #endregion

        #region MarksOnlyTheChargePointReadingThatIsNotSigned()

        [Test]
        public async Task MarksOnlyTheChargePointReadingThatIsNotSigned()
        {

            var record  = await Changed("ChargePoint", (_, readings, _, _) => Add(readings[^1], "value", 100));
            var result  = record.ChargingSessions[0].VerificationResult;

            Assert.Multiple(() => {
                Assert.That(result?.Status,                                            Is.EqualTo(SessionVerificationResult.InvalidMeasurement));
                Assert.That(result?.Errors.Select(error => error.Code),                Is.EqualTo(new[] { "Verification_SignatureMismatch" }));
                Assert.That(ReadingsOf(record).Select(value => value.Result?.Status),  Is.EqualTo(new VerificationResult?[] { VerificationResult.StartValue, VerificationResult.InvalidMeasurement }));
                Assert.That(record.ChargingSessions[0].Dimensions?.Signature,          Is.EqualTo("not-evaluated"));
            });

        }

        #endregion

        #region KeepsTheApplicationsCopyOfTheFirstBSMPhenomenon()

        [Test]
        public async Task KeepsTheApplicationsCopyOfTheFirstBSMPhenomenon()
        {

            var record = await Changed("BSM", (measurement, _, _, _) => {
                             foreach (var name in new[] { "name", "obis", "unit", "unitEncoded", "valueType", "scale" })
                                 measurement[name] = Phenomenon(measurement)[name]?.DeepClone();
                         });

            Assert.That(StatusOf(record), Is.EqualTo(SessionVerificationResult.ValidSignature), VerificationReport.Format(record));

        }

        #endregion

        #region KeepsTheSameInstantInAnotherTimeZoneWhereTheMeterSignsUTC()

        [Test]
        public async Task KeepsTheSameInstantInAnotherTimeZoneWhereTheMeterSignsUTC()
        {

            var record = await Changed("BSM", (_, readings, _, _) => {
                             foreach (var reading in readings)
                                 reading["timestamp"] = TimeOf(ChargyLib.ParseUTC(reading["timestamp"]!.Value<String>()!).ToUnixTimeSeconds());
                         });

            Assert.That(StatusOf(record), Is.EqualTo(SessionVerificationResult.ValidSignature), VerificationReport.Format(record));

        }

        #endregion

        #region DoesNotKeepTheStatusADocumentClaimsWhenNothingWasVerified(Format)

        [TestCase("OCMF")]
        [TestCase("EDL40")]
        [TestCase("PCDF")]
        public async Task DoesNotKeepTheStatusADocumentClaimsWhenNothingWasVerified(String Format)
        {

            var field   = Format.ToLowerInvariant() + "Document";
            var record  = await Changed(Format, (_, readings, _, _) => {
                              foreach (var reading in readings)
                              {
                                  var document = (JObject) reading[field]!;
                                  document.Remove(Format == "OCMF" ? "publicKey" : "raw");
                                  document["validationStatus"] = "ValidSignature";
                              }
                          });

            Assert.Multiple(() => {

                Assert.That(StatusOf(record), Is.Not.EqualTo(SessionVerificationResult.ValidSignature));

                Assert.That(ReadingsOf(record).Select(value => value.ToJSON()[field]?["validationStatus"]?.Value<String>()),
                            Is.All.EqualTo("Unvalidated"));

            });

        }

        #endregion

        #region ShowsTheSignedOCMFPayloadNotTheOneTheRecordStates()

        [Test]
        public async Task ShowsTheSignedOCMFPayloadNotTheOneTheRecordStates()
        {

            var record = await Changed("OCMF", (_, readings, _, _) => {

                             Add(readings[^1], "value", 100);

                             foreach (var stated in readings[^1]["ocmfDocument"]!["payload"]!["RD"]!)
                                 stated["RV"] = 9999;

                         });

            Assert.Multiple(() => {
                Assert.That(StatusOf(record),                               Is.EqualTo(SessionVerificationResult.InvalidMeasurement));
                Assert.That(record.ToJSON().ToString(Formatting.None),      Does.Not.Contain("9999,"));
            });

        }

        #endregion

        #region CannotCheckTheUpperBitsOfAMennekesMeterStatus()

        /// <summary>
        /// The station states 32 bits, but the format signs the lowest byte only.
        /// </summary>
        [Test]
        public async Task CannotCheckTheUpperBitsOfAMennekesMeterStatus()
        {

            var record = await Changed("Mennekes", (_, readings, _, _) => {
                             Add(readings[^1], "meterStatusNumber", 256);
                             readings[^1]["statusMeter"] = readings[^1]["meterStatusNumber"]!.ToString();
                         });

            Assert.That(StatusOf(record), Is.EqualTo(SessionVerificationResult.ValidSignature), VerificationReport.Format(record));

        }

        #endregion

        #region AcceptsTheStatusWordOfAnEMHMeterUnderBothNames(Dropped)

        /// <summary>
        /// ChargyCore.TS writes "infoStatus", earlier versions of this library wrote "statusMeter".
        /// </summary>
        [TestCase("infoStatus")]
        [TestCase("statusMeter")]
        public async Task AcceptsTheStatusWordOfAnEMHMeterUnderBothNames(String Dropped)
        {

            var record = await Changed("EMH", (_, readings, _, _) => {
                             foreach (var reading in readings)
                                 Assert.That(reading.Remove(Dropped), Is.True);
                         });

            Assert.That(StatusOf(record), Is.EqualTo(SessionVerificationResult.ValidSignature), VerificationReport.Format(record));

        }

        #endregion

        #region AcceptsWhatEarlierVersionsOfThisLibraryWrote(Format)

        [TestCase("OCMF")]
        [TestCase("EDL40")]
        [TestCase("BSM")]
        public async Task AcceptsWhatEarlierVersionsOfThisLibraryWrote(String Format)
        {

            var record = await Changed(Format, (measurement, readings, _, _) => {
                             foreach (var reading in readings)
                             {

                                 if (Format == "OCMF")
                                 {
                                     Assert.That(reading["timeSync"]!.Value<String>(), Is.EqualTo("unknown"));
                                     reading["timeSync"] = "U";
                                 }

                                 if (Format == "EDL40")
                                 {
                                     Assert.That(reading["paginationId"]!.Type, Is.EqualTo(JTokenType.Integer));
                                     reading["paginationId"] = reading["paginationId"]!.ToString();
                                 }

                             }
                         });

            Assert.That(StatusOf(record), Is.EqualTo(SessionVerificationResult.ValidSignature), VerificationReport.Format(record));

        }

        #endregion

        #region RefusesEntriesThatAreNoReadings(Format, Entry)

        /// <summary>
        /// Entries that cannot be read were not verified, but a report and the
        /// energy calculation find them in the JSON all the same.
        /// </summary>
        [Test]
        public async Task RefusesEntriesThatAreNoReadings([Values("Alfen", "BSM", "ChargePoint", "EDL", "EDL40", "EMH", "Mennekes", "OCMF", "PCDF")] String  Format,
                                                          [Values("no timestamp", "no value", "no object", "no measurement")]                       String  Entry)
        {

            var record = await Changed(Format, (measurement, _, session, _) => {
                             switch (Entry)
                             {
                                 case "no timestamp":    ((JArray) measurement["values"]!).Add(new JObject(new JProperty("value", 999999)));                           break;
                                 case "no value":        ((JArray) measurement["values"]!).Add(new JObject(new JProperty("timestamp", "2030-01-01T00:00:00Z")));       break;
                                 case "no object":       ((JArray) measurement["values"]!).Add(999999);                                                               break;
                                 case "no measurement":  ((JArray) session["measurements"]!).AddFirst("none");                                                        break;
                             }
                         });

            Assert.That(StatusOf(record), Is.Not.EqualTo(SessionVerificationResult.ValidSignature), VerificationReport.Format(record));

        }

        #endregion

        #region DoesNotThrowOnFieldsOfAnotherType(Format)

        /// <summary>
        /// Fields that are no number, no text or missing are an answer about the
        /// record, not an exception.
        /// </summary>
        [Test]
        public async Task DoesNotThrowOnFieldsOfAnotherType([Values("Alfen", "BSM", "EMH", "Mennekes", "OCMF")] String  Format,
                                                            [Values("scale", "unit", "unitEncoded", "obis", "energyMeterId")] String  Field,
                                                            [Values("null", "{}", "[]", "1e19", "10000000000000000000", "true")] String  Value)
        {

            var record = await Changed(Format, (measurement, _, _, _) => measurement[Field] = JToken.Parse(Value));

            // A missing unit, unit code or scale is not a contradiction, and no OCMF
            // document signs a unit code: it names the unit itself.
            if (Value != "null" && !(Format == "OCMF" && Field == "unitEncoded"))
                Assert.That(StatusOf(record), Is.Not.EqualTo(SessionVerificationResult.ValidSignature), VerificationReport.Format(record));

        }

        #endregion

        #region RefusesAValueOrAMeterOfAnotherType(Format, Field, Value)

        [Test]
        public async Task RefusesAValueOrAMeterOfAnotherType([Values("Alfen", "BSM", "ChargePoint", "EDL", "EDL40", "EMH", "Mennekes", "OCMF", "PCDF")] String  Format,
                                                             [Values("value", "meterId")]                                                               String  Field,
                                                             [Values("{}", "[]", "1e19", "1e300", "10000000000000000000", "true")]                      String  Value)
        {

            var record = await Changed(Format, (_, readings, session, _) => (Field == "value" ? readings[^1] : session)[Field] = JToken.Parse(Value));

            Assert.That(StatusOf(record), Is.Not.EqualTo(SessionVerificationResult.ValidSignature), VerificationReport.Format(record));

        }

        #endregion

        #region ComparesTheUnitWithAUnitCodeWrittenAsText(Unit, Expected)

        /// <summary>
        /// The signed byte is the same for a code given as text.
        /// </summary>
        [TestCase(null,   SessionVerificationResult.ValidSignature)]
        [TestCase("Wh",   SessionVerificationResult.ValidSignature)]
        [TestCase("MW",   SessionVerificationResult.InvalidSignature)]
        [TestCase("xyz",  SessionVerificationResult.InvalidSignature)]
        public async Task ComparesTheUnitWithAUnitCodeWrittenAsText(String? Unit, SessionVerificationResult Expected)
        {

            var record = await Changed("Alfen", (measurement, _, _, _) => {
                             measurement["unitEncoded"]  = "30";
                             measurement["unit"]         = Unit;
                         });

            Assert.That(StatusOf(record), Is.EqualTo(Expected), VerificationReport.Format(record));

        }

        #endregion

        #region RefusesATimestampOnlyDotNETCanRead(Format)

        [TestCase("Alfen")]
        [TestCase("BSM")]
        [TestCase("ChargePoint")]
        [TestCase("EDL")]
        [TestCase("EMH")]
        [TestCase("Mennekes")]
        public async Task RefusesATimestampOnlyDotNETCanRead(String Format)
        {

            var record = await Changed(Format, (_, readings, _, _) => readings[^1]["timestamp"] = "00" + readings[^1]["timestamp"]!.Value<String>());

            Assert.That(StatusOf(record), Is.Not.EqualTo(SessionVerificationResult.ValidSignature), VerificationReport.Format(record));

        }

        #endregion

        #region VerifiesAnOCMFKeyThatStatesItsCoordinatesOnly(Case, Expected)

        [TestCase("no text",     SessionVerificationResult.ValidSignature)]
        [TestCase("empty text",  SessionVerificationResult.ValidSignature)]
        [TestCase("no x",        SessionVerificationResult.InvalidPublicKey)]
        [TestCase("another x",   SessionVerificationResult.InvalidPublicKey)]
        // The signature algorithm of the document says which curve it is.
        [TestCase("no curve",    SessionVerificationResult.ValidSignature)]
        public async Task VerifiesAnOCMFKeyThatStatesItsCoordinatesOnly(String Case, SessionVerificationResult Expected)
        {

            var record = await Changed("OCMF", (_, readings, _, _) => {
                             foreach (var reading in readings)
                             {

                                 var key = OCMFKeyWithCoordinates(reading);

                                 switch (Case)
                                 {
                                     case "no text":     key.Remove("value");                                          break;
                                     case "empty text":  key["value"] = "";                                            break;
                                     case "no x":        key["x"]     = "";                                            break;
                                     case "another x":   key.Remove("value"); key["x"] = new String('1', 64);          break;
                                     case "no curve":    key.Remove("value"); key.Remove("algorithm");                 break;
                                 }

                             }
                         });

            Assert.That(StatusOf(record), Is.EqualTo(Expected), VerificationReport.Format(record));

        }

        #endregion

        #region RefusesAMennekesReadingWithAScaleOfItsOwn()

        /// <summary>
        /// A record shows one scale for all readings. A station that signs the last
        /// reading with another one shows an energy that nobody signed.
        /// </summary>
        [TestCase(-1, true)]
        [TestCase( 0, false)]
        public async Task RefusesAMennekesReadingWithAScaleOfItsOwn(Int32 EndScale, Boolean Valid)
        {

            var keyPair    = OCMFTestSigner.NewKeyPair("secp192r1");
            var point      = ((ECPublicKeyParameters) keyPair.Public).Q.Normalize().GetEncoded(false);

            MennekesMeasurement Reading(String Time, Int64 Value, Int32 Scale, Int64 Pagination, String? Signature = null)
                => new() {
                       Timestamp               = Time,
                       Signature               = Signature ?? new String('0', 96),
                       EventCounter            = 8,
                       MeterStatus             = 8,
                       Value                   = Value,
                       Scaler                  = Scale,
                       Pagination              = Pagination,
                       SecondIndex             = 100
                   };

            String Signed(MennekesMeasurement Reading)
            {

                var process = new MennekesChargingProcess {
                                  MeterId                 = "0901454D4800005BAE2F",
                                  PublicKey               = "",
                                  CustomerIdent           = "874AD0FE",
                                  TimestampCustomerIdent  = "2018-09-04T12:22:10+02:00",
                                  MeasurementStart        = Reading,
                                  MeasurementEnd          = Reading
                              };

                var signer  = new ECDsaSigner();
                signer.Init(true, keyPair.Private);

                var rs      = signer.GenerateSignature(SHA256.HashData(process.BuildSignedData(Reading))[..24]);

                return String.Concat(rs.Select(number => Convert.ToHexString(BigIntegers.AsUnsignedByteArray(24, number))));

            }

            String XML(String Name, MennekesMeasurement Reading)
                => $"<{Name}><Timestamp>{Reading.Timestamp}</Timestamp><Signature>{Signed(Reading)}</Signature><EventCounter>{Reading.EventCounter}</EventCounter>" +
                   $"<MeterStatus>{Reading.MeterStatus}</MeterStatus><Value>{Reading.Value}</Value><Scaler>{Reading.Scaler}</Scaler>" +
                   $"<Pagination>{Reading.Pagination}</Pagination><SecondIndex>{Reading.SecondIndex}</SecondIndex></{Name}>";

            var xml        = "<ChargingProcess><ServerId>0901454D4800005BAE2F</ServerId>" +
                            $"<PublicKey>{Convert.ToHexString(point[1..])}</PublicKey>" +
                             "<CustomerIdent>874AD0FE</CustomerIdent><TimestampCustomerIdent>2018-09-04T12:22:10+02:00</TimestampCustomerIdent>" +
                             XML("MeasurementStart", Reading("2018-09-04T12:22:14+02:00", 519116, -1,       25)) +
                             XML("MeasurementEnd",   Reading("2018-09-04T12:26:45+02:00", 520535, EndScale, 26)) +
                             "</ChargingProcess>";

            var record     = await Import(new FileInfo("signed.xml", Encoding.UTF8.GetBytes(xml), "application/xml"));

            Assert.That(StatusOf(record) == SessionVerificationResult.ValidSignature, Is.EqualTo(Valid), VerificationReport.Format(record));

        }

        #endregion

        #region WritesAValueWithAllItsDigits()

        /// <summary>
        /// A JSON number is read as a double, which cannot hold these readings.
        /// </summary>
        [Test]
        public async Task WritesAValueWithAllItsDigits()
        {

            const String fixture = "ALFEN/signed-negative-scale.alfen";

            var record    = await Import(new FileInfo(fixture, ReadBinaryFixture(fixture)));
            var reread    = await Import(new FileInfo("exported.chargy", Encoding.UTF8.GetBytes(record.ToJSON().ToString(Formatting.None)), "application/json"));

            Assert.Multiple(() => {
                Assert.That(StatusOf(record),                                  Is.EqualTo(SessionVerificationResult.ValidSignature));
                Assert.That(StatusOf(reread),                                  Is.EqualTo(SessionVerificationResult.ValidSignature), VerificationReport.Format(reread));
                Assert.That(ReadingsOf(reread).Select(value => value.Value),   Is.EqualTo(ReadingsOf(record).Select(value => value.Value)));
            });

        }

        #endregion

        #region WritesAnOrdinaryValueAsANumber(Text, Expected)

        [TestCase("12.5396",             JTokenType.Float)]
        [TestCase("268.978",             JTokenType.Float)]
        [TestCase("0",                   JTokenType.Float)]
        [TestCase("9007199254740993",    JTokenType.String)]
        public void WritesAnOrdinaryValueAsANumber(String Text, JTokenType Expected)

            => Assert.That(new MeasurementValue("2026-01-01T00:00:00Z", Decimal.Parse(Text, CultureInfo.InvariantCulture), []).ToJSON()["value"]!.Type,
                           Is.EqualTo(Expected));

        #endregion

    }

}
