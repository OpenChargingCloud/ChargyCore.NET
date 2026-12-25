using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

using Newtonsoft.Json.Linq;

using org.GraphDefined.Vanaheimr.DCC;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

using static cloud.charging.open.chargy.EV.DCCMetrologicalProfile;

namespace cloud.charging.open.chargy.EV;

#region Results

/// <summary>A calibration certificate an energy meter of the record refers to.</summary>
/// <param name="Role">"station" or "vehicle".</param>
/// <param name="MeterId">The energy meter.</param>
/// <param name="DccHash">Its "dccHash", as written.</param>
/// <param name="DccUrl">Its "dccUrl", which is never opened.</param>
/// <param name="HasInlineXml">Whether the record contains the certificate itself.</param>
public sealed record DCCDeclaredMeter(String Role, String MeterId, String? DccHash, String? DccUrl, Boolean HasInlineXml)
{
    internal JObject ToJSON() => new() {
        ["role"] = Role, ["meterId"] = MeterId, ["dccHash"] = DccHash, ["dccUrl"] = DccUrl, ["hasInlineXml"] = HasInlineXml
    };
}

/// <summary>The observed loop resistance compared with the calibrated one.</summary>
/// <param name="Status">"withinCalibratedBounds" or "degraded".</param>
/// <param name="CalibratedResistance">E.g. "(1.1 ±0.05) mΩ, k=2".</param>
/// <param name="ObservedResistance">E.g. "6.5 mΩ".</param>
/// <param name="ExcessResistanceOhm">The excess in ohms; "0" when there is none.</param>
/// <param name="PeakExcessHeatPowerWatts">The heat the excess causes at the highest observed current.</param>
/// <param name="EstimatedUncompensatedLossKWh">The energy lost over the session.</param>
public sealed record DCCConnectorCheck(String Status, String CalibratedResistance, String ObservedResistance, String ExcessResistanceOhm,
                                       String? PeakExcessHeatPowerWatts, String? EstimatedUncompensatedLossKWh)
{
    /// <summary>The JSON representation upstream uses.</summary>
    public JObject ToJSON()
    {
        var json = new JObject {
            ["status"] = Status, ["calibratedResistance"] = CalibratedResistance,
            ["observedResistance"] = ObservedResistance, ["excessResistanceOhm"] = ExcessResistanceOhm
        };
        if (PeakExcessHeatPowerWatts      is not null) json["peakExcessHeatPowerWatts"]      = PeakExcessHeatPowerWatts;
        if (EstimatedUncompensatedLossKWh is not null) json["estimatedUncompensatedLossKWh"] = EstimatedUncompensatedLossKWh;
        return json;
    }
}

/// <summary>
/// The verification of one Digital Calibration Certificate. Binding, schema,
/// signature and signer are answered separately; <see cref="Trusted"/> is true
/// only when all of them and every check of the content passed.
/// </summary>
/// <remarks>
/// With <see cref="Status"/> "missing-certificate" there was no document to check: <see cref="SHA256"/>
/// is null, and <see cref="Binding"/>, <see cref="Schema"/>, <see cref="Signature"/>,
/// <see cref="SignatureAlgorithms"/> and <see cref="UncertaintyConsistent"/> are fixed placeholders that
/// state nothing about a certificate. In particular <see cref="Binding"/> "undeclared" does not mean that
/// no digest was declared; what the record declares is in the declared meters of the session.
/// </remarks>
public sealed record DCCMeterVerification
{

    /// <summary>
    /// The first thing that failed, or "verified": "missing-certificate", "hash-mismatch", "schema-invalid", "unsigned",
    /// "signature-invalid", "untrusted-signer", "device-mismatch", "firmware-mismatch", "not-yet-valid", "expired",
    /// "out-of-range" or "uncertainty-understated".
    /// </summary>
    public required String                     Status                      { get; init; }
    /// <summary>"match", "mismatch" or "undeclared".</summary>
    public required String                     Binding                     { get; init; }
    /// <summary>"valid" or "invalid".</summary>
    public required String                     Schema                      { get; init; }
    /// <summary>"intact", "invalid", "unsigned" or "notCheckable".</summary>
    public required String                     Signature                   { get; init; }
    /// <summary>"trusted", "unknown" or "noTrustAnchors".</summary>
    public required String                     Signer                      { get; init; }
    /// <summary>"authenticated" or "unauthenticated".</summary>
    public String                              ContentBasis                { get; init; } = "unauthenticated";
    /// <summary>Whether everything passed.</summary>
    public Boolean                             Trusted                     { get; init; }
    /// <summary>The SHA-256 of the document as received.</summary>
    public String?                             SHA256                      { get; init; }
    /// <summary>The unique identifier of the certificate.</summary>
    public String?                             CertificateId               { get; init; }
    /// <summary>The DCC schema version.</summary>
    public String?                             SchemaVersion               { get; init; }
    /// <summary>The calibration laboratory.</summary>
    public String?                             LaboratoryName              { get; init; }
    /// <summary>Its code, e.g. "D-K-15186-01-00".</summary>
    public String?                             LaboratoryCode              { get; init; }
    /// <summary>The first day of the calibration.</summary>
    public String?                             BeginPerformanceDate        { get; init; }
    /// <summary>The last day of the calibration.</summary>
    public String?                             EndPerformanceDate          { get; init; }
    /// <summary>The last day the certificate and the policy accept.</summary>
    public String?                             ValidUntilDate              { get; init; }
    /// <summary>The algorithms of the verified signatures.</summary>
    public IReadOnlyList<String>               SignatureAlgorithms         { get; init; } = [];
    /// <summary>Whether a classical and a post-quantum signature both protect the certificate.</summary>
    public Boolean                             IsHybridProtected           { get; init; }
    /// <summary>Whether a post-quantum signature protects the certificate.</summary>
    public Boolean                             IsQuantumResistant          { get; init; }
    /// <summary>The identifications of the calibrated items that match the meter.</summary>
    public IReadOnlyList<String>               MatchedItemIdentifications  { get; init; } = [];
    /// <summary>The model of the calibrated item.</summary>
    public String?                             MatchedModel                { get; init; }
    /// <summary>The firmware versions the calibration covers.</summary>
    public IReadOnlyList<String>               MatchedFirmwareVersions     { get; init; } = [];
    /// <summary>The calibrated operating ranges.</summary>
    public IReadOnlyList<DCCOperatingRange>    CalibratedRanges            { get; init; } = [];
    /// <summary>What the session exceeded.</summary>
    public IReadOnlyList<DCCRangeViolation>    RangeViolations             { get; init; } = [];
    /// <summary>Whether the record states no smaller uncertainty than the certificate.</summary>
    public Boolean                             UncertaintyConsistent       { get; init; } = true;
    /// <summary>The calibration for imported energy.</summary>
    public DCCDirectionalCalibration?          ChargeCalibration           { get; init; }
    /// <summary>The calibration for exported energy.</summary>
    public DCCDirectionalCalibration?          DischargeCalibration        { get; init; }
    /// <summary>The systematic error of importing minus that of exporting.</summary>
    public String?                             V2GRoundTripBiasPercent     { get; init; }
    /// <summary>The calibrated cable or connector resistance.</summary>
    public DCCCableResistance?                 CableResistance             { get; init; }
    /// <summary>The comparison with the observed resistance.</summary>
    public DCCConnectorCheck?                  ConnectorCheck              { get; init; }
    /// <summary>What was found.</summary>
    public required IReadOnlyList<EVFinding>   Findings                    { get; init; }

