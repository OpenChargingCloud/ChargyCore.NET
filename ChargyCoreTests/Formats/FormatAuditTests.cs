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

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.Formats.EMH;
using cloud.charging.open.chargy.Formats.GDF;
using cloud.charging.open.chargy.Formats.OCPI;
using cloud.charging.open.chargy.Formats.XMLContainer;
using cloud.charging.open.chargy.IO;

#endregion

namespace cloud.charging.open.chargy.tests.Formats
{

    /// <summary>
    /// The format hardening of ChargyCore.TS d83e637 (tests/FormatAudit.tests.ts):
    /// the EDL XML profile, every entry of an OCPI envelope, the "ocpi-2.1"
    /// validation and the fixed-width GDF fields.
    /// </summary>
    [TestFixture]
    public class FormatAuditTests : AChargyTests
    {

        #region Data

        private const String OCPI21 = "https://open.charging.cloud/contexts/ocpi-2.1";

        private static readonly I18NDictionary i18n = I18NDictionary.Default();

        private static String EDL
            => ReadTextFixture("format-audit/edl.xml").Trim();

        private static JObject GDFVector
            => ChargyLib.ParseJSON(ReadTextFixture("format-audit/gdf.json"));

        private static JObject PTB
            => ChargyLib.ParseJSON(ReadTextFixture("POISession/completed-session-with-evse-proof.chargy"));

        private static JArray Alfen
            => [.. Regex.Split(ReadTextFixture("ALFEN/signed-negative-scale.alfen").Trim(), "\r?\n").
                         Select(payload => new JObject(new JProperty("format", "ALFEN"), new JProperty("payload", payload))) ];

        private static JObject BSM
            => ChargyLib.ParseJSON(ReadTextFixture("chargeIT/bsm/bsm-ws36a-good.json"));

        #endregion


        #region EDL XML

        #region EDLXMLPreservesTheExactSignedBytesAndVerifiesBothReadings()

        [Test]
        public async Task EDLXMLPreservesTheExactSignedBytesAndVerifiesBothReadings()
        {

            var record   = await Imported("edl.xml", EDL);
            var session  = record.ChargingSessions[0];
            var values   = session.Measurements[0].Values;

            Assert.That(session.VerificationResult?.Status, Is.EqualTo(SessionVerificationResult.ValidSignature));
            Assert.That(values, Has.Count.EqualTo(2));

            var blocks = EDL.Split("<signedMeterValue>").Skip(1).ToArray();

            for (var index = 0; index < blocks.Length; index++)
            {

                var bytes = Base64Field(blocks[index], "encodedMeterValue");

                Assert.Multiple(() => {
                    Assert.That(values[index].Value,
                                Is.EqualTo((Decimal) BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(31))));
                    Assert.That(values[index].Result?.Status, Is.EqualTo(VerificationResult.ValidSignature));
                    Assert.That((values[index].Result as EMHCryptoResult)?.SHA256Value,
                                Is.EqualTo(Convert.ToHexStringLower(SHA256.HashData(bytes))[..48]));
                });

            }

        }

        #endregion

        #region EDLXMLRejectsStructuralAmbiguityAndInvalidBinaryEncodings()

        [Test]
        public void EDLXMLRejectsStructuralAmbiguityAndInvalidBinaryEncodings()
        {

            var xml  = EDL;
            var bad  = new List<String> {
                           "<other/>",
                           "<signedMeterValues/>",
                           ReplaceFirst(xml, "<signedMeterValues>", "<signedMeterValues>extra"),
                           ReplaceFirst(xml, "<publicKey ", "<publicKey xmlns=\"urn:other\" "),
                           ReplaceFirst(xml, "EDL", "OTHER"),
                           ReplaceFirst(xml, "ECDSA192SHA256", "RSA"),
                           ReplaceFirst(xml, "base64", "unknown"),
                           ReplaceFirst(xml, "base64", "hex"),
                           ReplaceFirst(xml, "wicw", "!icw"),
                           ReplaceFirst(xml, "<publicKey", "<publicKey/><publicKey"),
                           new Regex("<encodedMeterValue[^<]+</encodedMeterValue>").Replace(xml, "", 1),
                           ReplaceFirst(xml, "<signatureMethod>", "<signatureMethod><x/></signatureMethod><signatureMethod>"),
                           ReplaceFirst(xml, "wicw", "AAAAwicw"),
                           Alter(xml, "publicKey",            3),
                           Alter(xml, "meterValueSignature", 49)
                       };

            foreach (var offset in new[] { 0, 23, 29, 30, 41, 169, 319 })
                bad.Add(Alter(xml, "encodedMeterValue", offset));

            foreach (var input in bad)
                Assert.That(ReadEDL(input), Is.InstanceOf<SessionCryptoResult>().
                                            With.Property(nameof(SessionCryptoResult.Status)).EqualTo(SessionVerificationResult.InvalidSessionFormat),
                            input);

            var hex = Regex.Replace(xml, "encoding=\"base64\">([^<]+)",
                                    match => "encoding=\"hex\">" + Convert.ToHexStringLower(Convert.FromBase64String(match.Groups[1].Value)));

            Assert.That(ReadEDL(hex), Is.InstanceOf<ChargeTransparencyRecord>());

        }

