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
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

using Newtonsoft.Json.Linq;

using NUnit.Framework;

using org.GraphDefined.Vanaheimr.Illias;

using cloud.charging.open.chargy.Audit;
using cloud.charging.open.chargy.EV;

using Report = cloud.charging.open.chargy.Audit.VerificationReport;

#endregion

namespace cloud.charging.open.chargy.tests
{

    /// <summary>
    /// Statements that hold for every input, checked with many generated ones. The
    /// random numbers have a fixed seed, so that a failure can be repeated.
    ///
    /// Ported from upstream's Invariants.tests.ts. INV-005 and INV-008 are part of
    /// the meter key tests, INV-011 to INV-014 of the COSE, ASN.1 and DCC tests.
    /// </summary>
    [TestFixture]
    public class InvariantTests : AChargyTests
    {

        #region (private) Receipts of EV meters

        private static readonly String[] keyIds = [ "explicit", "base64", "hex" ];

        /// <summary>
        /// A record with one signed reading. The signature is made by .NET itself, not
        /// by Chargy. All issuers use the same names for their vehicle and its meter.
        /// </summary>
        internal static JObject Signed(String Id, ECDsa Key, Int32 WattHours, String KeyId = "explicit", Boolean Invalid = false)
        {

            var record     = ChargyLib.ParseJSON(ReadTextFixture("CTR-EV/signed-reading.json"));
            var session    = (JObject) record["chargingSessions"]![0]!;
            var key        = (JObject) record["electricVehicles"]![0]!["publicKeys"]![0]!;
            var reading    = (JObject) session["evMeasurements"]![0]!["values"]![0]!;
            var signature  = (JObject) reading["signatures"]![0]!;
            var point      = Key.ExportParameters(false).Q;
            Byte[] bytes   = [ 4, .. point.X!, .. point.Y! ];

            record["@id"]  = Id;
            session["@id"] = Id;
            key["value"]   = Convert.ToHexStringLower(bytes);

            if (KeyId != "explicit")
            {
                record["keyIdGeneration"]  = new JArray("raw", "SHA-256", KeyId);
                key.Remove("@id");
                signature["keyId"]         = KeyId == "hex"
                                                 ? Convert.ToHexStringLower(SHA256.HashData(bytes))
                                                 : Convert.ToBase64String  (SHA256.HashData(bytes));
            }

            reading["value"]    = $"{WattHours} Wh";
            signature["value"]  = Convert.ToBase64String(
                                      Key.SignData(Encoding.UTF8.GetBytes($"{{\"timestamp\":\"{(String?) reading["timestamp"]}\",\"value\":\"{WattHours} Wh\"}}"),
                                                   HashAlgorithmName.SHA256,
                                                   DSASignatureFormat.Rfc3279DerSequence)
                                  );

            if (Invalid)
                reading["value"] = $"{WattHours + 1} Wh";

            return record;

        }

        internal static ECDsa NewKey()
            => ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);

        internal static FileInfo[] Files(params JObject[] Records)
            => [.. Records.Select(record => new FileInfo($"{(String?) record["@id"]}.json", Encoding.UTF8.GetBytes(record.ToString(Newtonsoft.Json.Formatting.None)), "application/json"))];

        /// <summary>
        /// The complete verdict on the reading of every session.
        /// </summary>
        internal static async Task<Dictionary<String, JObject>> Verdicts(params JObject[] Records)
        {

            var result = await Verify(Files(Records));
            Assert.That(result, Is.InstanceOf<ChargeTransparencyRecord>(), VerificationReport.Format(result));

            var sessions = ((ChargeTransparencyRecord) result).ChargingSessions;
            Assert.That(sessions, Has.Count.EqualTo(Records.Length));

            return sessions.ToDictionary(session => session.Id,
                                         session => session.EVVerificationResult!.EVMeasurementResults.Single().ValueResults.Single().SignatureVerification.ToJSON());

        }

