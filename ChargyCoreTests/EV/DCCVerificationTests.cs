using System.Text;
using System.Text.RegularExpressions;

using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.Crypto;
using cloud.charging.open.chargy.EV;
using cloud.charging.open.chargy.Formats;
using cloud.charging.open.chargy.IO;

using org.GraphDefined.Vanaheimr.DCC;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

using MeasurementUncertainty = cloud.charging.open.chargy.EV.MeasurementUncertainty;

#pragma warning disable SYSLIB5006 // The post-quantum algorithms of .NET are still marked as experimental.

namespace cloud.charging.open.chargy.tests.EV;

/// <summary>
/// The scenarios of tests/DCCVerification.tests.ts of ChargyCore.TS 0.27.0, on
/// the same signed certificates.
/// </summary>
[TestFixture]
public partial class DCCVerificationTests : AChargyTests
{

    #region Helpers

    internal const String Overbilling = "dc-overbilling-60kwh", HPC = "hpc-connector-degradation", V2G = "v2g-asymmetric-bias";
    internal const String StationMeter = "DE-PTB-DC-2026-8801", InletMeter = "EV-INLET-REF-4401", HPCMeter = "DE-HPC-METER-9902";

    internal static readonly BalancePolicy Policy = new("1.2 kWh", "2", "independent");

    internal static String         Text   (String path) => ReadTextFixture("DCC/"+path);
    internal static JObject        JSON   (String path) => ChargyLib.ParseJSONWithoutDuplicateKeys(Text(path));
    internal static DCCTrustPolicy Trust  (String scenario) => DCCTrustPolicy.Parse(JSON(scenario+"/dcc-trust-policy.json"));
    internal static FileInfo       File   (String path) => new(path.Split('/')[^1], ReadBinaryFixture("DCC/"+path), path.EndsWith(".json") ? "application/json" : "application/xml");
    internal static FileInfo       File   (String name, JObject json) => new(name, Encoding.UTF8.GetBytes(json.ToString(Newtonsoft.Json.Formatting.None)), "application/json");
    internal static DCCDocument    Station => new(ReadBinaryFixture("DCC/"+Overbilling+"/station-meter-dcc.xml"));
    internal static DCCDocument    Inlet   => new(ReadBinaryFixture("DCC/"+Overbilling+"/ev-inlet-meter-dcc.xml"));

    internal static FileInfo[] OverbillingFiles => [ File(Overbilling+"/session.json"), File(Overbilling+"/station-meter-dcc.xml"), File(Overbilling+"/ev-inlet-meter-dcc.xml") ];
    internal static FileInfo[] HPCFiles         => [ File(HPC+"/session.json"), File(HPC+"/hpc-station-cable-dcc.xml") ];
    internal static FileInfo[] V2GFiles         => [ File(V2G+"/session.json"), File(V2G+"/v2g-station-meter-dcc.xml") ];

    internal static IReadOnlyList<DocumentPublicKey> Pins(String scenario) => DocumentSignatures.CollectDocumentPublicKeys(JSON(scenario+"/session.json"));

    private static Task<Object> Import(IEnumerable<FileInfo> files, DCCTrustPolicy? trust = null, BalancePolicy? balance = null, IReadOnlyList<DocumentPublicKey>? pins = null)
        => new ContentFormatDetector(I18NDictionary.Default(), ChargeTransparencyFormats.All(I18NDictionary.Default()),
                                     ValidationRules: new ValidationRules(EnergyBalance: balance), EVPublicKeys: pins, DCCTrust: trust).DetectAndConvertContentFormat(files);

    private static async Task<ChargingSession> ImportSession(IEnumerable<FileInfo> files, DCCTrustPolicy? trust = null, BalancePolicy? balance = null,
                                                             IReadOnlyList<DocumentPublicKey>? pins = null)
    {
        var result = await Import(files, trust, balance, pins);
        Assert.That(result, Is.InstanceOf<ChargeTransparencyRecord>());
        var record = (ChargeTransparencyRecord) result;
        Assert.That(record.InvalidDataSets, Is.Empty);
        return record.ChargingSessions.Single();
    }

    private static Boolean Has(IEnumerable<EVFinding> findings, String code) => findings.Any(finding => finding.Code == code);
    private static EVFindingSeverity Severity(DCCMeterVerification meter, String code) => meter.Findings.First(finding => finding.Code == code).Severity;
    private static (Int64, Int64) Between(String begin, String end) => (DateTimeOffset.Parse(begin).ToUnixTimeMilliseconds(), DateTimeOffset.Parse(end).ToUnixTimeMilliseconds());
    private static JObject Meter(String id, String? name = null, String? value = null)
        => name is null ? new() { ["@id"] = id } : new() { ["@id"] = id, [name] = new JObject { [name == "firmware" ? "version" : "name"] = value } };

    internal static DCCTrustedKey Pin(String algorithm, Byte[] spki) => new(algorithm, Convert.ToHexStringLower(spki));
    internal static DCCTrustPolicy Only(DCCEdDsaKey key, DCCSignaturePolicy? policy = null) => new([ Pin("ed25519", key.ExportSubjectPublicKeyInfo()) ], SignaturePolicy: policy);

    [GeneratedRegex("<Signature xmlns=\"http://www\\.w3\\.org/2000/09/xmldsig#\">.*</Signature>", RegexOptions.Singleline)]
    private static partial Regex SignatureElement();
    internal static String Unsigned(DCCDocument document) => SignatureElement().Replace(Encoding.UTF8.GetString(document.Data), "");
    internal static DigitalCalibrationCertificate UnsignedCertificate(DCCDocument document) => DigitalCalibrationCertificate.Parse(Unsigned(document));

    #endregion

    #region Scenarios

