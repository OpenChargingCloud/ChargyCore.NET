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
using System.Security.Cryptography;

using Newtonsoft.Json.Linq;

using NUnit.Framework;

using cloud.charging.open.chargy.Audit;
using cloud.charging.open.chargy.Crypto;
using cloud.charging.open.chargy.Formats.OCMF;
using cloud.charging.open.chargy.tests.Formats;

using Report = cloud.charging.open.chargy.Audit.VerificationReport;

#endregion

namespace cloud.charging.open.chargy.tests
{

    /// <summary>
    /// The port of "MeterKeyTrust.tests.ts" of ChargyCore.TS: which meter keys
    /// a report trusts when an authorized caller vouches for them.
    /// </summary>
    [TestFixture]
    public class MeterKeyTrustTests : AChargyTests
    {

        private const String Fixture = "POISession/completed-session-with-evse-proof.chargy";

        private static readonly String         text      = ReadTextFixture(Fixture);
        private static readonly JObject        container = ChargyLib.ParseJSON(text);
        private static readonly JObject        meta      = ChargyLib.ParseJSON(ReadTextFixture("POISession/provenance.json"));
        private static readonly DateTimeOffset at        = Date("generatedAt");
        private static readonly DateTimeOffset start     = Date("begin");
        private static readonly DateTimeOffset end       = Date("end");

        private static DateTimeOffset Date(String Name)
            => ChargyLib.ParseUTC(meta[Name]!.Value<String>()!);

        // Stand-ins for external authorization. The fixture itself is never an anchor.
        private static MeterKeyBinding Binding(DateTimeOffset[]? Times = null, String Operator = "RNO-1")

            => new (EVSEId:             meta["evseId"]!.Value<String>()!,
                    ChargingStationId:  "DE*POI*S1",
                    MeterId:            "DE*POI*M1",
                    MeterSerialNumber:  meta["meterSerial"]!.Value<String>()!,
                    Key:                new AuthorizedMeterKey(
                                            Id:           meta["meterKeyId"]!.Value<String>()!,
                                            IdScheme:     "sha256-spki",
                                            CanonicalId:  meta["meterKeyId"]!.Value<String>()!,
                                            Value:        container["publicKey"]!.Value<String>()!,
                                            Encodings:    [ "SubjectPublicKeyInfo", "DER", "base64" ],
                                            Algorithm:    "ECDSA-secp256r1"
                                        ),
                    Evidence:           new MeterKeyBindingEvidence(
                                            VerifiedAt:                 at,
                                            ValidUntil:                 at.AddSeconds(1),
                                            Association:                MeterKeyAssociation.HistoricalAttestation,
                                            RoamingNetworkId:           meta["networkId"]!.Value<String>()!,
                                            RoamingNetworkOperatorId:   Operator,
                                            CommitId:                   "commit",
                                            Revision:                   1,
                                            TreeRoot:                   "root",
                                            KeyStatementDigest:         "current-statement",
                                            MeasurementTimes:           Times ?? [ start, end ],
                                            HistoricalStatementDigest:  "archived-statement",
                                            AttestationValidUntil:      end
                                        ));

        private static MeterTrustPolicy Policy(params MeterKeyBinding[] Bindings)
            => new (MeterKeyAssociation.HistoricalAttestation, at, Bindings);

        private static String KeyId
            => meta["meterKeyId"]!.Value<String>()!;

        private static async Task<Report> ReportOf(MeterTrustPolicy? Trust, String? Input = null, String Name = Fixture)
            => await Report.Create([ File(Input, Name) ], ValidationRules.Default, trust: Trust);

        private static FileInfo File(String? Input = null, String Name = Fixture)
            => new (Path.GetFileName(Name), Encoding.UTF8.GetBytes(Input ?? text), MIMETypeOf(Name));

        private static JObject Dimensions(Report Report)
            => (JObject) Report.ToJSON()["sessions"]!.Single()["dimensions"]!;

        private static async Task<JObject> Dimensions(MeterTrustPolicy? Trust, String? Input = null, String Name = Fixture)
            => Dimensions(await ReportOf(Trust, Input, Name));