        internal static String? StatusOf(JObject Verdict)
            => (String?) Verdict["status"];

        #endregion


        #region INV-001: a signature is valid for the signed value and for no other

        [Test]
        public async Task ASignatureIsValidForTheSignedValueOnly()
        {

            var random = new Random(1);

            for (var i = 0; i < 30; i++)
            {
                using var key = NewKey();
                var value     = random.Next(100_000_000);
                var keyId     = keyIds[random.Next(3)];
                Assert.That(StatusOf((await Verdicts(Signed("a", key, value, keyId)))      ["a"]), Is.EqualTo("allValid"),  $"{i}: {value} {keyId}");
                Assert.That(StatusOf((await Verdicts(Signed("a", key, value, keyId, true)))["a"]), Is.EqualTo("noneValid"), $"{i}: {value} {keyId}");
            }

        }

        #endregion

        #region INV-002: a record cannot claim that its key is trusted

        [TestCase("verified")]
        [TestCase("current-only")]
        [TestCase("revoked")]
        public async Task ARecordCannotClaimItsKeyTrust(String Claim)
        {

            var record = ChargyLib.ParseJSON(ReadTextFixture("POISession/completed-session-with-evse-proof.chargy"));
            record["keyTrust"]            = Claim;
            record["verificationResult"]  = new JObject { ["dimensions"] = new JObject { ["keyTrust"] = Claim } };
            record["keyEvidence"]         = new JObject { ["status"] = Claim, ["revision"] = 7 };
            record["meterKeyTrust"]       = ChargyLib.ParseJSON(ReadTextFixture("VerificationReport/historical.key-policy.json"));

            var dimensions = (await Report.Create(Files(record), ValidationRules.Default)).ToJSON()["sessions"]!.Single()["dimensions"]!;

            Assert.Multiple(() => {
                Assert.That((String?) dimensions["signature"],  Is.EqualTo("valid"));
                Assert.That((String?) dimensions["keyTrust"],   Is.EqualTo("not-evaluated"));
                Assert.That(dimensions["keyEvidence"],          Is.Null);
            });

        }

        #endregion

        #region INV-003: neither the order of the files nor a neighbour changes a verdict

        [Test]
        public async Task NeitherTheOrderNorANeighbourChangesAVerdict()
        {

            var random = new Random(3);

            foreach (var a in keyIds)
                foreach (var b in keyIds)
                    foreach (var tampered in new[] { false, true })
                    {

                        using var key1  = NewKey();
                        using var key2  = NewKey();
                        var value       = random.Next(100_000_000);
                        var left        = Signed("a", key1, value, a);
                        var right       = Signed("b", key2, value, b, tampered);
                        var first       = (await Verdicts(left)) ["a"];
                        var second      = (await Verdicts(right))["b"];

                        Assert.That(StatusOf(first),   Is.EqualTo("allValid"));
                        Assert.That(StatusOf(second),  Is.EqualTo(tampered ? "noneValid" : "allValid"));

                        foreach (var pair in new[] { new[] { left, right }, [ right, left ] })
                        {
                            var both = await Verdicts(pair);
                            Assert.That(both["a"].ToString(),  Is.EqualTo(first. ToString()),  $"{a} {b}");
                            Assert.That(both["b"].ToString(),  Is.EqualTo(second.ToString()),  $"{a} {b}");
                        }

                    }

        }

        #endregion

        #region INV-004: a record without its key does not find it in another one

        [TestCase("explicit")]
        [TestCase("base64")]
        [TestCase("hex")]
        public async Task AMissingKeyIsNotTakenFromANeighbour(String KeyId)
        {

            using var key = NewKey();

            var missing = Signed("a", key, 1000, KeyId);
            missing["electricVehicles"] = new JArray();
            var donor   = Signed("b", key, 1000, KeyId);
            var alone   = (await Verdicts(missing))["a"];

            foreach (var pair in new[] { new[] { donor, missing }, [ missing, donor ] })
            {
                var both = await Verdicts(pair);
                Assert.That(StatusOf(both["b"]),                                       Is.EqualTo("allValid"));
                Assert.That((String?) both["a"]["signatures"]![0]!["status"],          Is.EqualTo("unknownPublicKey"));
                Assert.That(both["a"].ToString(),                                      Is.EqualTo(alone.ToString()));
            }

        }