    /// <summary>The JSON representation upstream uses.</summary>
    public JObject ToJSON()
    {
        var json = new JObject {
            ["status"] = Status, ["binding"] = Binding, ["schema"] = Schema, ["signature"] = Signature, ["signer"] = Signer,
            ["contentBasis"] = ContentBasis, ["trusted"] = Trusted, ["sha256"] = SHA256, ["certificateId"] = CertificateId,
            ["schemaVersion"] = SchemaVersion, ["laboratoryName"] = LaboratoryName, ["laboratoryCode"] = LaboratoryCode,
            ["beginPerformanceDate"] = BeginPerformanceDate, ["endPerformanceDate"] = EndPerformanceDate, ["validUntilDate"] = ValidUntilDate,
            ["signatureAlgorithms"] = new JArray(SignatureAlgorithms), ["isHybridProtected"] = IsHybridProtected, ["isQuantumResistant"] = IsQuantumResistant,
            ["matchedItemIdentifications"] = new JArray(MatchedItemIdentifications), ["matchedModel"] = MatchedModel,
            ["matchedFirmwareVersions"] = new JArray(MatchedFirmwareVersions),
            ["calibratedRanges"] = new JArray(CalibratedRanges.Select(range => range.ToJSON())),
            ["rangeViolations"] = new JArray(RangeViolations.Select(violation => violation.ToJSON())),
            ["uncertaintyConsistent"] = UncertaintyConsistent
        };
        if (ChargeCalibration       is not null) json["chargeCalibration"]       = ChargeCalibration.   ToJSON();
        if (DischargeCalibration    is not null) json["dischargeCalibration"]    = DischargeCalibration.ToJSON();
        if (V2GRoundTripBiasPercent is not null) json["v2gRoundTripBiasPercent"] = V2GRoundTripBiasPercent;
        if (CableResistance         is not null) json["cableResistance"]         = CableResistance.     ToJSON();
        if (ConnectorCheck          is not null) json["connectorCheck"]          = ConnectorCheck.      ToJSON();
        json["findings"] = new JArray(Findings.Select(finding => finding.ToJSON()));
        return json;
    }

}

/// <summary>An energy balance whose uncertainties come from verified calibration certificates.</summary>
/// <param name="Direction">"charge" or "discharge".</param>
/// <param name="StationMeterId">The station energy meter, when known.</param>
/// <param name="VehicleMeterId">The EV energy meter, when known.</param>
/// <param name="StationDCC">The certificate of the station energy meter.</param>
/// <param name="VehicleDCC">The certificate of the EV energy meter.</param>
/// <param name="Budget">The uncertainty budget and its decision.</param>
/// <param name="EstimatedStationSystematicBiasKWh">What the certified systematic error means for this session.</param>
/// <param name="BiasCorrectedResidualKWh">The residual without that error.</param>
/// <param name="ConnectorCheck">The connector resistance.</param>
/// <param name="Findings">What was found.</param>
public sealed record DCCEnergyBalance(String Direction, String? StationMeterId, String? VehicleMeterId,
                                      DCCMeterVerification? StationDCC, DCCMeterVerification? VehicleDCC, EnergyBudget Budget,
                                      String? EstimatedStationSystematicBiasKWh, String? BiasCorrectedResidualKWh,
                                      DCCConnectorCheck? ConnectorCheck, IReadOnlyList<EVFinding> Findings)
{
    /// <summary>The JSON representation upstream uses.</summary>
    public JObject ToJSON()
    {
        var json = new JObject { ["direction"] = Direction };
        if (StationDCC is not null) json["stationDCC"] = StationDCC.ToJSON();
        if (VehicleDCC is not null) json["vehicleDCC"] = VehicleDCC.ToJSON();
        json["budget"] = MeasurementUncertainty.Json(Budget);
        if (EstimatedStationSystematicBiasKWh is not null) json["estimatedStationSystematicBiasKWh"] = EstimatedStationSystematicBiasKWh;
        if (BiasCorrectedResidualKWh          is not null) json["biasCorrectedResidualKWh"]          = BiasCorrectedResidualKWh;
        if (ConnectorCheck                    is not null) json["connectorCheck"]                    = ConnectorCheck.ToJSON();
        json["findings"] = new JArray(Findings.Select(finding => finding.ToJSON()));
        return json;
    }
}