        #endregion

        #region EDLXMLDetectsModifiedReadingsAndSignatures()

        [Test]
        public async Task EDLXMLDetectsModifiedReadingsAndSignatures()
        {
            foreach (var bad in new[] { Alter(EDL, "meterValueSignature", 0), Alter(EDL, "encodedMeterValue", 31) })
                Assert.That((await Imported("edl.xml", bad)).ChargingSessions[0].VerificationResult?.Status,
                            Is.EqualTo(SessionVerificationResult.InvalidSignature));
        }

        #endregion

        #region EDLAuthorizationMustBeTheCompleteBinaryField()

        /// <summary>
        /// The EDL-XML context signs its authorization as the binary 128 byte
        /// field; anything shorter is refused rather than padded.
        /// </summary>
        [Test]
        public async Task EDLAuthorizationMustBeTheCompleteBinaryField()
        {

            var record  = await Imported("edl.xml", EDL);
            var json    = record.ToJSON();
            var session = (JObject) json["chargingSessions"]![0]!;

            Assert.That(session["@context"]?.Value<String>(), Is.EqualTo(EMHCrypt01.EDLXMLSessionContext));

            session["authorizationStart"]!["@id"] = "ab12";

            var reread = await Imported("edl.json", json.ToString());
            var value  = reread.ChargingSessions[0].Measurements[0].Values[0];

            Assert.Multiple(() => {
                Assert.That(reread.ChargingSessions[0].VerificationResult?.Status, Is.Not.EqualTo(SessionVerificationResult.ValidSignature));
                Assert.That(value.Result?.Status, Is.EqualTo(VerificationResult.InvalidMeasurement));
            });

        }

        #endregion

        #endregion

        #region OCPI

        #region OCPIVerifiesEveryOCMFEntryAndDetectsChangesInTheLastOne()

        [Test]
        public async Task OCPIVerifiesEveryOCMFEntryAndDetectsChangesInTheLastOne()
        {

            var ptb      = PTB;
            var begin    = ptb["ocmfBegin"]!.Value<String>()!;
            var end      = ptb["ocmfEnd"]!.  Value<String>()!;

            foreach (var (last, status) in new[] { (end,                           VerificationResult.ValidSignature),
                                                   (end.Replace("1011,", "1012,"), VerificationResult.InvalidSignature) })
            {

                var values = (await Imported("ocpi.json", Signed(ptb, begin, last).ToString())).
                                 ChargingSessions[0].Measurements[0].Values;

                Assert.That(values,               Has.Count.EqualTo(2));
                Assert.That(values[0].Result?.Status, Is.EqualTo(VerificationResult.ValidSignature));
                Assert.That(values[1].Result?.Status, Is.EqualTo(status));

            }

        }

        #endregion

        #region OCPIRejectsMalformedMixedAndSilentlyTruncatedEnvelopes()