        private static async Task<String?> KeyTrust(MeterTrustPolicy? Trust, String? Input = null, String Name = Fixture)
            => (String?) (await Dimensions(Trust, Input, Name))["keyTrust"];

        private static IEnumerable<String?> DocumentStatus(JObject Dimensions)
            => Dimensions["keyEvidence"]!["documents"]!.Select(document => (String?) document["status"]);

        /// <summary>The record as an application writes it out after it was verified.</summary>
        private static async Task<JObject> Exported(MeterTrustPolicy? Trust = null, String? Input = null)
            => ChargyLib.ParseJSON(((ChargeTransparencyRecord) await Verify([ File(Input) ])).ToJSON().ToString());

        private static JObject Measurement(JObject Record)
            => (JObject) Record["chargingSessions"]![0]!["measurements"]![0]!;

        private static JObject Reading(JObject Record, Int32 Index = 0)
            => (JObject) Measurement(Record)["values"]![Index]!;


        #region Keys an authorized caller vouches for

        [Test]
        public async Task VerifiesTheExactReadingsWithTheKeyOfTheCaller()
        {

            DateTimeOffset[] times = [ start, end ];
            var pending            = ReportOf(Policy(Binding(times)));

            // The policy was taken over before the verification started.
            Array.Clear(times);

            var dimensions = Dimensions(await pending);
            var documents  = (JArray) dimensions["keyEvidence"]!["documents"]!;

            Assert.Multiple(() => {
                Assert.That((String?) dimensions["signature"],                         Is.EqualTo("valid"));
                Assert.That((String?) dimensions["keyTrust"],                          Is.EqualTo("verified"));
                Assert.That((String?) dimensions["keyEvidence"]!["meterSerialNumber"], Is.EqualTo((String?) meta["meterSerial"]));
                Assert.That(documents,                                                 Has.Count.EqualTo(2));
            });

            foreach (var (document, time) in documents.Zip([ start, end ]))
            {
                Assert.That((String?)  document["status"],                                      Is.EqualTo("verified"));
                Assert.That((Boolean?) document["signaturesValid"],                             Is.True);
                Assert.That(document["measurementTimes"]!.Values<Int64>(),                      Is.EqualTo(new[] { time.ToUnixTimeMilliseconds() }));
                Assert.That((String?)  document["sources"]!.Single()["spkiSha256"],             Is.EqualTo(KeyId));
                Assert.That((String?)  document["sources"]!.Single()["historicalStatementDigest"], Is.EqualTo("archived-statement"));
            }

        }

        /// <summary>What a file says about the trust in its keys is never taken over.</summary>
        [Test]
        public async Task ClaimsOfAFileAboutItsKeysAreIgnored()
        {

            var record  = await Exported();
            var claims  = await Dimensions(Policy(Binding()));

            record["chargingSessions"]![0]!["verificationResult"] = new JObject(new JProperty("dimensions", claims));

            var again   = await Dimensions(null, record.ToString(), "ctr.json");
            Assert.That((String?) again["keyTrust"],    Is.EqualTo("not-evaluated"));
            Assert.That(again.ContainsKey("keyEvidence"), Is.False);

            Assert.That(await KeyTrust(Policy()),                                          Is.EqualTo("missing"));
            Assert.That(await KeyTrust(Policy(Binding() with { EVSEId = "foreign" })),     Is.EqualTo("missing"));
            Assert.That(await KeyTrust(Policy(Binding() with { MeterSerialNumber = "x" })), Is.EqualTo("missing"));

        }

        [Test]
        public async Task ACurrentSnapshotIsNoAssignmentAtTheTimeOfTheMeasurement()
        {

            var binding  = Binding();
            var current  = new MeterTrustPolicy(
                               MeterKeyAssociation.CurrentSnapshot,
                               at,
                               [ binding with { Evidence = binding.Evidence with { Association = MeterKeyAssociation.CurrentSnapshot } } ]
                           );

            Assert.That(await KeyTrust(current), Is.EqualTo("current-only"));

            await Assert.ThrowsAsync<ArgumentException>(() => ReportOf(current with { Bindings = [ binding ] }));

        }