/// <summary>The verification of every calibration certificate of a charging session.</summary>
/// <param name="Status">"verified", "warning", "invalid" or "not-evaluated".</param>
/// <param name="DeclaredMeters">The certificates the record refers to.</param>
/// <param name="StationMeters">The verified certificates of station energy meters.</param>
/// <param name="EVMeters">The verified certificates of EV energy meters.</param>
/// <param name="ChargeBalance">The balance of the charged energy.</param>
/// <param name="DischargeBalance">The balance of the discharged energy.</param>
/// <param name="ConnectorCheck">The connector resistance, from a trusted certificate only.</param>
/// <param name="Findings">What was found.</param>
public sealed record SessionDCCVerification(String Status, IReadOnlyList<DCCDeclaredMeter> DeclaredMeters,
                                            IReadOnlyDictionary<String, DCCMeterVerification> StationMeters,
                                            IReadOnlyDictionary<String, DCCMeterVerification> EVMeters,
                                            DCCEnergyBalance? ChargeBalance, DCCEnergyBalance? DischargeBalance,
                                            DCCConnectorCheck? ConnectorCheck, IReadOnlyList<EVFinding> Findings)
{

    /// <summary>Whether the session says anything about certificates at all.</summary>
    internal Boolean HasEvidence => Status != "not-evaluated" || DeclaredMeters.Count > 0 || StationMeters.Count > 0 || EVMeters.Count > 0;

    /// <summary>The JSON representation upstream uses.</summary>
    public JObject ToJSON()
    {
        static JObject Meters(IReadOnlyDictionary<String, DCCMeterVerification> meters)
            => new(meters.Select(item => new JProperty(item.Key, item.Value.ToJSON())));
        var json = new JObject {
            ["status"] = Status, ["declaredMeters"] = new JArray(DeclaredMeters.Select(meter => meter.ToJSON())),
            ["stationMeters"] = Meters(StationMeters), ["evMeters"] = Meters(EVMeters)
        };
        if (ChargeBalance    is not null) json["chargeBalance"]    = ChargeBalance.   ToJSON();
        if (DischargeBalance is not null) json["dischargeBalance"] = DischargeBalance.ToJSON();
        if (ConnectorCheck   is not null) json["connectorCheck"]   = ConnectorCheck.  ToJSON();
        json["findings"] = new JArray(Findings.Select(finding => finding.ToJSON()));
        return json;
    }

}

/// <summary>What the session tells about the operation of a meter.</summary>
public sealed record DCCObservedTelemetry
{
    /// <summary>Observed currents in A.</summary>
    public IReadOnlyList<ExactDecimal>  Currents                       { get; init; } = [];
    /// <summary>Observed voltages in V.</summary>
    public IReadOnlyList<ExactDecimal>  Voltages                       { get; init; } = [];
    /// <summary>Observed powers in W.</summary>
    public IReadOnlyList<ExactDecimal>  Powers                         { get; init; } = [];
    /// <summary>Observed temperatures in K.</summary>
    public IReadOnlyList<ExactDecimal>  Temperatures                   { get; init; } = [];
    /// <summary>The observed loop resistance in ohms.</summary>
    public ExactDecimal?                LoopResistance                 { get; init; }
    /// <summary>Its standard uncertainty in ohms.</summary>
    public ExactDecimal?                LoopResistanceUncertainty      { get; init; }
}

/// <summary>What a certificate is verified against.</summary>
public sealed record DCCMeterContext
{
    /// <summary>The energy meter as the record describes it.</summary>
    public JObject?                Meter                        { get; init; }
    /// <summary>Its identification.</summary>
    public String?                 MeterId                      { get; init; }
    /// <summary>An expected hash instead of the "dccHash" of the meter.</summary>
    public String?                 ExpectedHash                 { get; init; }
    /// <summary>Begin and end of the session, in milliseconds since 1970.</summary>
    public (Int64 Begin, Int64 End)? Interval                   { get; init; }
    /// <summary>Observed operating values.</summary>
    public DCCObservedTelemetry?   Telemetry                    { get; init; }
    /// <summary>A stated relative uncertainty instead of the "estimatedRelativeUncertainty" of the meter.</summary>
    public String?                 RelativeUncertainty          { get; init; }
    /// <summary>Register differences in J with the standard uncertainty their last reading states.</summary>
    public IReadOnlyList<(ExactDecimal Delta, ExactDecimal StandardUncertainty)> DeclaredSeries { get; init; } = [];
}

#endregion

/// <summary>
/// The verification of PTB Digital Calibration Certificates (DCC v3.4.0 with
/// D-SI v2.3.0, as XML or binary mCBOR-DCC), strictly offline and against
/// caller-pinned laboratory keys only: a "dccUrl" is reported, never opened.
/// Follows src/DCCVerification.ts of ChargyCore.TS.
/// </summary>
public static partial class DCCVerification
{

    /// <summary>Every finding code of this verification; "i18n.json" has a text for each.</summary>
    public static IReadOnlyList<String> FindingCodes { get; } = [
        "DCC_CERTIFICATE_MISSING", "DCC_HASH_MISMATCH", "DCC_SCHEMA_INVALID", "DCC_TRUST_KEY_INVALID", "DCC_NO_TRUST_ANCHORS",
        "DCC_UNSIGNED", "DCC_UNTRUSTED_SIGNER", "DCC_SIGNATURE_POLICY_UNSATISFIED", "DCC_SIGNATURE_INVALID", "DCC_DEVICE_MISMATCH",
        "DCC_MANUFACTURER_MISMATCH", "DCC_MODEL_MISMATCH", "DCC_FIRMWARE_MISMATCH", "DCC_STATEMENT_INVALID", "DCC_NOT_YET_VALID",
        "DCC_EXPIRED", "DCC_OPERATING_RANGE_EXCEEDED", "DCC_UNCERTAINTY_UNDERSTATED", "DCC_V2G_ASYMMETRIC_BIAS",
        "DCC_CONNECTOR_RESISTANCE_EXCEEDED", "DCC_SYSTEMATIC_BIAS_PRESENT", "DCC_BALANCE_NON_CONFORMING"
    ];