    [Test]
    public async Task Overbilling_IsProvenByTheUncertaintiesOfTwoCertificates()
    {

        // Generic accuracy classes leave 2.4 kWh too much undecided.
        var generic = MeasurementUncertainty.CalculateEnergyBalance([ new("station.delta", "+", "60 kWh", "2 %", "2"), new("vehicle.delta", "-", "57.6 kWh", "1 %", "2") ], Policy);
        Assert.That((generic.Decision, generic.Reason), Is.EqualTo(("indeterminate", "UNCERTAINTY_OVERLAPS_TOLERANCE")));

        var session = await ImportSession(OverbillingFiles, Trust(Overbilling), Policy, Pins(Overbilling));
        Assert.That(session.VerificationResult?.Status, Is.EqualTo(SessionVerificationResult.ValidSignature));

        var dcc     = session.EVVerificationResult!.DCCVerification!;
        var station = dcc.StationMeters[StationMeter];
        var inlet   = dcc.EVMeters     [InletMeter];
        var balance = session.EVVerificationResult.ReconciliationResult!.Charge!.DCCBalance!;

        Assert.Multiple(() => {
            Assert.That(station.Status,                                Is.EqualTo("verified"));
            Assert.That(station.Trusted && station.IsHybridProtected && station.IsQuantumResistant);
            Assert.That(station.SignatureAlgorithms,                   Is.EqualTo(new[] { "mldsa44-ecdsa-p256-sha256" }));
            Assert.That(station.ChargeCalibration?.RelativePercent,    Is.EqualTo("0.18 %"));
            // 2028 is a leap year: 730 days end one day before two years do.
            Assert.That(station.ValidUntilDate,                        Is.EqualTo("2028-06-14"));
            Assert.That(inlet.Trusted);
            Assert.That(inlet.ChargeCalibration?.RelativePercent,      Is.EqualTo("0.25 %"));
            Assert.That(balance.Budget.CombinedStandardUncertainty,    Is.EqualTo("324000 J"));
            Assert.That(balance.Budget.ExpandedUncertainty,            Is.EqualTo("648000 J"));
            Assert.That(balance.Budget.Decision,                       Is.EqualTo("nonConforming"));
            Assert.That(balance.Budget.Reason,                         Is.EqualTo("OUTSIDE_TOLERANCE"));
            Assert.That(Has(session.EVVerificationResult.Findings, "DCC_BALANCE_NON_CONFORMING"));
        });

        #region The summary for user interfaces

        var evSummary = EVMeasurementVerification.BuildEVSessionDetailSummary(session.EVVerificationResult);
        var summary   = evSummary.DCC!;
        Assert.Multiple(() => {
            Assert.That((String?) summary["status"],                              Is.EqualTo("warning"));
            Assert.That((Int32) summary["totalMetersCount"]!,                     Is.EqualTo(2));
            Assert.That((Int32) summary["verifiedMetersCount"]!,                  Is.EqualTo(2));
            Assert.That((Int32) summary["quantumResistantMetersCount"]!,          Is.EqualTo(1));
            Assert.That((Int32) summary["hybridProtectedMetersCount"]!,           Is.EqualTo(1));
            Assert.That((String?) summary["meters"]![0]!["role"],                 Is.EqualTo("station"));
            Assert.That((String?) summary["meters"]![0]!["chargeRelativeUncertainty"], Is.EqualTo("0.18 %"));
            Assert.That((String?) summary["meters"]![1]!["meterId"],              Is.EqualTo(InletMeter));
            Assert.That((String?) summary["chargeBalance"]!["residual"],          Is.EqualTo("8640000 J"));
            Assert.That((String?) summary["chargeBalance"]!["residualKWh"],       Is.EqualTo("2.4 kWh"));
            Assert.That((String?) summary["chargeBalance"]!["combinedStandardUncertaintyKWh"], Is.EqualTo("0.09 kWh"));
            Assert.That((String?) summary["chargeBalance"]!["expandedUncertaintyKWh"],         Is.EqualTo("0.18 kWh"));
            Assert.That(evSummary.FindingCodes,                                   Does.Contain("DCC_BALANCE_NON_CONFORMING"));
            Assert.That(evSummary.ToJSON()["dcc"],                                Is.Not.Null);
        });

        #endregion

    }

    [Test]
    public async Task WornConnector_IsFoundByItsResistance()
    {

        var session = await ImportSession(HPCFiles, Trust(HPC), pins: Pins(HPC));
        var dcc     = session.EVVerificationResult!.DCCVerification!;
        var check   = dcc.ConnectorCheck!;

        Assert.Multiple(() => {
            Assert.That(session.VerificationResult?.Status,                      Is.EqualTo(SessionVerificationResult.ValidSignature));
            Assert.That(dcc.StationMeters[HPCMeter].Status,                      Is.EqualTo("verified"));
            Assert.That(dcc.StationMeters[HPCMeter].CableResistance?.DisplayText, Is.EqualTo("(1.1 ±0.05) mΩ, k=2"));
            Assert.That(check, Is.EqualTo(new DCCConnectorCheck("degraded", "(1.1 ±0.05) mΩ, k=2", "6.5 mΩ", "0.0054", "864 W", "0.432 kWh")));
            Assert.That(Has(session.EVVerificationResult.Findings, "DCC_CONNECTOR_RESISTANCE_EXCEEDED"));
        });

        var healthy = DCCVerification.Verify(new(HPCFiles[1].Data.ToArray()), Trust(HPC), new() { MeterId = HPCMeter, Telemetry = new() {
            LoopResistance = ExactDecimal.Parse("0.00113"), LoopResistanceUncertainty = ExactDecimal.Parse("0.00001"), Currents = [ 400 ]
        } });
        Assert.That((healthy.Status, healthy.ConnectorCheck?.Status), Is.EqualTo(("verified", "withinCalibratedBounds")));

    }

    [Test]
    public async Task AsymmetricBias_IsQuantifiedForBothDirections()
    {

        var session = await ImportSession(V2GFiles, Trust(V2G), new("0.5 kWh", "2", "independent"), Pins(V2G));
        var dcc     = session.EVVerificationResult!.DCCVerification!;
        var station = dcc.StationMeters["DE-V2G-METER-7703"];

        Assert.Multiple(() => {
            Assert.That(station.Status,                                          Is.EqualTo("verified"));
            Assert.That(station.ChargeCalibration?.SystematicBiasPercent,        Is.EqualTo("1.4 %"));
            Assert.That(station.DischargeCalibration?.SystematicBiasPercent,     Is.EqualTo("-1.4 %"));
            Assert.That(station.V2GRoundTripBiasPercent,                         Is.EqualTo("2.8 %"));
            Assert.That(Has(station.Findings, "DCC_V2G_ASYMMETRIC_BIAS"));
            Assert.That(dcc.ChargeBalance?.Budget.Decision,                      Is.EqualTo("nonConforming"));
            Assert.That(dcc.ChargeBalance?.EstimatedStationSystematicBiasKWh,    Is.EqualTo("0.7 kWh"));
            Assert.That(dcc.ChargeBalance?.BiasCorrectedResidualKWh,             Is.EqualTo("0 kWh"));
            Assert.That(dcc.DischargeBalance?.Budget.Decision,                   Is.EqualTo("nonConforming"));
            Assert.That(dcc.DischargeBalance?.EstimatedStationSystematicBiasKWh, Is.EqualTo("-0.7 kWh"));
            Assert.That(dcc.DischargeBalance?.BiasCorrectedResidualKWh,          Is.EqualTo("0 kWh"));
        });

    }