        [Test]
        public async Task AQuorumNeedsDifferentOperatorsForEachInstant()
        {

            var first   = Binding();
            var second  = Binding(Operator: "RNO-2");
            var quorum  = Policy(first, second) with { MinimumOperators = 2 };

            Assert.That(await KeyTrust(quorum),                                                       Is.EqualTo("verified"));
            Assert.That(await KeyTrust(quorum with { Bindings = [ first, first ] }),                  Is.EqualTo("ambiguous"));
            Assert.That(await KeyTrust(quorum with { Bindings = [ first ] }),                         Is.EqualTo("insufficient-quorum"));
            Assert.That(DocumentStatus(await Dimensions(quorum with { Bindings = [ first, Binding([ start ], "RNO-2") ] })),
                                                                                                      Is.EqualTo(new[] { "verified", "insufficient-quorum" }));
            Assert.That(DocumentStatus(await Dimensions(Policy(Binding([ start ])))),                 Is.EqualTo(new[] { "verified", "missing" }));
            Assert.That(await KeyTrust(Policy(Binding([ start ]))),                                   Is.EqualTo("missing"));

            await Assert.ThrowsAsync<ArgumentException>(() => ReportOf(quorum with { MinimumOperators = 0 }));

        }

        [Test]
        public async Task StaleEvidenceIsExpired()
        {

            var binding = Binding();

            Assert.That(await KeyTrust(Policy(binding) with { EvaluatedAt = at.AddMilliseconds(  -1) }),  Is.EqualTo("evidence-expired"));
            Assert.That(await KeyTrust(Policy(binding) with { EvaluatedAt = at.AddMilliseconds(1000) }),  Is.EqualTo("verified"));
            Assert.That(await KeyTrust(Policy(binding) with { EvaluatedAt = at.AddMilliseconds(1001) }),  Is.EqualTo("evidence-expired"));
            Assert.That(await KeyTrust(Policy(binding with {
                                                  Evidence = binding.Evidence with { AttestationValidUntil = end.AddMilliseconds(-1) }
                                              })),                                                        Is.EqualTo("evidence-expired"));

        }

        [Test]
        public async Task AnotherOrAnUnsupportedKeyIsNeverReplacedSilently()
        {

            var binding  = Binding();
            var wrong    = Convert.ToBase64String(Convert.FromHexString(OCMFTestSigner.PublicKeyHEX(OCMFTestSigner.NewKeyPair("secp256r1"))));
            var foreign  = Binding(Operator: "RNO-2");
            foreign      = foreign with { Key = foreign.Key with { Value = wrong } };

            Assert.That(await KeyTrust(Policy(binding with { Key = binding.Key with { Algorithm = "unknown" } })),  Is.EqualTo("unsupported"));
            Assert.That(await KeyTrust(Policy(binding, foreign)),                                                   Is.EqualTo("key-conflict"));

            // The signatures of the file are valid all the same.
            var dimensions = await Dimensions(Policy(foreign));
            Assert.That((String?) dimensions["signature"],  Is.EqualTo("valid"));
            Assert.That((String?) dimensions["keyTrust"],   Is.EqualTo("key-conflict"));

        }

        [Test]
        public async Task AChangedDocumentIsAnInvalidSignature()
        {
            Assert.That(text, Does.Contain("1011"));
            Assert.That(await KeyTrust(Policy(Binding()), text.Replace("1011", "1012")), Is.EqualTo("invalid-signature"));
        }

        /// <summary>This port evaluates no revocations. A policy with one is refused, never read without it.</summary>
        [Test]
        public void APolicyWithARevocationIsRefused()
        {

            var policy = Policy(Binding()).Policy();
            Assert.DoesNotThrow(() => MeterTrustPolicy.FromJSON(policy));

            policy["revocations"] = new JArray(new JObject(new JProperty("spkiSha256", KeyId), new JProperty("effectiveAt", end.ToUnixTimeMilliseconds())));
            Assert.Throws<NotSupportedException>(() => MeterTrustPolicy.FromJSON(policy));

        }