    [GeneratedRegex(@"\A(?:sha256:)?([0-9a-fA-F]{64})\z")]
    private static partial Regex HashText();
    [GeneratedRegex(@"\AP(?:([0-9]+)Y)?(?:([0-9]+)M)?(?:([0-9]+)D)?\z")]
    private static partial Regex Period();
    [GeneratedRegex(@"\A([0-9]+(?:\.[0-9]+)?)\s*%\z")]
    private static partial Regex PlainPercent();

    #region Detection

    /// <summary>Whether a document is a Digital Calibration Certificate, as XML or as binary mCBOR-DCC.</summary>
    /// <param name="Data">A document.</param>
    public static Boolean IsDigitalCalibrationCertificate(Byte[] Data) => IsMcborDCC(Data) || IsXmlDCC(Data);

    internal static Boolean IsMcborDCC(Byte[] data) => new DCCDocument(data) is { HasMcborPrefix: true } document && TryParse(document) is not null;

    internal static Boolean IsXmlDCC(Byte[] data)
    {
        var document = new DCCDocument(data);
        if (document.HasMcborPrefix || data.AsSpan().IndexOf("digitalCalibrationCertificate"u8) < 0) return false;
        var text = document.XmlText.Trim();
        if (!text.StartsWith('<')) return false;
        try { return Load(text).Root!.Name == DCCSchema.RootElementName; }
        catch (XmlException) { return false; }
    }