    /// <summary>
    /// ChargyCore.TS combined these with tens of thousands of digits and took minutes. This port rounds every
    /// variance and root to the 50 digits of the profile, so the certificate costs no more than any other.
    /// </summary>
    /// <param name="deprecated">D-SI 2.3.0 still allows the elements of earlier versions. Certificates that use them are
    /// not better than others: their uncertainties count as well.</param>
    [TestCase(false)]
    [TestCase(true)]
    public async Task AbsoluteUncertaintiesOfReferenceAndMeasuredValues_AreCombinedWithinABoundedPrecision(Boolean deprecated)
    {

        String Uncertainty(String value)
            => deprecated
                   ? $"<si:expandedUncXMLList><si:uncertaintyXMLList>{value}</si:uncertaintyXMLList><si:coverageFactorXMLList>2</si:coverageFactorXMLList>" +
                      "<si:coverageProbabilityXMLList>0.95</si:coverageProbabilityXMLList></si:expandedUncXMLList>"
                   : $"<si:measurementUncertaintyUnivariateXMLList><si:expandedMUXMLList><si:valueExpandedMUXMLList>{value}</si:valueExpandedMUXMLList>" +
                "<si:coverageFactorXMLList>2</si:coverageFactorXMLList><si:coverageProbabilityXMLList>0.95</si:coverageProbabilityXMLList>" +
                "</si:expandedMUXMLList></si:measurementUncertaintyUnivariateXMLList>";

        var pairs       = 0;
        var certificate = Regex.Replace(Text(V2G+"/v2g-station-meter-dcc.xml"),
                                        "(<dcc:quantity refType=\"basic_(reference|measured)Value\">.*?</si:unitXMLList>)",
                                        match => { pairs++; return match.Value + Uncertainty(match.Groups[2].Value == "reference" ? "0.02" : "0.03"); });

        var watch       = System.Diagnostics.Stopwatch.StartNew();
        var session     = await ImportSession([ File(V2G+"/session.json"), new FileInfo("v2g-station-meter-dcc.xml", Encoding.UTF8.GetBytes(certificate), "application/xml") ]);
        watch.Stop();

        TestContext.Out.WriteLine($"{pairs} quantities: {watch.ElapsedMilliseconds} ms");

        // sqrt(0.02^2 + 0.03^2) kWh at the load point of 10 kWh
        var station     = session.EVVerificationResult!.DCCVerification!.StationMeters["DE-V2G-METER-7703"];

        Assert.Multiple(() => {
            Assert.That(pairs,                                                Is.EqualTo(4));
            Assert.That(watch.Elapsed,                                        Is.LessThan(TimeSpan.FromSeconds(10)));
            Assert.That(station.ChargeCalibration?.   RelativePercent,        Is.EqualTo("0.360555 %"));
            Assert.That(station.ChargeCalibration?.   SystematicBiasPercent,  Is.EqualTo("1.4 %"));
            Assert.That(station.DischargeCalibration?.RelativePercent,        Is.EqualTo("0.360555 %"));
            Assert.That(station.DischargeCalibration?.SystematicBiasPercent,  Is.EqualTo("-1.4 %"));
        });

    }

    /// <summary>
    /// The same for a single value. ChargyCore.TS skipped these elements up to DCC.TS 0.5.0,
    /// so a certificate that uses them seemed to state no uncertainty.
    /// </summary>
    [Test]
    public void ADeprecatedUncertaintyOfASingleValue_Counts()
    {

        var replaced    = 0;
        var certificate = Regex.Replace(Text(HPC+"/hpc-station-cable-dcc.xml"),
                                        @"<si:measurementUncertaintyUnivariate><si:expandedMU><si:valueExpandedMU>0\.05<.*?</si:measurementUncertaintyUnivariate>",
                                        _ => {
                                            replaced++;
                                            return "<si:expandedUnc><si:uncertainty>0.05</si:uncertainty><si:coverageFactor>2</si:coverageFactor>" +
                                                   "<si:coverageProbability>0.95</si:coverageProbability></si:expandedUnc>";
                                        });

        var cable       = DCCVerification.Verify(new(Encoding.UTF8.GetBytes(certificate)), Trust(HPC), new() { MeterId = HPCMeter });

        Assert.Multiple(() => {
            Assert.That(replaced,                          Is.EqualTo(1));
            Assert.That(cable.CableResistance?.DisplayText,  Is.EqualTo("(1.1 ±0.05) mΩ, k=2"));
        });

    }

    /// <summary>
    /// A laboratory may state a reading as "-0.000". DCC.NET no longer converts such a reading, nor the list, interval
    /// or hybrid quantity it is in, and the certificate would seem to state a smaller uncertainty, no bias or a narrower range.
    /// </summary>
    [TestCase("0.000")]
    [TestCase("-0.000")]
    public void ANegativeZero_IsReadLikeAZero(String zero)
    {

        const String uncertainty = "<si:measurementUncertaintyUnivariateXMLList><si:expandedMUXMLList><si:valueExpandedMUXMLList>0.03</si:valueExpandedMUXMLList>" +
                                   "<si:coverageFactorXMLList>2</si:coverageFactorXMLList><si:coverageProbabilityXMLList>0.95</si:coverageProbabilityXMLList>" +
                                   "</si:expandedMUXMLList></si:measurementUncertaintyUnivariateXMLList>";

        static DCCMeterVerification Read(String certificate, String folder, String meterId)
            => DCCVerification.Verify(new(Encoding.UTF8.GetBytes(certificate)), Trust(folder), new() { MeterId = meterId });

        // The meter shows nothing at the load point without energy.
        var v2g          = Text(V2G+"/v2g-station-meter-dcc.xml").Replace(">10.000 ", ">0.000 ");
        v2g              = Regex.Replace(v2g, @">(?:10\.140|9\.860) ", $">{zero} ");
        v2g              = Regex.Replace(v2g, "<dcc:quantity refType=\"basic_(?:reference|measured)Value\">.*?</si:unitXMLList>", match => match.Value + uncertainty);
        var list         = Read(v2g, V2G, "DE-V2G-METER-7703");

        var intervals    = 0;
        var interval     = Read(Regex.Replace(Text(Overbilling+"/station-meter-dcc.xml"), "(<si:valueLowerBoundIncluded>)[^<]*",
                                              match => { intervals++; return match.Groups[1].Value + zero; }), Overbilling, StationMeter);

        var single       = Text(HPC+"/hpc-station-cable-dcc.xml").Replace("<si:value>1.10<", $"<si:value>{zero}<");
        var hybrids      = 0;
        var hybrid       = new Regex(@"<si:real>(?:(?!</si:real>).)*\\milli\\ohm.*?</si:real>").Replace(single, real => {
                               hybrids++;
                               return $"<si:hybrid>{real.Value}{real.Value.Replace(@"\milli\ohm", @"\ohm").Replace(">0.05<", ">0.00005<")}</si:hybrid>";
                           }, 1);

        Assert.Multiple(() => {

            // sqrt(0.03^2 + 0.03^2) kWh at the load point of 25 kWh
            Assert.That(list.ChargeCalibration?.   RelativePercent,        Is.EqualTo("0.169706 %"));
            Assert.That(list.ChargeCalibration?.   SystematicBiasPercent,  Is.EqualTo("1.4 %"));
            Assert.That(list.DischargeCalibration?.RelativePercent,        Is.EqualTo("0.169706 %"));
            Assert.That(list.DischargeCalibration?.SystematicBiasPercent,  Is.EqualTo("-1.4 %"));

            Assert.That(intervals,                                         Is.EqualTo(3));
            Assert.That(interval.CalibratedRanges.Select(range => $"{range.Quantity} {range.Min}…{range.Max} {range.Unit}"),
                        Is.EqualTo(new[] { "current 0…500 A", "voltage 0…1000 V", "temperature 273.15…328.15 K" }));

            Assert.That(Read(single, HPC, HPCMeter).CableResistance?.DisplayText,  Is.EqualTo("(0 ±0.05) mΩ, k=2"));

            Assert.That(hybrids,                                           Is.EqualTo(1));
            Assert.That(Read(hybrid, HPC, HPCMeter).CableResistance?.DisplayText,  Is.EqualTo("(0 ±0.05) mΩ, k=2"));

        });

    }