        #endregion

        #region INV-006: energies are exact, whatever their unit, scale and size

        private static readonly (String Unit, Int64 Factor, Int32 Power)[] factors = [
            ("Wh", 3600, 0), ("WATT_HOUR", 3600, 0), ("kWh", 3600000, 0), ("MWh", 3600000000, 0), ("mWh", 36, -1),
            ("J",  1,    0), ("kJ",        1000, 0), ("MJ",  1000000, 0), ("mJ",  1,          -3)
        ];

        /// <summary>
        /// The expected number comes from integers, and only its exponent is added as
        /// text, so that no arithmetic of Chargy is part of the expectation.
        /// </summary>
        [Test]
        public void EnergiesAreExact()
        {

            var random = new Random(6);

            for (var i = 0; i < 500; i++)
            {

                var (unit, factor, power)  = factors[random.Next(factors.Length)];
                var start                  = new BigInteger(random.NextInt64()) * random.NextInt64() * random.NextInt64() * random.Next(1000);
                var delta                  = random.Next(-1_000_000, 1_000_001);
                var scale                  = random.Next(-18, 19);
                var scaled                 = random.Next(2) == 1;

                var register = new JObject {
                    ["energyMeterId"]  = "test",
                    ["name"]           = "ENERGY_TOTAL",
                    ["obis"]           = "1-0:1.8.0",
                    ["unit"]           = unit,
                    ["unitEncoded"]    = unit.EndsWith('J') ? 25 : 30,
                    ["scale"]          = scale,
                    ["alreadyScaled"]  = scaled,
                    ["values"]         = new JArray(new JObject { ["timestamp"] = "2026-01-01T00:00:00Z", ["value"] = start.ToString(CultureInfo.InvariantCulture) },
                                                    new JObject { ["timestamp"] = "2026-01-01T00:00:01Z", ["value"] = (start + delta).ToString(CultureInfo.InvariantCulture) })
                };
                var before    = register.ToString();
                var exponent  = power + (scaled ? 0 : scale);

                Assert.That(EnergyQuantities.StationDeltaEnergy(new JObject(), register).Joules?.ToFixed(),
                            Is.EqualTo(Shifted(new BigInteger(delta) * factor, exponent)),
                            $"{i}: {before}");
                Assert.That(register.ToString(), Is.EqualTo(before));

            }

        }

        /// <summary>
        /// Number · 10^Exponent in the usual notation.
        /// </summary>
        private static String Shifted(BigInteger Number, Int32 Exponent)
        {

            if (Number.IsZero)
                return "0";

            var digits = BigInteger.Abs(Number).ToString(CultureInfo.InvariantCulture);
            var sign   = Number.Sign < 0 ? "-" : "";

            if (Exponent >= 0)
                return sign + digits + new String('0', Exponent);

            digits = digits.PadLeft(1 - Exponent, '0');

            var fraction = digits[^-Exponent..].TrimEnd('0');

            return sign + digits[..^-Exponent] + (fraction.Length > 0 ? "." + fraction : "");

        }

        #endregion

        #region INV-007: a balance is decided without rounding, in either order of its terms