        [Test]
        public void OCPIRejectsMalformedMixedAndSilentlyTruncatedEnvelopes()
        {

            var ptb       = PTB;
            var begin     = ptb["ocmfBegin"]!.Value<String>()!;
            var end       = ptb["ocmfEnd"]!.  Value<String>()!;
            var envelope  = Envelope();

            JObject With(JObject Source, String Name, JToken Value)
            {
                var copy = (JObject) Source.DeepClone();
                copy[Name] = Value;
                return copy;
            }

            // One envelope is one session of one user.
            static String OtherUser(String Document)
            {
                var id = Regex.Match(Document, "\"ID\":\"[^\"]*\"").Value;
                Assert.That(id, Is.Not.Empty);
                return Document.Replace(id, "\"ID\":\"SOMEBODY-ELSE\"");
            }

            var bad = new[] {
                          new JObject(),
                          new JObject(new JProperty("@context", "unknown")),
                          Signed(ptb),
                          Signed(ptb, ""),
                          Signed(ptb, begin, "garbage"),
                          Signed(ptb, begin, end.Replace("METER-001", "METER-002")),
                          Signed(ptb, begin, OtherUser(end)),
                          Signed(ptb, begin + " tail"),
                          Signed(ptb, begin.Replace("Demo meter", "Demo|meter"),
                                      end.Replace("Demo meter", "Demo").Replace("CHARGY-POI-METER-001", "meter|CHARGY-POI-METER-001")),
                          With(Signed(ptb, begin), "public_key",       " "),
                          With(Signed(ptb, begin), "signed_values",    new JArray(JValue.CreateNull())),
                          With(Signed(ptb, begin), "encoding_method",  "other"),
                          new JObject(new JProperty("@context", OCPI21)),
                          With(envelope, "signedMeterValues",  new JArray(JValue.CreateNull(), JValue.CreateNull())),
                          With(envelope, "signedMeterValues",  JArray.Parse("[{\"format\":\"ALFEN\"},{\"format\":\"OTHER\"}]")),
                          With(envelope, "chargingCostsInfo",  JObject.Parse("{\"total\":0,\"currency\":\"EUR\",\"energy\":\"bad\"}")),
                          With(envelope, "meterInfo",          "bad"),
                          With(envelope, "chargingStationInfo", JObject.Parse("{\"type\":5}"))
                      };

            foreach (var input in bad)
                Assert.That(Parse(input), Is.InstanceOf<SessionCryptoResult>().
                                          With.Property(nameof(SessionCryptoResult.Status)).EqualTo(SessionVerificationResult.InvalidSessionFormat),
                            input.ToString());

        }

        #endregion

        #region OCPIRoutesDeclaredAlfenAndBSMProfilesThroughThePublicImporter()

        [Test]
        public async Task OCPIRoutesDeclaredAlfenAndBSMProfilesThroughThePublicImporter()
        {
            foreach (var signedMeterValues in new[] { Alfen, (JArray) BSM["signedMeterValues"]! })
            {

                var envelope = Envelope();
                envelope["signedMeterValues"] = signedMeterValues;

                Assert.That((await Imported("ocpi.json", envelope.ToString())).ChargingSessions[0].VerificationResult?.Status,
                            Is.EqualTo(SessionVerificationResult.ValidSignature));

            }
        }

        #endregion

        #region OCPIValidatesNestedStationAddressMeterAndCostFieldsBeforeDispatch()

        [Test]
        public void OCPIValidatesNestedStationAddressMeterAndCostFieldsBeforeDispatch()
        {

            static JObject InvalidFields(String Names)
                => new (Names.Split(' ').Select(name => new JProperty(name, false)));

            JObject BadCost()
                => JObject.Parse("{\"cost\":false,\"unit\":5}");

            var envelope = Envelope();
            envelope["@id"]                  = 42;
            envelope["chargePointInfo"]      = new JObject(
                                                   new JProperty("evseId",     5),
                                                   new JProperty("placeInfo",  new JObject(
                                                       new JProperty("geoLocation", JObject.Parse("{\"lat\":null,\"lon\":null}")),
                                                       new JProperty("address",     InvalidFields("street zipCode town country"))
                                                   ))
                                               );
            envelope["chargingStationInfo"]  = InvalidFields("manufacturer type serialNumber controllerSoftwareVersion compliance complianceURL conformity conformityURL conformityCertificateId calibration calibrationURL calibrationCertificateId");
            envelope["meterInfo"]            = InvalidFields("meterId manufacturer manufacturerURL model modelURL hardwareVersion firmwareVersion publicKey publicKeyFormat publicKeyEncoding signatureFormat signatureEncoding");
            envelope["connectorInfo"]        = JObject.Parse("{\"type\":1,\"losses\":2}");
            envelope["chargingCostsInfo"]    = new JObject(
                                                   new JProperty("total",        JValue.CreateNull()),
                                                   new JProperty("currency",     JValue.CreateNull()),
                                                   new JProperty("reservation",  BadCost()),
                                                   new JProperty("energy",       BadCost()),
                                                   new JProperty("time",         BadCost()),
                                                   new JProperty("idle",         BadCost()),
                                                   new JProperty("flat",         BadCost())
                                               );

            var bad = (SessionCryptoResult) Parse(envelope);

            Assert.Multiple(() => {
                Assert.That(bad.Status,        Is.EqualTo(SessionVerificationResult.InvalidSessionFormat));
                Assert.That(bad.Errors.Count,  Is.GreaterThan(40));
                Assert.That(bad.Certainty,     Is.GreaterThanOrEqualTo(0));
            });

            foreach (var chargePointInfo in new[] { new JObject(), JObject.Parse("{\"placeInfo\":{}}") })
            {
                var copy = Envelope();
                copy["chargePointInfo"] = chargePointInfo;
                Assert.That(((SessionCryptoResult) Parse(copy)).Status, Is.EqualTo(SessionVerificationResult.InvalidSessionFormat));
            }

        }