        /// <summary>A meter whose key was replaced between its two documents, while the container names only the old one.</summary>
        [Test]
        public async Task AKeyMayRotateBetweenTwoDocuments()
        {

            var pair      = OCMFTestSigner.NewKeyPair("secp256r1");
            var der       = Convert.FromHexString(OCMFTestSigner.PublicKeyHEX(pair));
            var id        = Convert.ToHexStringLower(SHA256.HashData(der));
            var second    = Binding([ end ]);
            var rotated   = second with { Key = second.Key with { Value = Convert.ToBase64String(der), Id = id, CanonicalId = id } };
            var trust     = Policy(Binding([ start ]), rotated);

            var input     = ChargyLib.ParseJSON(text);
            var parts     = input["ocmfEnd"]!.Value<String>()!.Split('|');
            var signature = ChargyLib.ParseJSON(parts[2]);
            signature["SD"]   = OCMFTestSigner.Sign(pair, parts[1]);
            input["ocmfEnd"]  = $"{parts[0]}|{parts[1]}|{signature.ToString(Newtonsoft.Json.Formatting.None)}";

            var conflict  = await Dimensions(trust, input.ToString());
            Assert.That((String?) conflict["keyTrust"],                                                              Is.EqualTo("key-conflict"));
            Assert.That(conflict["keyEvidence"]!["documents"]!.Select(document => (Boolean?) document["signaturesValid"]), Is.EqualTo(new Boolean?[] { true, true }));

            var record    = await Exported(Input: input.ToString());
            var document  = Reading(record, 1)["ocmfDocument"]!;
            document["publicKey"]          = Convert.ToHexStringLower(der);
            document["publicKeyEncoding"]  = "hex";

            var verified  = await Dimensions(trust, record.ToString(), "rotation.json");
            Assert.That((String?) verified["keyTrust"],                                                               Is.EqualTo("verified"));
            Assert.That(verified["keyEvidence"]!["documents"]!.Select(item => (String?) item["sources"]![0]!["spkiSha256"]), Is.EqualTo(new[] { KeyId, id }));

        }

        #endregion

        #region A record that was written out and read again

        private const String Both = "verified,verified", First = "record-conflict,verified", All = "record-conflict,record-conflict";