    private static XDocument Load(String xml)
    {
        using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = DCCResourceLimits.Default.MaxInputLength
        });
        return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
    }

    private static DigitalCalibrationCertificate? TryParse(DCCDocument document)
    {
        try
        {
            return document.HasMcborPrefix ? DigitalCalibrationCertificate.ParseAuto(document.Data) :
                   DigitalCalibrationCertificate.TryParse(Load(document.XmlText), false, out var certificate) ? certificate : null;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException) { return null; }
    }

    // The bundled schema knows the release candidate only. A caller may accept the final version string, too.
    private static DCCValidationResult Validate(XDocument document, Boolean allowFinal)
    {
        if (allowFinal && document.Root?.Attribute("schemaVersion") is { } version && version.Value == DCCSchema.SchemaFamilyVersion)
        {
            document = new XDocument(document);
            document.Root!.SetAttributeValue("schemaVersion", DCCSchema.SchemaVersion);
        }
        return DCCSchema.Validate(document);
    }

    #endregion

    #region Signature

    private sealed record SignatureLayer(String Signature, String Signer, Boolean PolicySatisfied = false, IReadOnlyList<String>? Algorithms = null,
                                         Boolean Hybrid = false, Boolean QuantumResistant = false);

    private sealed record SignatureCheck(DCCIntegrity Integrity, DCCCheckStatus Policy, String? Error, IReadOnlyList<String> Algorithms,
                                         Boolean Hybrid, Boolean QuantumResistant);

    // Without keys the embedded public keys are used. That says something about integrity, but nothing about the signer.
    private static SignatureCheck Check(DCCDocument document, String? xml, IReadOnlyList<ImportedDCCKey>? keys, DCCSignaturePolicy policy)
    {

        DCCVerificationResult  result;
        IReadOnlyList<String>  errors, algorithms;
        Int32?[]               indices;
        Boolean                hybrid, quantum;

        if (xml is not null)
        {
            var verified = keys is null
                ? DCCMLDsaKey.VerifyEmbedded(xml, validateSchema: false, policy: policy)
                : DCCXmlSignature.Verify(xml, keys.Select(key => key.Key), false, policy);
            (result, errors, hybrid, quantum) = (verified, verified.Errors, verified.IsHybridProtected, verified.IsQuantumResistant);
            algorithms = [ .. verified.Signatures.Select(item => DCCAlgorithms.OfXml(item.AlgorithmUri)) ];
            indices    = [ .. verified.Signatures.Select(item => item.TrustedKeyIndex) ];
        }
        else
        {
            var verified = keys is null
                ? DCCMLDsaKey.VerifyEmbeddedMcbor(document.Data, policy: policy)
                : DCCMcborSignature.Verify(document.Data, keys.Select(key => key.Key), policy);
            var lengths = verified.Signatures.Any(item => item.AlgorithmId == "-8") ? CoseSignatureLengths(document.Data) : [];
            (result, errors, hybrid, quantum) = (verified, verified.Errors, verified.IsHybridProtected, verified.IsQuantumResistant);
            algorithms = [ .. verified.Signatures.Select((item, i) => DCCAlgorithms.OfCose(item.AlgorithmId, i < lengths.Length ? lengths[i] : 0)) ];
            indices    = [ .. verified.Signatures.Select(item => item.TrustedKeyIndex) ];
        }

        var integrity = result.LimitCode is not null ? DCCIntegrity.Invalid : result.Integrity;
        var error     = errors.Count > 0 ? errors[0] : null;

        // A key is pinned for one algorithm. RSA keys would otherwise verify every RSA scheme.
        if (keys is not null && integrity == DCCIntegrity.Valid &&
            indices.Where((index, i) => index is not { } known ||
                                        !keys.Any(key => key.Algorithm == algorithms[i] && key.SPKI.AsSpan().SequenceEqual(keys[known].SPKI))).Any())
            (integrity, error) = (DCCIntegrity.NotChecked, "No trusted key for this signature algorithm.");

        return new(integrity, result.PolicyStatus, error, algorithms, hybrid, quantum);

    }

    private static Int32[] CoseSignatureLengths(Byte[] data)
    {
        try
        {
            var value = CBORValue.Parse(data, CBORReaderOptions.Canonical).UntaggedValue;
            if (value.Kind != CBORValueKind.Array) value = value.UntaggedValue;
            return [ .. value.AsArray()[3].AsArray().Select(signature => signature.AsArray()[2].AsBytes().Length) ];
        }
        catch (Exception exception) when (exception is CBORException or InvalidOperationException or ArgumentException or FormatException) { return []; }
    }

    private static SignatureLayer Signature(DCCDocument document, String kind, String? xml, IReadOnlyList<ImportedDCCKey> keys, Boolean noKeys,
                                            DCCSignaturePolicy policy, List<EVFinding> findings)
    {

        if (kind == "mCBOR-DCC")
        {
            findings.Add(EVFinding.Error("DCC_UNSIGNED", "Binary mCBOR-DCC carries neither an RFC 9052 COSE_Sign signature nor preserved W3C XMLDSig signatures."));
            return new("unsigned", noKeys ? "noTrustAnchors" : "unknown");
        }

        SignatureCheck Embedded() => Check(document, xml, null, DCCSignaturePolicy.RequireAllPresentValid);
        var check = noKeys || keys.Count == 0 ? Embedded() : Check(document, xml, keys, policy);
        // Keys are pinned, but none of them for the laboratory of this certificate.
        if (!noKeys && keys.Count == 0 && check.Integrity == DCCIntegrity.Valid)
            check = check with { Integrity = DCCIntegrity.NotChecked };

        if (check.Integrity == DCCIntegrity.Unsigned)
        {
            findings.Add(EVFinding.Error("DCC_UNSIGNED", "Digital Calibration Certificate carries no W3C XMLDSig signature."));
            return new("unsigned", noKeys ? "noTrustAnchors" : "unknown");
        }

        if (noKeys)
            switch (check.Integrity)
            {
                case DCCIntegrity.Valid:
                    findings.Add(EVFinding.Info("DCC_NO_TRUST_ANCHORS", $"{kind} signature is mathematically intact, but no trusted laboratory public keys are configured (no TOFU)."));
                    return new("intact", "noTrustAnchors", false, check.Algorithms, check.Hybrid, check.QuantumResistant);
                case DCCIntegrity.NotChecked:
                    findings.Add(EVFinding.Info("DCC_NO_TRUST_ANCHORS", $"{kind} signature could not be checked because neither trusted laboratory keys nor an embedded public key are present."));
                    return new("notCheckable", "noTrustAnchors");
                default:
                    findings.Add(EVFinding.Error("DCC_SIGNATURE_INVALID", $"{kind} verification failed: {check.Error}"));
                    findings.Add(EVFinding.Info ("DCC_NO_TRUST_ANCHORS",  "No trusted laboratory public keys are configured (no TOFU)."));
                    return new("invalid", "noTrustAnchors");
            }

        if (check.Integrity == DCCIntegrity.Valid)
        {
            if (check.Policy == DCCCheckStatus.Valid)
                return new("intact", "trusted", true, check.Algorithms, check.Hybrid, check.QuantumResistant);
            findings.Add(EVFinding.Error("DCC_SIGNATURE_POLICY_UNSATISFIED", $"{kind} verification failed: {check.Error}"));
            return new("intact", "trusted", false, check.Algorithms, check.Hybrid, check.QuantumResistant);
        }

        var probe = Embedded();
        switch (probe.Integrity)
        {
            case DCCIntegrity.Valid:
                findings.Add(EVFinding.Warning("DCC_UNTRUSTED_SIGNER", $"{kind} signature is intact, but the signing key is not in the caller's trusted laboratory key set."));
                return new("intact", "unknown", false, probe.Algorithms, probe.Hybrid, probe.QuantumResistant);
            case DCCIntegrity.NotChecked:
                findings.Add(EVFinding.Warning("DCC_UNTRUSTED_SIGNER", $"{kind} signature did not match any configured laboratory key and carries no embedded public key."));
                return new("notCheckable", "unknown");
            default:
                findings.Add(EVFinding.Error("DCC_SIGNATURE_INVALID", $"{kind} verification failed: {check.Error}"));
                return new("invalid", "unknown");
        }

    }

    #endregion

    #region Verify(Document, Policy, Context = null)

    /// <summary>
    /// Verify one Digital Calibration Certificate for one energy meter.
    /// </summary>
    /// <param name="Document">The certificate; null when none is available.</param>
    /// <param name="Policy">What the caller trusts.</param>
    /// <param name="Context">The meter and the session.</param>
    public static DCCMeterVerification Verify(DCCDocument? Document, DCCTrustPolicy Policy, DCCMeterContext? Context = null)
    {

        Context ??= new();
        var findings     = new List<EVFinding>();
        var meter        = Context.Meter;
        var expectedHash = Context.ExpectedHash ?? EVJSON.Str(meter?["dccHash"]);
        var keys         = new List<ImportedDCCKey>();

        try
        {

            foreach (var trusted in Policy.TrustedKeys)
                try
                {
                    var key = DCCAlgorithms.Import(trusted);
                    key.LaboratoryCode = trusted.LaboratoryCode?.Trim();
                    keys.Add(key);
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    findings.Add(EVFinding.Error("DCC_TRUST_KEY_INVALID",
                                                 $"Failed to import trusted DCC key '{trusted.KeyId ?? trusted.Algorithm}': {exception.Message}"));
                }

            var signer = keys.Count > 0 ? "unknown" : "noTrustAnchors";

            if (Document is null)
            {
                findings.Add(EVFinding.Warning("DCC_CERTIFICATE_MISSING",
                    $"No Digital Calibration Certificate document available for meter '{Context.MeterId ?? EVJSON.Str(meter?["@id"]) ?? "unknown"}'."));
                // Placeholders, see DCCMeterVerification: reports v6 and v7 have no value for "not available".
                return new() { Status = "missing-certificate", Binding = "undeclared", Schema = "invalid", Signature = "notCheckable", Signer = signer, Findings = findings };
            }

            var digest  = Document.SHA256Hex;
            var binding = "undeclared";
            if (expectedHash is not null)
            {
                binding = NormalizeHash(expectedHash) == digest ? "match" : "mismatch";
                if (binding == "mismatch")
                    findings.Add(EVFinding.Error("DCC_HASH_MISMATCH", $"DCC SHA-256 '{digest}' does not match declared dccHash '{expectedHash}'."));
            }

            DCCMeterVerification SchemaFailure(String details)
            {
                findings.Add(EVFinding.Error("DCC_SCHEMA_INVALID", details));
                return new() {
                    Status = binding == "mismatch" ? "hash-mismatch" : "schema-invalid", SHA256 = digest,
                    Binding = binding, Schema = "invalid", Signature = "notCheckable", Signer = signer, Findings = findings
                };
            }

            #region Read the certificate

            DigitalCalibrationCertificate? certificate;
            String  kind;
            String? xml;
            var allowFinal = Policy.AllowFinalReleaseVersion ?? true;
            var format     = Document.HasMcborPrefix ? "mCBOR-DCC" : "DCC";
            try
            {
                DCCValidationResult schema;
                if (Document.HasMcborPrefix)
                {
                    certificate = DigitalCalibrationCertificate.ParseAuto(Document.Data);
                    schema      = Validate(certificate.ToXDocument(), allowFinal);
                    kind        = Document.IsCoseSign ? "mCBOR-DCC COSE_Sign" : certificate.Signatures.Count > 0 ? "mCBOR-DCC preserved XMLDSig" : "mCBOR-DCC";
                    xml         = kind == "mCBOR-DCC preserved XMLDSig" ? certificate.ToCanonicalXmlString() : null;
                }
                else
                {
                    kind   = "DCC XMLDSig";
                    xml    = Document.XmlText;
                    var document = Load(xml);
                    schema = Validate(document, allowFinal);
                    if (!DigitalCalibrationCertificate.TryParse(document, false, out certificate) && schema.IsValid)
                        return SchemaFailure("DCC XML could not be parsed into a DigitalCalibrationCertificate domain model.");
                }
                if (!schema.IsValid)
                    return SchemaFailure($"{format} failed PTB v3.4.0 / D-SI v2.3.0 XSD validation: {schema.Errors.FirstOrDefault() ?? "invalid schema"}");
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                return SchemaFailure($"{(format == "DCC" ? "DCC XML parsing" : "mCBOR-DCC decoding")} failed: {exception.Message}");
            }

            #endregion

            // A key pinned for one laboratory says nothing about the certificates of another one.
            var laboratory    = certificate!.AdministrativeData.CalibrationLaboratory.CalibrationLaboratoryCode?.Trim();
            var usable        = keys.Where(key => key.LaboratoryCode is null || key.LaboratoryCode == laboratory).ToArray();
            var layer         = Signature(Document, kind, xml, usable, keys.Count == 0, Policy.SignaturePolicy ?? DCCSignaturePolicy.RequireAllPresentValid, findings);
            var authenticated = binding != "mismatch" && layer is { Signature: "intact", Signer: "trusted", PolicySatisfied: true };

            // What an unauthenticated certificate says is no reason to call a session invalid.
            var unproven       = layer.Signer == "noTrustAnchors" ? EVFindingSeverity.Informational : EVFindingSeverity.Warning;
            var contentError   = authenticated ? EVFindingSeverity.Error   : unproven;
            var contentWarning = authenticated ? EVFindingSeverity.Warning : unproven;

            var outcome = binding == "mismatch"           ? "hash-mismatch"     :
                          layer.Signature == "unsigned"   ? "unsigned"          :
                          layer.Signature == "invalid"    ? "signature-invalid" :
                          layer.Signer    != "trusted"    ? "untrusted-signer"  :
                          !layer.PolicySatisfied          ? "signature-invalid" : "verified";

            void Fail(String code, String result, String details)
            {
                findings.Add(new EVFinding(code, contentError, details));
                if (outcome == "verified") outcome = result;
            }

            var admin = certificate.AdministrativeData;
            var core  = admin.CoreData;

            #region 1. Device, manufacturer, model and firmware

            static IEnumerable<String> Ids(IReadOnlyList<DCCIdentification>? list) => (list ?? []).Select(id => id.Value.Trim()).Where(id => id.Length > 0);
            static String? Text(JToken? token) => EVJSON.Str(token)?.Trim() is { Length: > 0 } text ? text : null;

            var items       = Flatten(admin.Items);
            var rootIds     = Ids(admin.Items.Identifications).ToArray();
            var expectedIds = new[] { Context.MeterId?.Trim(), Text(meter?["@id"]), Text((meter?["hardware"] as JObject)?["serialNumber"]) }.
                                  Where(id => !String.IsNullOrEmpty(id)).Select(id => id!).Distinct(StringComparer.Ordinal).ToArray();
            var matching    = expectedIds.Length == 0 ? items
                                  : [ .. items.Where(item => Ids(item.Identifications).Any(expectedIds.Contains) || rootIds.Any(expectedIds.Contains)) ];
            var matchedIds  = rootIds.Where(id => expectedIds.Length == 0 || expectedIds.Contains(id)).
                                  Concat(matching.SelectMany(item => Ids(item.Identifications))).Distinct(StringComparer.Ordinal).ToArray();

            if (expectedIds.Length > 0 && matching.Count == 0)
                Fail("DCC_DEVICE_MISMATCH", "device-mismatch",
                     $"DCC calibrated items [{String.Join(", ", items.SelectMany(item => item.Identifications.Select(id => id.Value)))}] do not match meter [{String.Join(", ", expectedIds)}].");

            var inspected = matching.Count > 0 ? matching : items;
            var models    = inspected.Select(item => item.Model?.Trim() ?? "").Where(model => model.Length > 0).ToArray();

            if (Text((meter?["manufacturer"] as JObject)?["name"]) is { } manufacturer)
            {
                String[] certified = [ .. Texts(admin.Items.Manufacturer?.Name), .. inspected.SelectMany(item => Texts(item.Manufacturer?.Name)) ];
                if (certified.Length > 0 && !certified.Any(name => name.Contains(manufacturer, StringComparison.OrdinalIgnoreCase) ||
                                                                    manufacturer.Contains(name, StringComparison.OrdinalIgnoreCase)))
                    Fail("DCC_MANUFACTURER_MISMATCH", "device-mismatch",
                         $"Meter manufacturer '{manufacturer}' disagrees with DCC manufacturer '{String.Join(", ", certified)}'.");
            }

            if (Text((meter?["model"] as JObject)?["name"]) is { } expectedModel && models.Length > 0 &&
                !models.Contains(expectedModel, StringComparer.OrdinalIgnoreCase))
                Fail("DCC_MODEL_MISMATCH", "device-mismatch", $"Meter model '{expectedModel}' disagrees with DCC model '{String.Join(", ", models)}'.");

            var firmwares = inspected.SelectMany(item => item.InstalledSoftwares ?? []).Where(software => software.Kind is null or DCCSoftwareKind.Firmware).
                                      Select(software => software.Release.Trim()).Where(release => release.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
            var expectedFirmware = Text((meter?["firmware"] as JObject)?["version"]);
            if (expectedFirmware is not null && firmwares.Length > 0 && !firmwares.Contains(expectedFirmware))
                Fail("DCC_FIRMWARE_MISMATCH", "firmware-mismatch",
                     $"Meter firmware '{expectedFirmware}' disagrees with calibrated DCC firmware [{String.Join(", ", firmwares)}].");
            else if (firmwares.Length == 0 && Policy.RequireFirmwareMatch == true)
                Fail("DCC_FIRMWARE_MISMATCH", "firmware-mismatch", expectedFirmware is not null
                         ? $"Policy requires firmware binding, but DCC lists no firmware version for '{expectedFirmware}'."
                         : "Policy requires firmware binding, but neither meter nor DCC specifies a firmware version.");

            #endregion

            #region 2. Validity

            var performed  = core.EndPerformanceDate;
            DateOnly? until = null;
            foreach (var statement in admin.Statements ?? [])
            {
                if (statement.Valid == false || statement.Conformity is DCCConformityStatus.Fail or DCCConformityStatus.NoPass)
                    Fail("DCC_STATEMENT_INVALID", "expired",
                         $"DCC administrative statement marks certificate as non-valid or failed conformity ('{statement.Conformity?.ToString() ?? "valid=false"}').");
                if (statement.Period is { } period && AddPeriod(statement.Date ?? performed, period) is { } end && (until is null || end < until))
                    until = end;
            }

            if (Policy.MaxCalibrationAgeDays is { } maxDays)
            {
                if (!Double.IsFinite(maxDays) || maxDays <= 0)
                    Fail("DCC_EXPIRED", "expired", $"Invalid maxCalibrationAgeDays policy value '{maxDays.ToString(CultureInfo.InvariantCulture)}'.");
                else if (Math.Floor(maxDays) <= DateOnly.MaxValue.DayNumber-performed.DayNumber &&
                         performed.AddDays((Int32) Math.Floor(maxDays)) is var limit && (until is null || limit < until))
                    until = limit;
            }

            if (Context.Interval is { } interval)
            {
                static Int64 Milliseconds(DateOnly day) => new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
                if (interval.Begin < Milliseconds(performed))
                    Fail("DCC_NOT_YET_VALID", "not-yet-valid",
                         $"Charging session began at '{EVJSON.ToISOString(interval.Begin)}', before DCC calibration completion '{Day(performed)}'.");
                if (until is { } last && interval.End > Milliseconds(last) + 86_399_999)
                    Fail("DCC_EXPIRED", "expired",
                         $"Charging session ended at '{EVJSON.ToISOString(interval.End)}', after DCC validity expiration '{Day(last)}'.");
            }

            #endregion

            #region 3. Operating ranges

            var profile    = new DCCMetrologicalProfile(certificate);
            var violations = new List<DCCRangeViolation>();
            void Range(String quantity, IReadOnlyList<ExactDecimal>? samples)
            {
                if (samples is null || profile.Ranges.FirstOrDefault(range => range.Quantity == quantity) is not { } range) return;
                var (min, max) = (Number(range.Min), Number(range.Max));
                foreach (var sample in samples)
                    if (sample < min || sample > max)
                    {
                        violations.Add(new(quantity, $"{Clean(sample, 4)} {range.Unit}", $"{range.Min} {range.Unit}", $"{range.Max} {range.Unit}"));
                        break;
                    }
            }
            Range("current",     Context.Telemetry?.Currents);
            Range("voltage",     Context.Telemetry?.Voltages);
            Range("power",       Context.Telemetry?.Powers);
            Range("temperature", Context.Telemetry?.Temperatures);
            foreach (var violation in violations)
                findings.Add(new EVFinding("DCC_OPERATING_RANGE_EXCEEDED", contentWarning,
                    $"Observed {violation.Quantity} ({violation.Observed}) lies outside DCC calibrated interval [{violation.CalibratedMin}, {violation.CalibratedMax}]."));
            if (violations.Count > 0 && outcome == "verified") outcome = "out-of-range";

            #endregion

            #region 4. A record must not state less uncertainty than the certificate

            var consistent = true;
            var certifiedU = new[] { profile.Charge.MaxStandardPercent, profile.Discharge.MaxStandardPercent }.OfType<ExactDecimal>().ToArray() switch {
                [ var one ]          => one,
                [ var a, var b ]     => a < b ? a : b,
                _                    => (ExactDecimal?) null
            };
            if (certifiedU is { } minimum)
            {
                if ((Context.RelativeUncertainty ?? EVJSON.Str(meter?["estimatedRelativeUncertainty"])) is { } stated &&
                    StandardPercent(stated) is { } declared && declared < minimum)
                {
                    consistent = false;
                    Fail("DCC_UNCERTAINTY_UNDERSTATED", "uncertainty-understated",
                         $"Declared relative standard uncertainty ({Clean(declared, 6)} %) understates DCC-certified standard uncertainty ({Clean(minimum, 6)} %).");
                }
                foreach (var (delta, standard) in Context.DeclaredSeries)
                {
                    if (delta <= 0) continue;
                    var required = Div(Round(delta*minimum), Hundred);
                    if (standard >= required) continue;
                    consistent = false;
                    Fail("DCC_UNCERTAINTY_UNDERSTATED", "uncertainty-understated",
                         $"Reading standard uncertainty ({Clean(standard, 3)} J) understates DCC-certified uncertainty ({Clean(required, 3)} J).");
                    break;
                }
            }

            #endregion

            #region 5. Different systematic errors for import and export

            if (profile.RoundTripBiasPercent is { } roundTrip)
            {
                var combined = Sqrt(Round(Square(profile.Charge.MaxStandardPercent ?? 0) + Square(profile.Discharge.MaxStandardPercent ?? 0)));
                if (Percent(roundTrip).Abs() > combined*2)
                    findings.Add(new EVFinding("DCC_V2G_ASYMMETRIC_BIAS", contentWarning,
                        $"DCC calibration reveals {roundTrip} round-trip import/export bias (charge {profile.ChargeCalibration?.SystematicBiasPercent ?? "0 %"}, discharge {profile.DischargeCalibration?.SystematicBiasPercent ?? "0 %"})."));
            }

            #endregion

            #region 6. Cable and connector resistance

            var connector = profile.Cable is { } cable ? Degradation(cable, Context.Telemetry, Context.Interval) : null;
            if (connector?.Status == "degraded")
                findings.Add(new EVFinding("DCC_CONNECTOR_RESISTANCE_EXCEEDED", contentWarning,
                    $"Observed loop resistance ({connector.ObservedResistance}) exceeds DCC-calibrated resistance ({connector.CalibratedResistance})" +
                    (connector.PeakExcessHeatPowerWatts is { } heat ? $", peak excess contact heating {heat}." : ".")));

            #endregion

            return new() {
                Status = outcome, Binding = binding, Schema = "valid", Signature = layer.Signature, Signer = layer.Signer,
                ContentBasis = authenticated ? "authenticated" : "unauthenticated", Trusted = authenticated && outcome == "verified",
                SHA256 = digest, CertificateId = core.UniqueIdentifier, SchemaVersion = certificate.SchemaVersion,
                LaboratoryName = Texts(admin.CalibrationLaboratory.Contact.Name).FirstOrDefault(),
                LaboratoryCode = laboratory,
                BeginPerformanceDate = Day(core.BeginPerformanceDate), EndPerformanceDate = Day(performed), ValidUntilDate = until is { } day ? Day(day) : null,
                SignatureAlgorithms = layer.Algorithms ?? [], IsHybridProtected = layer.Hybrid, IsQuantumResistant = layer.QuantumResistant,
                MatchedItemIdentifications = matchedIds, MatchedModel = models.FirstOrDefault(), MatchedFirmwareVersions = firmwares,
                CalibratedRanges = profile.Ranges, RangeViolations = violations, UncertaintyConsistent = consistent,
                ChargeCalibration = profile.ChargeCalibration, DischargeCalibration = profile.DischargeCalibration,
                V2GRoundTripBiasPercent = profile.RoundTripBiasPercent, CableResistance = profile.Cable, ConnectorCheck = connector, Findings = findings
            };

        }
        finally { foreach (var key in keys) key.Dispose(); }

    }

    #endregion

    #region Helpers

    private static String? NormalizeHash(String text) => HashText().Match(text.Trim()) is { Success: true } match ? match.Groups[1].Value.ToLowerInvariant() : null;

    private static String Day(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static IReadOnlyList<DCCItem> Flatten(DCCItemList list)
        => [ .. list.Items.SelectMany(item => new[] { item }.Concat(item.SubItems is { } sub ? Flatten(sub) : [])) ];

    // Years and months first, clamped to the end of the month, then days.
    private static DateOnly? AddPeriod(DateOnly date, String period)
    {
        var match = Period().Match(period.Trim());
        if (!match.Success || !match.Groups.Values.Skip(1).Any(group => group.Success)) return null;
        Int32 Part(Int32 index) => match.Groups[index].Success ? Int32.Parse(match.Groups[index].Value, CultureInfo.InvariantCulture) : 0;
        try { return date.AddMonths(checked(Part(1)*12 + Part(2))).AddDays(Part(3)); }
        catch (Exception exception) when (exception is ArgumentOutOfRangeException or OverflowException) { return null; }
    }

    private static ExactDecimal? StandardPercent(String text)
    {
        var trimmed = text.Trim();
        var parsed  = EVMetrologicalCBOR.ParseMetrologicalMeasurement(trimmed);
        var stated  = parsed is not null ? UncertaintyOf(parsed.MetrologicalValue)?.Standard : null;
        if (PlainPercent().Match(trimmed) is { Success: true } plain) return stated ?? Number(plain.Groups[1].Value);
        return parsed?.UnitSymbol == "%" ? stated ?? parsed.MagnitudeBase.Abs() : null;
    }

    private static DCCConnectorCheck? Degradation(DCCCableResistance cable, DCCObservedTelemetry? telemetry, (Int64 Begin, Int64 End)? interval)
    {
        if (telemetry?.LoopResistance is not { IsNegative: false } observed) return null;
        var difference = observed - Number(cable.ResistanceOhm);
        var variance   = Round(Square(Number(cable.StandardUncertaintyOhm)) + Square(telemetry.LoopResistanceUncertainty ?? 0));
        // Without division and root: difference > 0 and difference² > k²·(u_cal² + u_obs²)
        var degraded   = difference > 0 && Square(difference) > Round(Square(Number(cable.CoverageFactor))*variance);
        var excess     = difference > 0 ? difference : ExactDecimal.Zero;
        String? heat = null, loss = null;
        var currents   = telemetry.Currents.Select(current => current.Abs()).Where(current => !current.IsZero).ToArray();
        if (degraded && currents.Length > 0)
        {
            var peak = currents.Aggregate((a, b) => a > b ? a : b);
            heat = Clean(Round(Square(peak)*excess), 3)+" W";
            if (interval is { } time && time.End > time.Begin)
            {
                var mean   = Div(currents.Aggregate(ExactDecimal.Zero, (sum, current) => Round(sum+Square(current))), currents.Length);
                var joules = Round(Round(mean*excess) * new ExactDecimal(time.End-time.Begin, -3));
                loss = EVMetrologicalCBOR.FormatKWhAsMetrologicalText(Number(Clean(EnergyQuantities.JoulesToKWh(joules), 6)));
            }
        }
        return new(degraded ? "degraded" : "withinCalibratedBounds", cable.DisplayText,
                   observed < 1 ? Clean(observed*1000, 6)+" mΩ" : Clean(observed, 6)+" Ω", Clean(excess), heat, loss);
    }

    #endregion

}