    #endregion

    #region Trust

    [Test]
    public void Detection_AcceptsRealCertificatesOnly()
    {
        var xml = Encoding.UTF8.GetString(Station.Data);
        Boolean Is(String text) => DCCVerification.IsDigitalCalibrationCertificate(Encoding.UTF8.GetBytes(text));
        Assert.Multiple(() => {
            Assert.That(Is(xml) && Is("\uFEFF"+xml));
            Assert.That(Is("<signedMeterValues/>"),                                                               NUnit.Framework.Is.False);
            Assert.That(Is("<digitalCalibrationCertificate xmlns=\"https://evil.example/dcc\"/>"),                NUnit.Framework.Is.False);
            Assert.That(Is("not xml digitalCalibrationCertificate"),                                              NUnit.Framework.Is.False);
            Assert.That(DCCVerification.IsDigitalCalibrationCertificate([ 0xd2, 0x84, 0x40, 0xa0 ]),              NUnit.Framework.Is.False);
            Assert.That(DCCVerification.IsDigitalCalibrationCertificate([ 0xd8, 0x62, 0xff ]),                    NUnit.Framework.Is.False);
        });
    }

    [Test]
    public void WithoutKeys_NothingIsTrustedButEverythingIsReadable()
    {
        var result = DCCVerification.Verify(Station, DCCTrustPolicy.Empty);
        Assert.Multiple(() => {
            Assert.That((result.Status, result.Trusted, result.Binding),              Is.EqualTo(("untrusted-signer", false, "undeclared")));
            Assert.That((result.Schema, result.Signature, result.Signer),             Is.EqualTo(("valid", "intact", "noTrustAnchors")));
            Assert.That(result.ContentBasis,                                          Is.EqualTo("unauthenticated"));
            Assert.That(result.CertificateId,                                         Is.EqualTo("DE-DAKKS-DC-2026-8801"));
            Assert.That(result.LaboratoryName,                                        Does.Contain("DAkkS Accredited DC Metrology Lab"));
            Assert.That(result.ChargeCalibration?.RelativePercent,                    Is.EqualTo("0.18 %"));
            Assert.That(Severity(result, "DCC_NO_TRUST_ANCHORS"),                     Is.EqualTo(EVFindingSeverity.Informational));
        });
    }

    [Test]
    public void SignaturesPoliciesAndHashesFailClosed()
    {

        using var foreign = DCCPortableEdDsa.GenerateKey();
        var trust  = Trust(Overbilling);
        var hybrid = trust with { SignaturePolicy = DCCSignaturePolicy.RequireHybrid };
        var xml    = Encoding.UTF8.GetString(Station.Data);

        void Expect(DCCMeterVerification result, String status, String code)
        {
            Assert.That(result.Status,  Is.EqualTo(status));
            Assert.That(result.Trusted, Is.False);
            Assert.That(Has(result.Findings, code), code);
        }

        var unknown = DCCVerification.Verify(Station, Only(foreign));
        Expect(unknown, "untrusted-signer", "DCC_UNTRUSTED_SIGNER");
        Assert.That((unknown.Signature, unknown.Signer, unknown.ContentBasis), Is.EqualTo(("intact", "unknown", "unauthenticated")));
        Assert.That(Severity(unknown, "DCC_UNTRUSTED_SIGNER"), Is.EqualTo(EVFindingSeverity.Warning));

        Expect(DCCVerification.Verify(DCCDocument.FromText(xml.Replace("0.18", "0.01")), trust), "signature-invalid", "DCC_SIGNATURE_INVALID");
        Expect(DCCVerification.Verify(DCCDocument.FromText(Unsigned(Inlet)), trust),             "unsigned",          "DCC_UNSIGNED");
        Assert.That(DCCVerification.Verify(Station, hybrid).Status, Is.EqualTo("verified"));
        Expect(DCCVerification.Verify(Inlet, hybrid),                                            "signature-invalid", "DCC_SIGNATURE_POLICY_UNSATISFIED");
        Expect(DCCVerification.Verify(Station, trust, new() { ExpectedHash = "sha256:"+new String('0', 64) }), "hash-mismatch", "DCC_HASH_MISMATCH");
        Expect(DCCVerification.Verify(Station, trust, new() { ExpectedHash = "md5:1234" }),      "hash-mismatch",     "DCC_HASH_MISMATCH");
        Expect(DCCVerification.Verify(null, trust, new() { MeterId = "M-404" }),                 "missing-certificate", "DCC_CERTIFICATE_MISSING");
        Expect(DCCVerification.Verify(DCCDocument.FromText("<?xml version=\"1.0\"?><!DOCTYPE foo [<!ENTITY xxe \"bar\">]>"+xml), trust), "schema-invalid", "DCC_SCHEMA_INVALID");
        Expect(DCCVerification.Verify(DCCDocument.FromText(Regex.Replace(xml, "<dcc:customer>.*</dcc:customer>", "", RegexOptions.Singleline)), trust),
               "schema-invalid", "DCC_SCHEMA_INVALID");

        // The right key under the name of another algorithm is not the right key.
        var renamed = new DCCTrustPolicy([ .. trust.TrustedKeys.Select(key => key with { Algorithm = "p384" }) ]);
        Expect(DCCVerification.Verify(Inlet, renamed), "untrusted-signer", "DCC_TRUST_KEY_INVALID");

        // Stricter than upstream: a key pinned for one laboratory does not vouch for another one.
        var elsewhere = new DCCTrustPolicy([ .. trust.TrustedKeys.Select(key => key with { LaboratoryCode = "other" }) ]);
        Expect(DCCVerification.Verify(Station, elsewhere), "untrusted-signer", "DCC_UNTRUSTED_SIGNER");

        // Tampered without keys: still an error, not just an unknown signer.
        var tampered = DCCVerification.Verify(DCCDocument.FromText(xml.Replace("0.18", "0.01")), DCCTrustPolicy.Empty);
        Expect(tampered, "signature-invalid", "DCC_SIGNATURE_INVALID");
        Assert.That((tampered.Signature, tampered.Signer), Is.EqualTo(("invalid", "noTrustAnchors")));
        Assert.That(Severity(tampered, "DCC_SIGNATURE_INVALID"), Is.EqualTo(EVFindingSeverity.Error));

        // Without KeyInfo there is nothing to check against.
        var keyless = DCCVerification.Verify(DCCDocument.FromText(Regex.Replace(xml, "<KeyInfo>.*</KeyInfo>", "", RegexOptions.Singleline)), DCCTrustPolicy.Empty);
        Assert.That((keyless.Schema, keyless.Signature, keyless.Signer), Is.EqualTo(("valid", "notCheckable", "noTrustAnchors")));
        Assert.That(Severity(keyless, "DCC_NO_TRUST_ANCHORS"), Is.EqualTo(EVFindingSeverity.Informational));

    }