        /// <summary>
        /// What is shown of a reading has to be what its document says. The expected
        /// answers are those of ChargyCore.TS for the same changes.
        /// </summary>
        [TestCase(null,                            null,                       "verified",          Both)]
        // Fields of a reading.
        [TestCase("value.transaction",             "E",                        "record-conflict",   First)]
        [TestCase("value.transactionType",         "charging",                 "record-conflict",   First)]
        [TestCase("value.status",                  "X",                        "record-conflict",   First)]
        [TestCase("value.errorFlags",              "E",                        "record-conflict",   First)]
        [TestCase("value.pagination",              "T99",                      "record-conflict",   First)]
        [TestCase("value.value",                   "1",                        "record-conflict",   First)]
        [TestCase("value.timeSync",                "relative",                 "record-conflict",   First)]
        [TestCase("value.errorIndex",              5,                          "record-conflict",   First)]
        [TestCase("value.cumulatedLoss",           1,                          "record-conflict",   First)]
        [TestCase("value.transaction",             null,                       "record-conflict",   First)]
        [TestCase("value.transactionType",         null,                       "record-conflict",   First)]
        [TestCase("value.status",                  null,                       "record-conflict",   First)]
        [TestCase("value.errorFlags",              null,                       "record-conflict",   First)]
        [TestCase("value.pagination",              null,                       "record-conflict",   First)]
        [TestCase("value.value",                   null,                       "record-conflict",   First)]
        [TestCase("value.timeSync",                null,                       "record-conflict",   First)]
        [TestCase("value.timestamp",               "2026-11-01T00:11:21.000Z", "identity-conflict", "identity-conflict,verified")]
        [TestCase("value.timestamp",               null,                       "unsupported",       "")]
        [TestCase("value.extra",                   "x",                        "verified",          Both)]
        [TestCase("value.result",                  null,                       "verified",          Both)]
        // Fields of the series.
        [TestCase("measurement.unit",              "Wh",                       "record-conflict",   All)]
        [TestCase("measurement.scale",             3,                          "record-conflict",   All)]
        [TestCase("measurement.obis",              "1-0:2.8.0*255",            "record-conflict",   All)]
        [TestCase("measurement.currentType",       "DC",                       "record-conflict",   All)]
        [TestCase("measurement.unit",              null,                       "record-conflict",   All)]
        [TestCase("measurement.scale",             null,                       "record-conflict",   All)]
        [TestCase("measurement.obis",              null,                       "record-conflict",   All)]
        [TestCase("measurement.currentType",       null,                       "record-conflict",   All)]
        [TestCase("measurement.energyMeterId",     "other",                    "missing",           "missing,missing")]
        [TestCase("measurement.energyMeterId",     null,                       "unsupported",       "")]
        // The original document.
        [TestCase("document.raw",                  "garbage",                  "unsupported",       "unsupported,verified")]
        [TestCase("document.raw",                  null,                       "unsupported",       "")]
        [TestCase("document.publicKey",            "00",                       "unsupported",       "unsupported,verified")]
        // What was found earlier is not looked at.
        [TestCase("document.validationStatus",     "x",                        "verified",          Both)]
        [TestCase("document.payload",              null,                       "verified",          Both)]
        [TestCase("document.hashValue",            "x",                        "verified",          Both)]
        // The session.
        [TestCase("session.EVSEId",                "DE*X",                     "missing",           "missing,missing")]
        public async Task ARecordReadAgainIsComparedWithItsDocuments(String? Path, Object? Value, String Expected, String Documents)
        {

            var record = await Exported();

            if (Path?.Split('.') is [ var owner, var field ])
            {

                var target = owner switch {
                                 "value"        => Reading(record),
                                 "document"     => (JObject) Reading(record)["ocmfDocument"]!,
                                 "measurement"  => Measurement(record),
                                 _              => (JObject) record["chargingSessions"]![0]!
                             };

                // The change has to be one.
                Assert.That(Value is null ? target.ContainsKey(field) : !JToken.DeepEquals(target[field], JToken.FromObject(Value)), Is.True);

                if (Value is null)
                    target.Remove(field);
                else
                    target[field] = JToken.FromObject(Value);

            }

            var dimensions = await Dimensions(Policy(Binding()), record.ToString(), "ctr.json");

            Assert.That((String?) dimensions["keyTrust"],                Is.EqualTo(Expected));
            Assert.That(String.Join(",", DocumentStatus(dimensions)),    Is.EqualTo(Documents));

        }

        [Test]
        public async Task TheReadingsReadAgainHaveToBeThoseOfTheirDocuments()
        {

            async Task<(String?, String)> Trust(Action<JArray> Change)
            {
                var record      = await Exported();
                Change((JArray) Measurement(record)["values"]!);
                var dimensions  = await Dimensions(Policy(Binding()), record.ToString(), "ctr.json");
                return ((String?) dimensions["keyTrust"], String.Join(",", DocumentStatus(dimensions)));
            }

            Assert.That(await Trust(values => values.Insert(1, values[0].DeepClone())),                                                  Is.EqualTo(("record-conflict", First)),  "A reading shown twice");
            Assert.That(await Trust(values => values[0]["ocmfDocument"]!["raw"] = values[1]["ocmfDocument"]!["raw"]!.DeepClone()),       Is.EqualTo(("record-conflict", "record-conflict")),  "The document of another reading");
            Assert.That(await Trust(values => values.ReplaceAll(values.Reverse().ToArray())),                                            Is.EqualTo(("verified", Both)),          "The order of the documents is no claim of the meter");
            Assert.That(await Trust(values => values.RemoveAt(1)),                                                                       Is.EqualTo(("verified", "verified")),    "A single document");

        }