        #endregion

        #region OCPIValidatesOptionalCostComponentsAndPreservesTheAbsenceOfAnOperator()

        [Test]
        public async Task OCPIValidatesOptionalCostComponentsAndPreservesTheAbsenceOfAnOperator()
        {

            JObject Item()
                => JObject.Parse("{\"cost\":0,\"unit\":\"Wh\"}");

            var valid = Envelope();
            valid["signedMeterValues"]  = BSM["signedMeterValues"]!.DeepClone();
            valid["meterInfo"]          = new JObject();
            valid["connectorInfo"]      = new JObject();
            valid["chargingCostsInfo"]  = new JObject(
                                              new JProperty("total",        0),
                                              new JProperty("currency",     "EUR"),
                                              new JProperty("reservation",  Item()),
                                              new JProperty("energy",       Item()),
                                              new JProperty("time",         Item()),
                                              new JProperty("idle",         Item()),
                                              new JProperty("flat",         Item())
                                          );

            var record = await Imported("ocpi.json", valid.ToString());

            Assert.Multiple(() => {
                Assert.That(record.ChargingStationOperators[0].Id,       Is.EqualTo(""));
                Assert.That(record.ChargingStationOperators[0].Contact,  Is.Null);
                Assert.That(record.ChargingSessions[0].VerificationResult?.Status, Is.EqualTo(SessionVerificationResult.ValidSignature));
            });

            var cheap = (JObject) valid.DeepClone();
            cheap["chargingCostsInfo"] = JObject.Parse("{\"total\":1,\"currency\":\"EUR\"}");

            Assert.That(Parse(cheap), Is.InstanceOf<ChargeTransparencyRecord>());

            var unknown = (JObject) valid.DeepClone();
            unknown["signedMeterValues"] = new JArray(Alfen.Select(row => { var copy = (JObject) row.DeepClone(); copy["format"] = "ALFEN-unknown"; return copy; }));

            Assert.That(((SessionCryptoResult) Parse(unknown)).Status, Is.EqualTo(SessionVerificationResult.InvalidSessionFormat));

        }

        #endregion

        #endregion

        #region GDF

        #region GDFReconstructsTheIndependentVectorWithoutRounding()