    [TestCase("manufacturer", "CounterfeitMeters Ltd",  "device-mismatch",   "DCC_MANUFACTURER_MISMATCH")]
    [TestCase("model",        "AST-AC11",               "device-mismatch",   "DCC_MODEL_MISMATCH")]
    [TestCase("firmware",     "3.0.0-uncalibrated",     "firmware-mismatch", "DCC_FIRMWARE_MISMATCH")]
    public void CertificateOfAnotherDevice(String name, String value, String status, String code)
    {
        var result = DCCVerification.Verify(Station, Trust(Overbilling), new() { Meter = Meter(StationMeter, name, value) });
        Assert.That(result.Status, Is.EqualTo(status));
        Assert.That(Has(result.Findings, code));
    }

    [Test]
    public void TransplantedCertificate_SuppliesNoUncertainty()
    {
        var other = DCCVerification.Verify(Station, Trust(Overbilling), new() { Meter = Meter("DE-CHEAP-UNVERIFIED-9999") });
        Assert.That((other.Status, other.Trusted), Is.EqualTo(("device-mismatch", false)));
        Assert.That(Has(other.Findings, "DCC_DEVICE_MISMATCH"));
        var balance = DCCVerification.EnergyBalance("charge", 216000000, 207360000, Policy, other);
        Assert.That((balance.Budget.Decision, balance.Budget.Reason), Is.EqualTo(("notEvaluated", "UNCERTAINTY_UNAVAILABLE")));
    }

    [Test]
    public void ValidityRangesAndUncertainty()
    {

        var trust = Trust(Overbilling);
        DCCMeterVerification At(DCCDocument document, DCCTrustPolicy policy, String id, String begin, String end)
            => DCCVerification.Verify(document, policy, new() { MeterId = id, Interval = Between(begin, end) });

        Assert.Multiple(() => {
            Assert.That(At(Station, trust, StationMeter, "2026-06-14T22:00:00Z", "2026-06-14T22:40:00Z").Status,                                        Is.EqualTo("not-yet-valid"));
            Assert.That(At(Inlet,   trust, InletMeter,   "2027-09-02T10:00:00Z", "2027-09-02T10:30:00Z").Status,                                        Is.EqualTo("expired"));
            Assert.That(At(Inlet,   trust, InletMeter,   "2027-09-01T10:00:00Z", "2027-09-01T23:59:59Z").Status,                                        Is.EqualTo("verified"));
            Assert.That(At(Station, trust with { MaxCalibrationAgeDays = 90 }, StationMeter, "2026-12-10T14:00:00Z", "2026-12-10T14:40:00Z").Status,    Is.EqualTo("expired"));
            Assert.That(DCCVerification.Verify(Station, trust with { MaxCalibrationAgeDays = 0 }, new() { MeterId = StationMeter }).Status,             Is.EqualTo("expired"));
        });

        var outside = DCCVerification.Verify(Station, trust, new() { MeterId = StationMeter, Telemetry = new() {
            Currents = [ 580 ], Voltages = [ 1050 ], Temperatures = [ ExactDecimal.Parse("338.15") ]
        } });
        Assert.That((outside.Status, outside.Trusted, outside.RangeViolations.Count), Is.EqualTo(("out-of-range", false, 3)));
        Assert.That(outside.Findings.Count(finding => finding.Code == "DCC_OPERATING_RANGE_EXCEEDED"), Is.EqualTo(3));

        foreach (var claim in new DCCMeterContext[] { new() { RelativeUncertainty = "(0.0 ±0.05) %, k=2" }, new() { RelativeUncertainty = "0.05 %" },
                                                      new() { DeclaredSeries = [ (200000000, 10000) ] } })
        {
            var understated = DCCVerification.Verify(Inlet, trust, claim with { MeterId = InletMeter });
            Assert.That((understated.Status, understated.UncertaintyConsistent), Is.EqualTo(("uncertainty-understated", false)));
        }

        // Without keys the same checks still run, but only inform.
        var unproven = At(Station, DCCTrustPolicy.Empty, "WRONG-METER-000", "2030-01-01T10:00:00Z", "2030-01-01T11:00:00Z");
        Assert.That(unproven.Status, Is.EqualTo("untrusted-signer"));
        Assert.That(Severity(unproven, "DCC_EXPIRED"),         Is.EqualTo(EVFindingSeverity.Informational));
        Assert.That(Severity(unproven, "DCC_DEVICE_MISMATCH"), Is.EqualTo(EVFindingSeverity.Informational));

    }

    #endregion

    #region Unusual certificates and keys