        /// <summary>
        /// The same for a session an application hands to the verifier itself: an
        /// intact document does not vouch for a reading that shows something else.
        /// </summary>
        [TestCase("transaction")]
        [TestCase("transactionType")]
        [TestCase("timeSync")]
        [TestCase("pagination")]
        [TestCase("errorIndex")]
        [TestCase("errorFlags")]
        [TestCase("cumulatedLoss")]
        [TestCase("status")]
        [TestCase("value")]
        [TestCase("currentType")]
        [TestCase("")]
        public async Task ASessionWithAChangedReadingIsARecordConflict(String Field)
        {

            var session      = ((ChargeTransparencyRecord) await Verify([ File() ])).ChargingSessions.Single();
            var measurement  = session.Measurements.Single();
            var first        = true;

            MeasurementValue Changed(OCMFMeasurementValue value)
            {

                var change = first;
                first = false;
                Boolean Is(String Name) => change && Field == Name;

                return new OCMFMeasurementValue(
                           value.Timestamp,
                           Is("value")           ? value.Value + 1                : value.Value,
                           value.Document,
                           Is("timeSync")        ? "R"                            : value.TimeSync,
                           Is("transaction")     ? "E"                            : value.Transaction,
                           Is("transactionType") ? OCMFTransactionType.Fiscal     : value.TransactionType,
                           Is("pagination")      ? 99                             : value.Pagination,
                           Is("errorIndex")      ? 5                              : value.ErrorIndex,
                           Is("errorFlags")      ? "E"                            : value.ErrorFlags,
                           Is("cumulatedLoss")   ? 1                              : value.CumulatedLoss,
                           Is("status")          ? "X"                            : value.StatusMeter
                       );

            }

            var copy = new ChargingSession(
                           session.Id,
                           EVSEId:         session.EVSEId,
                           EnergyMeterId:  session.EnergyMeterId,
                           Measurements:   [ new Measurement(measurement.EnergyMeterId, measurement.Name, measurement.OBIS, measurement.Scale,
                                                             [ .. measurement.Values.Cast<OCMFMeasurementValue>().Select(Changed) ],
                                                             Unit:         measurement.Unit,
                                                             CurrentType:  Field == "currentType" ? "DC" : measurement.CurrentType) ]
                       );

            Assert.That(MeterKeyVerification.VerifyOCMFSessionWithMeterKey(copy, Binding(), () => at).Status,
                        Is.EqualTo(Field.Length == 0 ? MeterKeyVerificationStatus.Verified : MeterKeyVerificationStatus.RecordConflict));

        }

        #endregion

        #region The evidence within a report

        /// <summary>The report of ChargyCore.TS for the same record and policy, long after the statement about the key expired.</summary>
        [Test]
        public async Task TheArchivedHandoffIsReproduced()
        {

            var trust      = MeterTrustPolicy.FromJSON(ChargyLib.ParseJSON(ReadTextFixture("VerificationReport/historical.key-policy.json")));
            var reference  = Report.Read(ReadBinaryFixture("VerificationReport/historical.report.json"));
            var files      = new[] { new FileInfo("historical-session.chargy", ReadBinaryFixture("POISession/historical-session.chargy")) };
            var live       = await Report.Create(files, ValidationRules.Default, trust: trust);
            var source     = Dimensions(live)["keyEvidence"]!["documents"]![0]!["sources"]![0]!;

            Assert.That(live.EquivalentTo(reference),                 Is.True);
            Assert.That((String?) Dimensions(live)["keyTrust"],       Is.EqualTo("verified"));
            Assert.That((Int64)   source["attestationValidUntil"]!,   Is.LessThan   (trust.EvaluatedAt.ToUnixTimeMilliseconds()));
            Assert.That((Int64)   source["validUntil"]!,              Is.GreaterThan(trust.EvaluatedAt.ToUnixTimeMilliseconds()));
            Assert.That((String?) source["spkiSha256"],               Is.EqualTo(KeyId));
            Assert.That((String?) Dimensions(await Report.Create(files, ValidationRules.Default))["keyTrust"], Is.EqualTo("not-evaluated"));

        }

        [Test]
        public async Task AReportIsReproducedOnlyWithTheSamePolicy()
        {

            var trust   = Policy(Binding([ start ]), Binding([ end ]));
            var report  = await ReportOf(trust);

            Assert.That((String?) report.ToJSON()["@context"],          Does.EndWith("/v2"));
            Assert.That(Encoding.UTF8.GetString(report.Serialize()),    Does.Not.Contain(container["publicKey"]!.Value<String>()!));

            using var key = ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP384);
            var signed    = EvidenceCose.SignReport(report, key);
            Assert.That(EvidenceCose.VerifyReport(report, signed, EvidenceCose.PublicKey(key)),     Is.True);
            Assert.That(EvidenceCose.VerifyReport(await ReportOf(Policy(Binding())), signed, EvidenceCose.PublicKey(key)), Is.False);