        [Test]
        public void GDFReconstructsTheIndependentVectorWithoutRounding()
        {

            var vector  = GDFVector;
            var key     = Convert.FromHexString(vector["publicKey"]!.Value<String>()!);

            using var ecdsa = ECDsa.Create(new ECParameters {
                                  Curve  = System.Security.Cryptography.ECCurve.NamedCurves.nistP256,
                                  Q      = new ECPoint { X = key[1..33], Y = key[33..] }
                              });

            foreach (var reading in vector["readings"]!)
            {

                var bytes = new Byte[320];
                Encoding.ASCII.GetBytes("METER12345").CopyTo(bytes, 0);
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(10), (UInt32) DateTimeOffset.Parse(reading["timestamp"]!.Value<String>()!).ToUnixTimeSeconds());
                Convert.FromHexString("0100010800ff1eff").CopyTo(bytes, 23);
                BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(31), UInt64.Parse(reading["value"]!.Value<String>()!));
                Convert.FromHexString("ab12").CopyTo(bytes, 41);
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(169), 1700000000);

                Assert.That(Convert.ToHexStringLower(SHA256.HashData(bytes)), Is.EqualTo(reading["sha256"]!.Value<String>()));
                Assert.That(ecdsa.VerifyData(bytes,
                                             Convert.FromHexString(reading["r"]!.Value<String>()! + reading["s"]!.Value<String>()!),
                                             HashAlgorithmName.SHA256),
                            Is.True);

            }

            var (method, session) = GDF();

            Assert.That(method.VerifyChargingSession(session).Status, Is.EqualTo(SessionVerificationResult.ValidSignature));

            var (tamperedMethod, tampered) = GDF(ValueDelta: 1);

            Assert.Multiple(() => {
                Assert.That(tamperedMethod.VerifyChargingSession(tampered).Status,    Is.EqualTo(SessionVerificationResult.InvalidSignature));
                Assert.That(tampered.Measurements[0].Values[0].Result?.Status,        Is.EqualTo(VerificationResult.InvalidSignature));
            });

        }

        #endregion

        #region GDFRejectsLossyFieldsAndMalformedSignatures()

        [Test]
        public void GDFRejectsLossyFieldsAndMalformedSignatures()
        {

            foreach (var (method, session) in new[] { GDF(Scale: 255), GDF(UnitEncoded: 286), GDF(OBIS: "0100010800ff00"), GDF(EnergyMeterId: "METER12345X"),
                                                      GDF(FirstValue: Decimal.Parse("18446744073709551616")) })
            {
                Assert.That(method.VerifyChargingSession(session).Status,      Is.EqualTo(SessionVerificationResult.InvalidSignature));
                Assert.That(session.Measurements[0].Values[0].Result?.Status,  Is.EqualTo(VerificationResult.InvalidMeasurement));
            }

            foreach (var signatures in new Signature[][] { [], [ new Signature("bad") ], [ new SignatureRS("", "") ], [ new SignatureRS("zz", "00") ] })
            {
                var (method, session) = GDF(FirstSignatures: signatures);
                Assert.That(method.VerifyChargingSession(session).Status, Is.EqualTo(SessionVerificationResult.InvalidSignature));
            }

        }

        #endregion

        #region GDFRefusesWhatContradictsTheSignedBytes(Change)

        [TestCase("the unit")]
        [TestCase("a phenomenon")]
        [TestCase("a dropped scale")]
        [TestCase("a time 2^32 s later")]
        [TestCase("an authorization 2^32 s later")]
        [TestCase("another meter of the session")]
        public void GDFRefusesWhatContradictsTheSignedBytes(String Change)
        {

            var (method, session)  = GDF();
            var json               = session.ToJSON();
            var measurement        = (JObject) json["measurements"]![0]!;

            measurement["unit"]    = "Wh";

            ChargingSession Reread()
            {
                Assert.That(ChargingSession.TryParse(json, out var reread), Is.True);
                return reread!;
            }

            Assert.That(method.VerifyChargingSession(Reread()).Status, Is.EqualTo(SessionVerificationResult.ValidSignature));

            static void Later(JToken Target)
                => Target["timestamp"] = ChargyLib.ParseUTC(Target["timestamp"]!.Value<String>()!).AddSeconds(4294967296).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");

            switch (Change)
            {
                case "the unit":                       measurement["unit"]           = "kWh";                                                        break;
                case "a phenomenon":                   measurement["phenomena"]      = new JArray(new JObject(new JProperty("unit", "kWh"),
                                                                                                              new JProperty("scale", 3)));          break;
                case "a dropped scale":                measurement["alreadyScaled"]  = true;                                                         break;
                case "a time 2^32 s later":            Later(measurement["values"]![0]!);                                                            break;
                case "an authorization 2^32 s later":  Later(json["authorizationStart"]!);                                                           break;
                case "another meter of the session":   json["meterId"]               = "METER12346";                                                 break;
            }

            var changed = Reread();

            Assert.Multiple(() => {
                Assert.That(method.VerifyChargingSession(changed).Status,      Is.EqualTo(SessionVerificationResult.InvalidSignature));
                Assert.That(changed.Measurements[0].Values[0].Result?.Status,  Is.Not.EqualTo(VerificationResult.ValidSignature));
            });

        }

        #endregion

        #region GDFReportsMissingKeysAndIncompleteSessionsSeparately()

        [Test]
        public void GDFReportsMissingKeysAndIncompleteSessionsSeparately()
        {

            foreach (var (key, status) in new (String?, VerificationResult)[] {
                                              (null,                                     VerificationResult.EnergyMeterNotFound),
                                              ("",                                       VerificationResult.PublicKeyNotFound),
                                              ("bad",                                    VerificationResult.InvalidPublicKey),
                                              ("04" + String.Concat(Enumerable.Repeat("00", 64)), VerificationResult.InvalidPublicKey)
                                          })
            {
                var (method, session) = GDF(PublicKey: key);
                method.VerifyChargingSession(session);
                Assert.That(session.Measurements[0].Values[0].Result?.Status, Is.EqualTo(status), key);
            }

            var (single, oneReading) = GDF(Readings: 1);

            Assert.That(single.VerifyChargingSession(oneReading).Status, Is.EqualTo(SessionVerificationResult.AtLeastTwoMeasurementsRequired));

        }

        #endregion

        #region GDFValidatesTheAuthorizationWidth()

        [Test]
        public void GDFValidatesTheAuthorizationWidth()
        {

            foreach (var authorization in new[] { "zz", "f", String.Concat(Enumerable.Repeat("00", 129)) })
            {
                var (method, session) = GDF(Authorization: authorization);
                Assert.That(method.VerifyChargingSession(session).Status,      Is.EqualTo(SessionVerificationResult.InvalidSignature));
                Assert.That(session.Measurements[0].Values[0].Result?.Status,  Is.EqualTo(VerificationResult.InvalidMeasurement));
            }

            var (noAuthorization, withoutStart) = GDF(Authorization: null, UnitEncoded: null);

            Assert.That(noAuthorization.VerifyChargingSession(withoutStart).Status,  Is.EqualTo(SessionVerificationResult.InvalidSignature));
            Assert.That(withoutStart.Measurements[0].Values[0].Result?.Status,       Is.EqualTo(VerificationResult.InvalidMeasurement));

        }

        #endregion

        #endregion


        #region Evidence packages

        #region AnEvidencePackageIsNeverImportedAsAPlainArchive()

        /// <summary>
        /// A verification evidence package has its own, authenticated entry point.
        /// Its archived records must not be imported as if the ZIP were a plain
        /// archive (ChargyCore.TS 2940f13).
        /// </summary>
        [Test]
        public async Task AnEvidencePackageIsNeverImportedAsAPlainArchive()
        {

            var alfen = ReadBinaryFixture("ALFEN/signed-negative-scale.alfen");

            static Byte[] Zip(params (String Path, Byte[] Data)[] Entries)
            {
                using var stream = new MemoryStream();
                using (var archive = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
                    foreach (var (path, data) in Entries)
                    {
                        using var entry = archive.CreateEntry(path).Open();
                        entry.Write(data);
                    }
                return stream.ToArray();
            }

            var plain = Zip(("inputs/0001.alfen", alfen), ("readme.txt", "x"u8.ToArray()));

            Assert.That(await Verify([ new FileInfo("plain.zip", plain, "application/zip") ]),
                        Is.InstanceOf<ChargeTransparencyRecord>());

            foreach (var (name, data) in new[] {
                         ("alfen.vep",   plain),
                         ("alfen.vepl",  plain),
                         ("marked.zip",  Zip(("inputs/0001.alfen", alfen), ("evidence.vep",   [ 0 ]), ("timestamps/0001.cose",        [ 0 ]))),
                         ("marked.zip",  Zip(("inputs/0001.alfen", alfen), ("manifest.mcbor", [ 0 ]), ("reports/verification.mcbor",  [ 0 ])))
                     })
            {
                Assert.That(await Verify([ new FileInfo(name, data, "application/zip") ]),
                            Is.Not.InstanceOf<ChargeTransparencyRecord>(), name);
            }

        }

        #endregion

        #endregion


        #region (private, static) Helpers

        private static async Task<ChargeTransparencyRecord> Imported(String FileName, String Content)
        {

            var result = await Verify([ new FileInfo(FileName, Encoding.UTF8.GetBytes(Content), MIMETypeOf(FileName)) ]);

            return result as ChargeTransparencyRecord
                       ?? throw new AssertionException(VerificationReport.Format(result));

        }

        private static Object ReadEDL(String XML)
        {
            try
            {
                return new XMLContainerFormat(i18n).TryParseXML(XDocument.Parse(XML, LoadOptions.PreserveWhitespace));
            }
            catch (System.Xml.XmlException)
            {
                return new SessionCryptoResult(SessionVerificationResult.InvalidSessionFormat);
            }
        }

        private static Object Parse(JObject JSON)
            => ChargeTransparencyFormats.All(i18n).OCPI!.TryParseJSON(JSON);

        private static JObject Signed(JObject PTB, params String[] Documents)
            => new (
                   new JProperty("encoding_method",  "OCMF"),
                   new JProperty("public_key",       PTB["publicKey"]!.Value<String>()),
                   new JProperty("signed_values",    new JArray(Documents.Select(document => new JObject(new JProperty("signed_data", document)))))
               );

        private static JObject Envelope()
        {
            var placeInfo = (JObject) BSM["placeInfo"]!;
            return new JObject(
                       new JProperty("@context",             OCPI21),
                       new JProperty("@id",                  "test"),
                       new JProperty("chargingStationInfo",  new JObject()),
                       new JProperty("chargePointInfo",      new JObject(
                           new JProperty("evseId",     placeInfo["evseId"]),
                           new JProperty("placeInfo",  placeInfo.DeepClone())
                       )),
                       new JProperty("signedMeterValues",    Alfen)
                   );
        }

        private static Byte[] Base64Field(String Block, String Tag)
            => Convert.FromBase64String(Block.Split("<" + Tag + " encoding=\"base64\">")[1].Split('<')[0]);

        private static String ReplaceFirst(String Text, String Old, String New)
        {
            var index = Text.IndexOf(Old, StringComparison.Ordinal);
            return index < 0 ? Text : Text[..index] + New + Text[(index + Old.Length)..];
        }

        /// <summary>
        /// Flip the lowest bit of one byte of a binary field of the first reading.
        /// </summary>
        private static String Alter(String XML, String Tag, Int32 Offset)
        {
            var lastReading = XML.LastIndexOf("<signedMeterValue>", StringComparison.Ordinal);
            return Regex.Replace(XML, "<(publicKey|encodedMeterValue|meterValueSignature) encoding=\"base64\">([^<]+)<", match => {
                       if (match.Groups[1].Value != Tag || match.Index > lastReading)
                           return match.Value;
                       var bytes = Convert.FromBase64String(match.Groups[2].Value);
                       bytes[Offset] ^= 1;
                       return match.Value.Replace(match.Groups[2].Value, Convert.ToBase64String(bytes));
                   });
        }

        /// <summary>
        /// The GDF session of the independent test vector, optionally modified.
        /// </summary>
        private static (GDFCrypt01, ChargingSession) GDF(String?       PublicKey        = "vector",
                                                         String        EnergyMeterId    = "METER12345",
                                                         String        OBIS             = "0100010800ff",
                                                         UInt16?       UnitEncoded      = 30,
                                                         Int32         Scale            = -1,
                                                         String?       Authorization    = "ab12",
                                                         Decimal       ValueDelta       = 0,
                                                         Decimal?      FirstValue       = null,
                                                         Signature[]?  FirstSignatures  = null,
                                                         Int32         Readings         = 2)
        {

            var vector  = GDFVector;
            var key     = PublicKey == "vector" ? vector["publicKey"]!.Value<String>() : PublicKey;

            var method  = new GDFCrypt01(i18n, id => key is null
                                                         ? null
                                                         : new EnergyMeter(
                                                               id,
                                                               PublicKeys: key == ""
                                                                               ? []
                                                                               : [ new PublicKey(key, new OIDInfo("secp256r1"), Format: "SEC1") ]
                                                           ));

            var measurement = new Measurement(EnergyMeterId, "ENERGY_TOTAL", OBIS, Scale, UnitEncoded: UnitEncoded);

            var session = new ChargingSession("test", Context: [ GDFCrypt01.SessionContext ]);

            if (Authorization is not null)
                session.AuthorizationStart = new Authorization(Authorization, Timestamp: "2023-11-14T22:13:20+00:00");

            session.AddMeasurement(measurement);

            var index = 0;
            foreach (var reading in vector["readings"]!.Take(Readings))
            {
                var value = Decimal.Parse(reading["value"]!.Value<String>()!) + ValueDelta;
                measurement.AddValue(new MeasurementValue(
                                         reading["timestamp"]!.Value<String>()!,
                                         index == 0 && FirstValue.HasValue ? FirstValue.Value : value,
                                         index == 0 && FirstSignatures is not null
                                             ? FirstSignatures
                                             : [ new SignatureRS(reading["r"]!.Value<String>()!, reading["s"]!.Value<String>()!) ]
                                     ));
                index++;
            }

            return (method, session);

        }

        #endregion

    }

}