    [Test]
    public void KeyFormatsSubItemsListsAndUnits()
    {

        using var key = DCCPortableEdDsa.GenerateKey();
        const String results = """
            <dcc:measurementResults><dcc:measurementResult><dcc:name><dcc:content>Coverage</dcc:content></dcc:name>
            <dcc:influenceConditions><dcc:influenceCondition><dcc:name><dcc:content>Limits</dcc:content></dcc:name><dcc:data>
            <dcc:quantity refType="chargy_operatingRange"><si:realListXMLList><si:valueXMLList>1000 150000</si:valueXMLList><si:unitXMLList>\watt</si:unitXMLList></si:realListXMLList></dcc:quantity>
            <dcc:quantity refType="chargy_operatingRange"><si:real><si:value>300</si:value><si:unit>\kelvin</si:unit></si:real></dcc:quantity>
            </dcc:data></dcc:influenceCondition></dcc:influenceConditions>
            <dcc:results><dcc:result><dcc:name><dcc:content>Lists</dcc:content></dcc:name><dcc:data><dcc:list refType="chargy_charge">
            <dcc:quantity refType="basic_measurementErrorRelative"><si:real><si:value>500</si:value><si:unit>\ppm</si:unit><si:measurementUncertaintyUnivariate><si:standardMU><si:valueStandardMU>250</si:valueStandardMU></si:standardMU></si:measurementUncertaintyUnivariate></si:real></dcc:quantity>
            <dcc:quantity refType="chargy_absoluteEnergyUncertainty"><si:real><si:value>36000</si:value><si:unit>\joule</si:unit><si:measurementUncertaintyUnivariate><si:expandedMU><si:valueExpandedMU>36000</si:valueExpandedMU><si:coverageFactor>2</si:coverageFactor><si:coverageProbability>0.95</si:coverageProbability></si:expandedMU></si:measurementUncertaintyUnivariate></si:real></dcc:quantity>
            <dcc:quantity><si:real><si:value>1.5</si:value><si:unit>\ohm</si:unit></si:real></dcc:quantity>
            <dcc:uncertainties><dcc:uncertainty><dcc:relativeUncertainty><dcc:relativeUncertaintyValue>0.001</dcc:relativeUncertaintyValue><si:unitRelativeUncertainty>\one</si:unitRelativeUncertainty><si:coverageFactor>2</si:coverageFactor><si:coverageProbability>0.95</si:coverageProbability></dcc:relativeUncertainty></dcc:uncertainty></dcc:uncertainties>
            </dcc:list></dcc:data></dcc:result></dcc:results></dcc:measurementResult></dcc:measurementResults>
            """;
        var xml = Unsigned(Inlet);
        xml = Regex.Replace(xml, "<dcc:measurementResults>.*</dcc:measurementResults>", _ => results, RegexOptions.Singleline);
        xml = Regex.Replace(xml, "<dcc:installedSoftwares>.*</dcc:installedSoftwares>", "", RegexOptions.Singleline);
        xml = xml.Replace("<dcc:valid>true</dcc:valid>", "<dcc:valid>false</dcc:valid>").Replace(">pass<", ">fail<");
        xml = xml.Replace("</dcc:identifications></dcc:item>", """
            </dcc:identifications><dcc:subItems><dcc:item><dcc:name><dcc:content>Embedded DC Sub-Meter</dcc:content></dcc:name><dcc:identifications><dcc:identification><dcc:issuer>manufacturer</dcc:issuer><dcc:value>SUB-METER-77</dcc:value></dcc:identification></dcc:identifications></dcc:item></dcc:subItems></dcc:item>
            """.Trim());
        var signed = DCCDocument.FromText(DigitalCalibrationCertificate.Parse(xml).SignToXmlString(key));

        var spki = key.ExportSubjectPublicKeyInfo();
        var pem  = System.Security.Cryptography.PemEncoding.WriteString("PUBLIC KEY", spki);
        var raw  = Convert.ToHexStringLower(key.ExportRawPublicKey());

        // Each form of the key works on its own.
        foreach (var form in new DCCTrustedKey[] { new("ed25519", PublicKeyPem: pem), new("ed25519", RawPublicKeyHex: raw), new("ed25519", Convert.ToHexString(spki)) })
            Assert.That(DCCVerification.Verify(signed, new([ form ])).ContentBasis, Is.EqualTo("authenticated"));

        var result = DCCVerification.Verify(signed, new([ new("ed25519", KeyId: "missing-material"), new("ed25519", RawPublicKeyHex: "00", KeyId: "bad-hex"),
                                                          new("ed25519", PublicKeyPem: pem) ], RequireFirmwareMatch: true),
                                            new() { MeterId = "SUB-METER-77", ExpectedHash = signed.SHA256Hex,
                                                    Telemetry = new() { Powers = [ 200000 ], LoopResistance = ExactDecimal.Parse("2.5") } });
        Assert.Multiple(() => {
            Assert.That(result.Binding,                                       Is.EqualTo("match"));
            Assert.That(result.MatchedItemIdentifications,                    Does.Contain("SUB-METER-77"));
            Assert.That(result.ChargeCalibration?.RelativePercent,            Is.EqualTo("0.1 %"));
            Assert.That(result.ChargeCalibration?.AbsoluteEnergyJoules,       Is.EqualTo("36000 J"));
            Assert.That(result.ChargeCalibration?.SystematicBiasPercent,      Is.EqualTo("0.05 %"));
            Assert.That(result.CableResistance?.DisplayText,                  Is.EqualTo("(1.5 ±0) Ω, k=1"));
            Assert.That(result.Findings.Count(finding => finding.Code == "DCC_TRUST_KEY_INVALID"), Is.EqualTo(2));
            foreach (var code in new[] { "DCC_FIRMWARE_MISMATCH", "DCC_STATEMENT_INVALID", "DCC_OPERATING_RANGE_EXCEEDED" })
                Assert.That(Has(result.Findings, code), code);
        });

    }

    [Test]
    public async Task InlineCertificate_AndCertificateWithoutARecord()
    {

        using var key = DCCPortableEdDsa.GenerateKey();
        var document  = JSON(Overbilling+"/session.json");
        var meter     = (JObject) document["chargingStations"]![0]!["energyMeters"]![0]!;
        meter.Remove("dccHash");
        meter["dccXml"] = UnsignedCertificate(Station).SignToXmlString(key);
        var session = await ImportSession([ File("inline.json", document) ], Only(key), Policy);
        var dcc     = session.EVVerificationResult!.DCCVerification!;
        Assert.That(dcc.DeclaredMeters[0].HasInlineXml);
        Assert.That(dcc.StationMeters[StationMeter].Status, Is.EqualTo("verified"));
        Assert.That(dcc.EVMeters[InletMeter].Status,        Is.EqualTo("missing-certificate"));

        var alone = await Import([ File(Overbilling+"/station-meter-dcc.xml") ]);
        Assert.That((alone as SessionCryptoResult)?.Status, Is.EqualTo(SessionVerificationResult.NoChargeTransparencyRecordsFound));

    }

    [Test]
    public void Balance_UsesTheOwnUncertaintyOfTheEVOnlyWithoutACertificate()
    {
        var policy  = new BalancePolicy("0.2 kWh", "2", "independent", AlignmentUncertainty: "1000 J");
        var station = DCCVerification.Verify(Station, Trust(Overbilling));
        DCCEnergyBalance Balance(DCCMeterVerification? vehicle, String begin = "(50.000 ±0.010) kWh, k=2", String end = "(60.000 ±0.010) kWh, k=2")
            => DCCVerification.EnergyBalance("charge", 36000000, 36000000, policy, station, vehicle, begin, end, true);
        Assert.Multiple(() => {
            Assert.That(Balance(null).Budget.Decision,                                              Is.EqualTo("conforming"));
            Assert.That(Balance(null, "not-a-quantity", "not-a-quantity").Budget.Decision,          Is.EqualTo("notEvaluated"));
            // A certificate that failed must not be replaced by what the EV claims about itself.
            Assert.That(Balance(DCCVerification.Verify(Inlet, DCCTrustPolicy.Empty)).Budget.Decision, Is.EqualTo("notEvaluated"));
        });
    }

    /// <summary>
    /// CHARGY-INV-013: the decision equals one made in whole numbers. One unit is 20 kJ, so that a relative uncertainty of
    /// n basis points (k=2) is a standard uncertainty of units·n joules.
    /// </summary>
    [Test]
    public void Balance_DecidesAsWholeNumbersDo()
    {

        static DCCMeterVerification Certificate(String id, Int32 basisPoints, Boolean trusted)
        {
            var calibration = new DCCDirectionalCalibration("2", (basisPoints/100m).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)+" %", null, null);
            return new() { Status = trusted ? "verified" : "untrusted-signer", Binding = "undeclared", Schema = "valid", Signature = "intact",
                           Signer = trusted ? "trusted" : "unknown", Trusted = trusted, CertificateId = id, ChargeCalibration = calibration,
                           DischargeCalibration = calibration, Findings = [] };
        }

        static String Decide(Int64 residual, Int64 tolerance, Int64 variance)
        {
            Int128 margin = tolerance - Math.Abs(residual), bound = (Int128) 4*variance;
            return margin >= 0 && margin*margin >= bound ? "conforming" : margin < 0 && margin*margin > bound ? "nonConforming" : "indeterminate";
        }