        [Test]
        public void ABalanceIsDecidedExactly()
        {

            var random    = new Random(7);
            var decisions = new HashSet<String>();

            for (var i = 0; i < 1000; i++)
            {

                var delta      = random.Next(-500, 501);
                var u          = random.Next(1, 101);
                var v          = random.Next(1, 101);
                var halves     = random.Next(-2, 3);
                var tolerance  = random.Next(1, 601);

                // The correlation is halves / 2, so that everything stays an integer.
                var variance   = u * u + v * v - halves * u * v;
                var margin     = tolerance - Math.Abs(delta);
                var decision   = margin >= 0 && margin * margin >= 4 * variance ? "conforming"    :
                                 margin <  0 && margin * margin >  4 * variance ? "nonConforming" : "indeterminate";

                decisions.Add(decision);

                BalanceTerm[] terms = [ new ("a", "-", "1000 J", $"{u} J"), new ("b", "+", $"{1000 + delta} J", $"{v} J") ];

                foreach (var order in new[] { terms, [ terms[1], terms[0] ] })
                {

                    var budget = MeasurementUncertainty.CalculateEnergyBalance(
                                     order,
                                     new BalancePolicy($"{tolerance} J", "2", "unknown",
                                                       [ new Correlation("a", "b", (halves / 2m).ToString(CultureInfo.InvariantCulture)) ])
                                 );

                    Assert.That(budget.Decision,                Is.EqualTo(decision),                                        $"{i}: {delta} {u} {v} {halves} {tolerance}");
                    Assert.That(budget.VarianceJoulesSquared,   Is.EqualTo(variance.ToString(CultureInfo.InvariantCulture)), $"{i}");

                }

            }

            Assert.That(decisions, Has.Count.EqualTo(3), "every decision has to occur");

        }

        #endregion

        #region INV-009: a report survives every encoding and is bound to every byte of its input

        [TestCase(false)]
        [TestCase(true)]
        public async Task AReportSurvivesEveryEncodingAndIsBoundToItsInput(Boolean Invalid)
        {

            using var signer = ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP384);

            foreach (var keyId in keyIds)
            {

                using var key  = NewKey();
                var files      = Files(Signed("source", key, 12345, keyId, Invalid));
                var report     = await Report.Create(files, ValidationRules.Default);

                Assert.That(report.ToJSON()["sessions"]!.Count(),                                                           Is.EqualTo(1));
                Assert.That(Report.Read     (report.Serialize()).Serialize(),                                               Is.EqualTo(report.Serialize()));
                Assert.That(Report.FromMcbor(report.ToMcbor()).  Serialize(),                                               Is.EqualTo(report.Serialize()));
                Assert.That(EvidenceCose.VerifyReport(report, EvidenceCose.SignReport(report, signer), EvidenceCose.PublicKey(signer)), Is.True);
                Assert.That(await report.Reproduce(files, ValidationRules.Default),                                         Is.True);
                Assert.That(await report.Reproduce([ new FileInfo(files[0].Name, (Byte[]) [.. files[0].Data.Span, 10], files[0].Type) ], ValidationRules.Default), Is.False);

            }

        }

        #endregion

        #region INV-010: an escaped name is the same name

        [Test]
        public void AnEscapedNameIsTheSameName()
        {

            const String letters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ_0123456789";
            var random = new Random(10);

            for (var i = 0; i < 300; i++)
            {

                var name     = letters[random.Next(53)] + String.Concat(Enumerable.Range(0, random.Next(21)).Select(_ => letters[random.Next(letters.Length)]));
                var escaped  = $"\\u{(Int32) name[0]:x4}{name[1..]}";
                var depth    = random.Next(7);
                String Wrap(String Body) => $"{{\"x\":{new String('[', depth)}{{{Body}}}{new String(']', depth)}}}";

                var valid    = ChargyLib.ParseJSONWithoutDuplicateKeys(Wrap($"\"{escaped}\":1"));

                Assert.That(valid.DescendantsAndSelf().OfType<JProperty>().Last().Name, Is.EqualTo(name));
                Assert.Catch(() => ChargyLib.ParseJSONWithoutDuplicateKeys(Wrap($"\"{name}\":0,\"{escaped}\":1")));

            }

        }

        #endregion

    }

}