            var read    = Report.Read(report.Serialize());
            Assert.That(read.Sha256, Is.EqualTo(report.Sha256));

            Assert.That(await read.Reproduce([ File() ], ValidationRules.Default, trust: trust),    Is.True);
            Assert.That(await read.Reproduce([ File() ], ValidationRules.Default),                  Is.False);
            Assert.That(await read.Reproduce([ File() ], ValidationRules.Default,
                                             trust: trust with { Bindings = [ .. trust.Bindings!, Binding([ start ], "unused") with { EVSEId = "other" } ] }),
                                                                                                    Is.False);

        }

        [TestCase("\"keyTrust\":\"verified\"",                     "\"keyTrust\":\"missing\"")]
        [TestCase("\"minimumOperators\":1",                        "\"minimumOperators\":2")]
        [TestCase("\"signaturesValid\":true",                      "\"signaturesValid\":false")]
        [TestCase("\"meterSerialNumber\":\"CHARGY-POI-METER-001\"", "\"meterSerialNumber\":\"other\"")]
        [TestCase("\"documentSha256\":\"",                         "\"documentSha256\":\"00000000")]
        [TestCase("\"association\":\"historical-attestation\"",    "\"association\":\"current-snapshot\"")]
        public async Task AnAlteredClaimWithinAReportIsRefused(String Old, String New)
        {

            var json   = Encoding.UTF8.GetString((await ReportOf(Policy(Binding()))).Serialize());
            var index  = json.IndexOf(Old, StringComparison.Ordinal);
            Assert.That(index, Is.GreaterThan(0));

            // A digest keeps its length, so that only its value is wrong.
            var rest   = index + Old.Length + (New.StartsWith(Old, StringComparison.Ordinal) ? New.Length - Old.Length : 0);

            Assert.That(Report.Read(Encoding.UTF8.GetBytes(json)).Sha256, Is.Not.Empty);
            Assert.That(() => Report.Read(Encoding.UTF8.GetBytes(json[..index] + New + json[rest..])), Throws.InstanceOf<Exception>());

        }

        /// <summary>A policy with a mistake is refused, and not read in some way.</summary>
        [Test]
        public async Task AMistakeInThePolicyIsRefused()
        {

            var binding = Binding();
            Assert.That(await KeyTrust(Policy(binding)), Is.EqualTo("verified"));

            foreach (var (name, policy) in new (String, MeterTrustPolicy)[] {
                         ("no operators",        Policy(binding) with { MinimumOperators = 0 }),
                         ("before 1970",         Policy(binding) with { EvaluatedAt = DateTimeOffset.UnixEpoch.AddMilliseconds(-1) }),
                         ("other association",   Policy(binding) with { Association = MeterKeyAssociation.CurrentSnapshot }),
                         ("no source",           Policy(binding) with { Bindings = null }),
                         ("no reading times",    Policy(binding with { Evidence = binding.Evidence with { MeasurementTimes = [] } })),
                         ("operator with space", Policy(binding with { Evidence = binding.Evidence with { RoamingNetworkOperatorId = " RNO-1" } })),
                         ("empty EVSE",          Policy(binding with { EVSEId = "" })) })
                Assert.That(await Assert.CatchAsync(() => ReportOf(policy)), Is.InstanceOf<ArgumentException>(), name);

        }

        [Test]
        public async Task ASessionWithoutOCMFReadingsIsUnsupported()
        {
            Assert.That(await KeyTrust(Policy(Binding()),
                                       """{"@context":"https://open.charging.cloud/contexts/CTR+json","@id":"test","chargingSessions":[{"@id":"s"}]}""",
                                       "ctr.json"),
                        Is.EqualTo("unsupported"));
        }

        #endregion

    }

}