        var random    = new Random(20261222);
        var decisions = new Dictionary<String, Int32>();
        for (var run = 0; run < 2000; run++)
        {
            var (direction, st, ev) = (run % 2 == 0 ? "charge" : "discharge", random.Next(1, 501), random.Next(1, 501));
            if (run % 3 == 0) ev = Math.Clamp(st + random.Next(-40, 41), 1, 500);
            var (p, q, more)        = (random.Next(1, 151), random.Next(1, 151), random.Next(0, 151));
            var tolerance           = random.Next(1, 2000001);
            var policy              = new BalancePolicy(tolerance+" J", "2", "independent");
            var residual            = (direction == "charge" ? st - ev : ev - st)*20000L;
            DCCEnergyBalance Balance(Int32 a, Int32 b, Boolean stationTrusted = true, Boolean vehicleTrusted = true, String? begin = null, String? end = null)
                => DCCVerification.EnergyBalance(direction, st*20000L, ev*20000L, policy, Certificate("ST-1", a, stationTrusted), Certificate("EV-1", b, vehicleTrusted), begin, end);
            Int64 Variance(Int64 a, Int64 b) => st*a*st*a + ev*b*ev*b;

            var fine   = Balance(p, q).Budget;
            var coarse = Balance(p + more, q + more).Budget;
            Assert.That((fine.Residual, fine.VarianceJoulesSquared, fine.Decision),
                        Is.EqualTo((residual+" J", Variance(p, q).ToString(), Decide(residual, tolerance, Variance(p, q)))));
            Assert.That(coarse.Decision, Is.EqualTo(Decide(residual, tolerance, Variance(p + more, q + more))));

            // A better calibration never reverses what a worse one already decided.
            if (coarse.Decision != "indeterminate") Assert.That(fine.Decision, Is.EqualTo(coarse.Decision));

            // Without trust in both certificates nothing is decided, whatever the vehicle says about itself.
            var unproven = Balance(p, q, run % 5 == 0, run % 5 != 0, "(0 ±1) J, k=2", $"({ev*20000L} ±1) J, k=2").Budget;
            Assert.That((unproven.Decision, unproven.VarianceJoulesSquared), Is.EqualTo(("notEvaluated", (String?) null)));

            decisions[fine.Decision] = decisions.GetValueOrDefault(fine.Decision) + 1;
        }
        Assert.That(decisions.Values.Min(), Is.GreaterThan(20), "Every decision has to occur.");
        Assert.That(decisions.Count,        Is.EqualTo(3));

    }

    #endregion

    #region mCBOR-DCC

    [Test]
    public void BinaryCertificates()
    {

        using var ed      = DCCPortableEdDsa.GenerateKey();
        using var ed448   = DCCPortableEdDsa.GenerateKey(DCCEdDsaAlgorithm.Ed448);
        using var foreign = DCCPortableEdDsa.GenerateKey();
        using var hashML  = DCCMLDsaKey. GenerateHashKey(System.Security.Cryptography.MLDsaAlgorithm. MLDsa44);
        using var hashSLH = DCCSlhDsaKey.GenerateHashKey(System.Security.Cryptography.SlhDsaAlgorithm.SlhDsaSha2_128f);
        var ml        = Pin("hash-ml-dsa-44-with-sha512",         hashML. ExportSubjectPublicKeyInfo());
        var slh       = Pin("hash-slh-dsa-sha2-128f-with-sha256", hashSLH.ExportSubjectPublicKeyInfo());
        var context   = new DCCMeterContext { MeterId = InletMeter };
        var unsigned  = UnsignedCertificate(Inlet);

        #region Two signatures in one envelope

        using var first  = DCCSigningCredential.FromEdDsa(ed);
        using var second = DCCSigningCredential.FromHashMLDsa(hashML);

        // XML names prehash algorithms by their object identifier only.
        foreach (var (xml, pin) in new[] { (unsigned.SignToXmlString(hashML), ml), (unsigned.SignToXmlString(hashSLH), slh) })
        {
            var result = DCCVerification.Verify(DCCDocument.FromText(xml), new([ pin ], SignaturePolicy: DCCSignaturePolicy.RequirePostQuantum), context);
            Assert.That(result.Status,              Is.EqualTo("verified"));
            Assert.That(result.SignatureAlgorithms, Is.EqualTo(new[] { pin.Algorithm }));
        }

        var dual   = new DCCDocument(unsigned.SignHybridDualToMcborBytes(first, second));
        Assert.That(DCCVerification.IsDigitalCalibrationCertificate(dual.Data));
        var hybrid = DCCVerification.Verify(dual, new([ Pin("ed25519", ed.ExportSubjectPublicKeyInfo()), ml ], SignaturePolicy: DCCSignaturePolicy.RequireHybrid),
                                            context with { ExpectedHash = "sha256:"+dual.SHA256Hex });
        Assert.Multiple(() => {
            Assert.That((hybrid.Status, hybrid.IsHybridProtected, hybrid.IsQuantumResistant), Is.EqualTo(("verified", true, true)));
            Assert.That(hybrid.SignatureAlgorithms,                                          Is.EqualTo(new[] { "ed25519", "hash-ml-dsa-44-with-sha512" }));
            Assert.That(hybrid.ChargeCalibration?.RelativePercent,                           Is.EqualTo("0.25 %"));
        });

        #endregion

        #region One post-quantum signature, with and without the self-described CBOR tag

        var plain  = new DCCDocument(unsigned.ToMcborBytes());
        Assert.That(DCCVerification.IsDigitalCalibrationCertificate(plain.Data));
        Assert.That(DCCVerification.Verify(plain, Only(ed)).Status, Is.EqualTo("unsigned"));

        var signed = new DCCDocument(unsigned.SignToMcborBytes(hashSLH));
        var strict = new DCCTrustPolicy([ slh ], SignaturePolicy: DCCSignaturePolicy.RequirePostQuantum);
        foreach (var form in new[] { signed, new DCCDocument([ 0xd9, 0xd9, 0xf7, .. signed.Data ]) })
        {
            var result = DCCVerification.Verify(form, strict, context);
            Assert.That((result.Status, result.IsQuantumResistant, result.IsHybridProtected), Is.EqualTo(("verified", true, false)));
            Assert.That(result.SignatureAlgorithms, Is.EqualTo(new[] { "hash-slh-dsa-sha2-128f-with-sha256" }));
        }

        var broken = signed.Data.ToArray();
        broken[^1] ^= 0xff;
        Assert.Multiple(() => {
            Assert.That(DCCVerification.Verify(signed, DCCTrustPolicy.Empty).Signer,                                                         Is.EqualTo("noTrustAnchors"));
            Assert.That(DCCVerification.Verify(signed, Only(foreign)).Status,                                                                Is.EqualTo("untrusted-signer"));
            Assert.That(Has(DCCVerification.Verify(signed, strict with { SignaturePolicy = DCCSignaturePolicy.RequireHybrid }).Findings, "DCC_SIGNATURE_POLICY_UNSATISFIED"));
            Assert.That(DCCVerification.Verify(new(broken), strict).Status,                                                                  Is.EqualTo("signature-invalid"));
            Assert.That(DCCVerification.Verify(new([ 0xd8, 0x62, 0xff ]), strict).Status,                                                    Is.EqualTo("schema-invalid"));
        });

        #endregion

        #region COSE names EdDSA without its curve

        var curve = DCCVerification.Verify(new(unsigned.SignToMcborBytes(ed448)), new([ Pin("ed448", ed448.ExportSubjectPublicKeyInfo()) ]), context);
        Assert.That(curve.Status,              Is.EqualTo("verified"));
        Assert.That(curve.SignatureAlgorithms, Is.EqualTo(new[] { "ed448" }));

        #endregion

        #region An XML signature kept inside the binary form

        var preserved = new DCCDocument(DigitalCalibrationCertificate.Parse(unsigned.SignToXmlString(ed)).ToMcborBytes());
        Assert.Multiple(() => {
            Assert.That(DCCVerification.Verify(preserved, Only(ed), context).Status,                                             Is.EqualTo("verified"));
            Assert.That(DCCVerification.Verify(preserved, Only(foreign)).Status,                                                 Is.EqualTo("untrusted-signer"));
            Assert.That(DCCVerification.Verify(preserved, Only(ed, DCCSignaturePolicy.RequirePostQuantum)).Status,               Is.EqualTo("signature-invalid"));
        });

        #endregion

    }

    [Test]
    public async Task BinaryCompanion_IsFoundByTheSerialNumber()
    {

        using var key = DCCPortableEdDsa.GenerateKey();
        var mcbor    = UnsignedCertificate(new(HPCFiles[1].Data.ToArray())).SignToMcborBytes(key);
        var document = JSON(HPC+"/session.json");
        ((JObject) document["chargingStations"]![0]!["energyMeters"]![0]!).Remove("dccHash");
        var companion = new FileInfo("hpc-station-cable.mcbor", mcbor, "application/vnd.ptb.dcc+cbor");

        Assert.That(await Import([ companion ]), Is.InstanceOf<SessionCryptoResult>());
        var session = await ImportSession([ File("session.json", document), companion ], Only(key));
        Assert.That(session.EVVerificationResult?.DCCVerification?.ConnectorCheck?.Status, Is.EqualTo("degraded"));

        // Policies archive binary certificates as hex and read them back unchanged.
        var snapshot = (Only(key) with { Certificates = [ new(mcbor, "a.mcbor") ] }).ToJSON();
        Assert.That((String?) snapshot["certificates"]![0]!["xml"], Does.StartWith("mcbor-hex:"));
        Assert.That(JToken.DeepEquals(DCCTrustPolicy.Parse(snapshot).ToJSON(), snapshot));
        Assert.That(DCCTrustPolicy.Parse(snapshot).Certificates![0].Data, Is.EqualTo(mcbor));

    }

    #endregion

    #region Automatic evaluation

    [Test]
    public async Task WithoutAPolicy_DeclaredCertificatesAreReportedAndNotTrusted()
    {

        var session = await ImportSession(OverbillingFiles, null, Policy, Pins(Overbilling));
        var dcc     = session.EVVerificationResult!.DCCVerification!;
        var station = dcc.StationMeters[StationMeter];
        Assert.Multiple(() => {
            Assert.That(dcc.Status,         Is.EqualTo("not-evaluated"));
            Assert.That(dcc.DeclaredMeters, Is.EqualTo(new DCCDeclaredMeter[] {
                new("station", StationMeter, "sha256:"+Station.SHA256Hex, "https://dcc.open.charging.cloud/DE-DAKKS-DC-2026-8801.dcc.xml",  false),
                new("vehicle", InletMeter,   "sha256:"+Inlet.  SHA256Hex, "https://dcc.open.charging.cloud/DE-PTB-EVREF-2026-4401.dcc.xml", false)
            }));
            Assert.That((station.Status, station.Binding, station.Signature, station.Signer), Is.EqualTo(("untrusted-signer", "match", "intact", "noTrustAnchors")));
            Assert.That(station.ValidUntilDate,                                               Is.EqualTo("2028-06-15"));
            Assert.That(dcc.ChargeBalance?.Budget.Decision,                                   Is.EqualTo("notEvaluated"));
            Assert.That((String?) DCCVerification.BuildSummary(dcc)["status"],                Is.EqualTo("not-evaluated"));
        });

        using var foreign = DCCPortableEdDsa.GenerateKey();
        var unknown = await ImportSession(OverbillingFiles, Only(foreign), pins: Pins(Overbilling));
        Assert.That(unknown.EVVerificationResult?.DCCVerification?.Status, Is.EqualTo("warning"));

    }

    [Test]
    public async Task StationOnlySession_LeavesTheEVUnevaluated()
    {

        var document = JSON(HPC+"/session.json");
        var session  = (JObject) document["chargingSessions"]![0]!;
        session.Remove("evMeasurements");
        session.Remove("evReconciliation");
        var declared = DCCVerification.DeclaredMeters(session, document);
        Assert.That(declared, Is.EqualTo(new DCCDeclaredMeter[] { new("station", HPCMeter, "sha256:"+new DCCDocument(HPCFiles[1].Data.ToArray()).SHA256Hex, null, false) }));

        var result = await ImportSession([ File("station-only.json", document), HPCFiles[1] ]);
        var dcc    = result.EVVerificationResult!.DCCVerification!;
        Assert.Multiple(() => {
            Assert.That(result.Dimensions?.EV,                                     Is.Null);
            Assert.That(dcc.Status,                                                Is.EqualTo("not-evaluated"));
            Assert.That(dcc.StationMeters[HPCMeter].CableResistance?.DisplayText,  Is.EqualTo("(1.1 ±0.05) mΩ, k=2"));
            Assert.That(dcc.ConnectorCheck,                                        Is.Null);
        });

        var ignored = await ImportSession([ File("station-only.json", document) ], DCCTrustPolicy.Disabled);
        Assert.That(ignored.EVVerificationResult?.DCCVerification, Is.Null);

    }

    [Test]
    public void EveryFindingCode_HasATextInBothLanguages()
    {
        var i18n = ChargyLib.ParseJSON(I18NText());
        foreach (var code in DCCVerification.FindingCodes)
        {
            var (de, en) = ((String?) i18n[code]?["de"], (String?) i18n[code]?["en"]);
            Assert.That(de?.Length > 15 && en?.Length > 15 && de != en, code);
            Assert.That(I18NDictionary.Default().GetMultilanguageText(code), Is.Not.Null);
        }
        static String I18NText()
        {
            var assembly = typeof(ChargyLib).Assembly;
            using var reader = new StreamReader(assembly.GetManifestResourceStream(assembly.GetManifestResourceNames().Single(name => name.EndsWith("i18n.json")))!);
            return reader.ReadToEnd();
        }
    }

    #endregion

}
