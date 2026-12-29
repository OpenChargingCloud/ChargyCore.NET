using cloud.charging.open.chargy.Crypto;
using System.Globalization;
using Newtonsoft.Json.Linq;
using org.GraphDefined.Vanaheimr.Illias;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;
using cloud.charging.open.chargy.EV;
using cloud.charging.open.chargy.Formats.OCMF;
using cloud.charging.open.chargy.IO;
using static cloud.charging.open.chargy.Audit.AuditEncoding;

namespace cloud.charging.open.chargy.Audit;

/// <summary>Immutable canonical verification report. Reading a report never marks it as freshly verified.</summary>
public sealed partial class VerificationReport
{
    private const String Prefix = "https://open.charging.cloud/contexts/ChargyVerificationReport/v";
    private readonly JObject value;
    /// <summary>The sessions a fresh report was computed from.</summary>
    internal IReadOnlyList<ChargingSession> Sessions { get; private init; } = [];
    private VerificationReport(JObject json, Boolean fresh)
    {
        // A null string in a JValue may retain type String until wire encoding.
        if (fresh) json = ChargyLib.ParseJSONWithoutDuplicateKeys(json.ToString(Newtonsoft.Json.Formatting.None));
        value = json;
        IsFresh = fresh;
        var context = (String?)json["@context"];
        if (context is null || !context.StartsWith(Prefix, StringComparison.Ordinal) ||
            context.Length != Prefix.Length + 1 || context[^1] is not (>= '1' and <= '7'))
            throw new InvalidDataException("Unknown report context");
        Version = context[^1] - '0';
        Validate("verification-report-v" + Version, json);
        if ((String?)json["createdAt"] is { } timestamp &&
            !DateTimeOffset.TryParseExact(timestamp, "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _))
            throw new InvalidDataException("Invalid report timestamp");
        if ((String?)json["importStatus"] != "record" && json["sessions"]!.Any())
            throw new InvalidDataException("Sessions without a record");
        foreach (var session in json["sessions"]!)
        {
            MeterTrustPolicy.ValidateSession(session);
            if (Version == 4 || (Version >= 5 && session["energyBalances"] is JObject))
            {
                var policy = json["policy"]!["energyBalance"]!.ToObject<BalancePolicy>()!;
                foreach (var direction in new[] { "charge","discharge" })
                {
                    var item = session["energyBalances"]![direction]!;
                    if ((item.Type == JTokenType.Null) != ((String?)session["dimensions"]!["evReconciliation"]![direction] == "not-evaluated"))
                        throw new InvalidDataException("Unexpected balance");
                    if (item is JObject balance) CheckBalance(balance,direction,policy);
                }
            }
            var counts = session["dimensions"]!["readings"]!;
            var actual = new Dictionary<String, Int32> { ["valid"] = 0, ["invalid"] = 0, ["notEvaluated"] = 0 };
            foreach (var reading in session["measurements"]!.SelectMany(m => m["readings"]!))
            {
                var status = (String?)reading["status"];
                if (reading["ocmf"] is JObject && (status != "ValidSignature" ||
                    (String?)session["context"] != "https://open.charging.cloud/contexts/SessionSignatureFormats/OCMFv1.0+json"))
                    throw new InvalidDataException("Unexpected OCMF evidence");
                actual[status switch {
                    "ValidSignature" or "ValidStartValue" or "ValidIntermediateValue" or "ValidStopValue" => "valid",
                    "InvalidSignature" or "InvalidStartValue" or "InvalidIntermediateValue" or "InvalidStopValue" => "invalid",
                    _ => "notEvaluated"
                }]++;
            }
            if (actual.Any(item => (Int32)counts[item.Key]! != item.Value))
                throw new InvalidDataException("Reading count mismatch");
        }
        if (Version >= 5) CheckPortable(json, Version);
        if (Digest(Json(json["policy"]!)) != (String?)json["policySha256"])
            throw new InvalidDataException("Policy digest mismatch");
    }

    private static void CheckBalance(JObject item, String direction, BalancePolicy policy)
    {
        var budget = item["budget"]!;
        var terms = budget["terms"]!.ToObject<BalanceTerm[]>()!;
        if (terms.Length > 0)
        {
            if (item["interval"] is not JObject interval ||
                !DateTimeOffset.TryParse((String?)interval["begin"],CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var begin) ||
                !DateTimeOffset.TryParse((String?)interval["end"],CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var end) ||
                begin >= end) throw new InvalidDataException("Invalid interval");
            var expected = new List<(String Id,String Sign)>();
            void Register(String name, Boolean positive)
            {
                expected.Add((name+".begin",positive ? "-" : "+"));
                expected.Add((name+".end",positive ? "+" : "-"));
            }
            Register("station",direction == "charge");
            Register("vehicle",direction == "discharge");
            if (terms.Any(t => t.Id == "alignment")) expected.Add(("alignment","+"));
            // Loss estimates are unsigned and never enter a budget. A BMS balance always
            // needs an OBC loss, so it has no terms at all.
            if (item["auxiliaryMeterId"]!.Type != JTokenType.Null)
                throw new InvalidDataException("Invalid balance interval or register count");
            if (!expected.SequenceEqual(terms.Select(t => (t.Id,t.Sign)))) throw new InvalidDataException("Invalid balance terms");
            foreach (var t in terms)
            {
                var original = t.Id switch {
                    "alignment" => new BalanceTerm("alignment","+","0 J",policy.AlignmentUncertainty),
                    // No station meter signature covers an uncertainty, so a report may not claim one.
                    "station.begin" or "station.end" => new BalanceTerm(t.Id,t.Sign,t.Energy,null,"1",null),
                    _ => EV.MeasurementUncertainty.FromSource(t.Id,t.Sign,t.Source ?? "")
                };
                if (original != t) throw new InvalidDataException("Invalid balance source");
            }
        }
        var actual = EV.MeasurementUncertainty.CalculateEnergyBalance(terms,policy);
        if (!Json(EV.MeasurementUncertainty.Json(actual)).SequenceEqual(Json(budget)))
            throw new InvalidDataException("Inconsistent energy budget");
    }

    /// <summary>The name of ChargyCore.TS, its npm package name, in <c>software.name</c> of its reports.</summary>
    public const String ChargyCoreTSName = "@open-charging-cloud/chargy-core";
    /// <summary>The name this port records in <c>software.name</c> of its reports, package identities and endorsements.</summary>
    public const String SoftwareName = "ChargyCore.NET";
    /// <summary>The name of ChargyCore.RS, the independent Rust port, in <c>software.name</c> of its reports.</summary>
    public const String ChargyCoreRSName = "ChargyCore.RS";
    /// <summary>
    /// The version of this port, its own SemVer and not upstream's (PORTING_PLAN.md §8). Which upstream version it
    /// follows is stated in CHANGELOG.md.
    /// </summary>
    public const String SoftwareVersion = "0.1.0";
    /// <summary>
    /// The implementations that may name themselves in <c>software.name</c> of a report, as ChargyCore.TS
    /// <c>verificationImplementations</c>. Reports of different implementations compare by findings, which ignore software.
    /// </summary>
    public static readonly IReadOnlyList<String> Implementations = [ChargyCoreTSName, SoftwareName, ChargyCoreRSName];

    /// <summary>Report schema version.</summary>
    public Int32 Version { get; }
    /// <summary>True only for a report computed from original bytes in this process.</summary>
    public Boolean IsFresh { get; }
    /// <summary>Owned JSON copy.</summary>
    public JObject ToJSON() => (JObject)value.DeepClone();
    /// <summary>Canonical UTF-8 bytes.</summary>
    public Byte[] Serialize() => Json(value);
    /// <summary>SHA-256 of the producer-specific canonical report.</summary>
    public String Sha256 => Digest(Serialize());
    /// <summary>Energy fields are encoded as metrological quantities.</summary>
    public Byte[] ToMcbor() => Mcbor(value);
    /// <summary>Read strict canonical JSON and check the bundled target schema and policy digest.</summary>
    public static VerificationReport Read(Byte[] bytes) => new(Parse(bytes), false);
    /// <summary>Read canonical CBOR and reject incorrect tags by exact re-encoding.</summary>
    public static VerificationReport FromMcbor(Byte[] bytes)
    {
        var report = new VerificationReport((JObject)Decode(CBORValue.Parse(bytes)), false);
        if (!report.ToMcbor().SequenceEqual(bytes)) throw new InvalidDataException("Non-canonical report CBOR");
        return report;
    }

    /// <summary>Compare the complete verification content except for software identity.</summary>
    public Boolean EquivalentTo(VerificationReport other)
    {
        var a = ToJSON();
        var b = other.ToJSON();
        a.Remove("software");
        b.Remove("software");
        return Json(a).SequenceEqual(Json(b));
    }

    /// <summary>
    /// Perform an offline verification with caller-selected rules and no trust inferred from stored results.
    /// The report version follows from the options and the record. <paramref name="reportVersion"/> 7 asks for the audit
    /// profile instead: it additionally names the sources and packages of this build, the configured trust and the
    /// origin of the billing data. No other version can be asked for.
    /// </summary>
    public static Task<VerificationReport> Create(IEnumerable<FileInfo> inputs, ValidationRules rules,
                                                   DateTimeOffset? createdAt = null, BalancePolicy? balance = null, MeterTrustPolicy? trust = null,
                                                   DCCTrustPolicy? dccTrust = null, Int32? reportVersion = null,
                                                   IReadOnlyList<DocumentPublicKey>? evPublicKeys = null)
        => CreateCore(inputs, rules, createdAt, balance, trust, null, evPublicKeys, dccTrust, AuditProfile(reportVersion));

    internal static Int32? AuditProfile(Int32? reportVersion)
        => reportVersion is null or 7 ? reportVersion
               : throw new NotSupportedException("Unsupported report profile: only version 7 can be asked for");

    /// <summary>The canonical JSON form of caller-selected EV pins, as ChargyCore.TS archives them.</summary>
    internal static JArray EVPinsJSON(IEnumerable<DocumentPublicKey> keys) => new(keys.Select(k => {
        var json = new JObject();
        if (k.Id is not null) json["id"] = k.Id;
        if (k.Subject is not null) json["subject"] = k.Subject;
        if (k.Source is not null) json["source"] = k.Source;
        if (k.EnergyMeterIds is not null) json["energyMeterIds"] = new JArray(k.EnergyMeterIds);
        if (k.CertificateRole is not null) json["certificateRole"] = k.CertificateRole;
        json["algorithm"] = k.Algorithm;
        json["encodings"] = new JArray(k.Encodings);
        json["value"] = k.Value;
        json["keyUsage"] = new JArray(k.KeyUsage);
        return json;
    }));

    /// <summary>
    /// The EV pins of an archived policy. Every member of a pin decides about trust, so an unknown one, or one
    /// of the wrong type, is refused.
    /// </summary>
    internal static IReadOnlyList<DocumentPublicKey> EVPinsFromJSON(JToken archived)
    {
        static Exception Invalid() => new InvalidDataException("Invalid archived VEP policy");
        static String Text(JToken? value) => value?.Type == JTokenType.String ? (String) value! : throw Invalid();
        static String? Optional(JObject json, String name) => json.TryGetValue(name, out var value) ? Text(value) : null;
        static String[] Texts(JToken? value) => value is JArray list ? [ .. list.Select(Text) ] : throw Invalid();
        return (archived as JArray ?? throw Invalid()).Select(entry => {
            if (entry is not JObject json || json.Properties().Any(p => p.Name is not ("id" or "subject" or "source" or "energyMeterIds" or
                                                                                       "certificateRole" or "algorithm" or "encodings" or
                                                                                       "value" or "keyUsage")))
                throw Invalid();
            return new DocumentPublicKey(Text(json["algorithm"]), Texts(json["encodings"]), Text(json["value"]), Texts(json["keyUsage"])) {
                Id = Optional(json, "id"), Subject = Optional(json, "subject"), Source = Optional(json, "source"),
                CertificateRole = Optional(json, "certificateRole"),
                EnergyMeterIds = json.TryGetValue("energyMeterIds", out var meters) ? Texts(meters) : null
            };
        }).ToArray();
    }

    /// <summary>
    /// The observer receives the same live sessions, and their proof checks, that the fresh report describes.
    /// The report version follows from what the caller asks for and what the record contains, as in ChargyCore.TS.
    /// A replay names the archived version, so that a report from before v5 does not suddenly mention certificates.
    /// A v7 report states the digest of the archived policy: <paramref name="configuration"/> when the caller has it, or else
    /// that of the same options in an evidence package.
    /// </summary>
    internal static async Task<VerificationReport> CreateCore(IEnumerable<FileInfo> inputs, ValidationRules rules, DateTimeOffset? createdAt,
                                                              BalancePolicy? balance, MeterTrustPolicy? trust,
                                                              Action<IReadOnlyList<SignatureHistory.Source>>? observe,
                                                              IReadOnlyList<DocumentPublicKey>? evPublicKeys, DCCTrustPolicy? dccTrust = null,
                                                              Int32? target = null, Boolean calibrated = false, Byte[]? configuration = null)
    {
        var audit = target == 7;
        // Upstream has no such report either: v7 always has a certificate section.
        if (audit && dccTrust?.IsDisabled == true)
            throw new NotSupportedException("A v7 report cannot leave out calibration certificates");
        var archivedRules = rules;
        var archivedBalance = balance;
        trust = trust?.Snapshot();
        balance = (balance ?? rules.EnergyBalance)?.ToJSON().ToObject<BalancePolicy>();
        rules = new ValidationRules(rules.TotalEnergy, balance);
        if (dccTrust is { IsDisabled: false }) dccTrust = DCCTrustPolicy.Parse(dccTrust.ToJSON());
        else if (dccTrust is not null || (target is < 5 && !calibrated)) dccTrust = DCCTrustPolicy.Disabled;
        var files = inputs.Select(f => new FileInfo(f.Name.Replace('\\','/').Split('/')[^1], f.Data.ToArray(), f.Type)).ToArray();
        var inventory = new JArray(files.Select(f => new JObject {
            ["name"] = f.Name, ["mediaType"] = f.Type, ["bytes"] = f.Data.Length, ["sha256"] = Digest(f.Data.ToArray())
        }));
        var i18n = I18NDictionary.Default();
        evPublicKeys = evPublicKeys?.ToArray();
        var profile = audit ? TrustProfile(Digest(configuration ?? VerificationEvidencePackage.PolicyBytes(archivedRules, archivedBalance, trust, evPublicKeys, dccTrust)),
                                           evPublicKeys, trust, dccTrust) : null;
        var verifier = new ContentFormatDetector(i18n, ChargeTransparencyFormats.All(i18n), new PDFAttachmentExtractor(), ValidationRules: rules, EVPublicKeys: evPublicKeys, DCCTrust: dccTrust);
        var result = await verifier.DetectAndConvertContentFormat(files).ConfigureAwait(false);
        var record = result as ChargeTransparencyRecord;
        var policy = new JObject {
            ["totalEnergy"] = rules.TotalEnergy is not { } rule ? null : new JObject {
                ["operator"] = rule.Operator.AsText(), ["threshold"] = rule.Threshold.ToString(CultureInfo.InvariantCulture),
                ["unit"] = rule.Unit, ["level"] = rule.Level.AsText()
            },
            ["evPublicKeysSha256"] = evPublicKeys is null ? null : Digest(Json(EVPinsJSON(evPublicKeys)))
        };
        if (profile is not null) policy["trust"] = profile;
        if (trust is not null) policy["meterKeyTrustSha256"] = Digest(Json(trust.Policy()));
        if (balance is not null) policy["energyBalance"] = balance.ToJSON();
        var dccVersion = dccTrust?.IsDisabled == true ? 0 : target == 5 && dccTrust is not null ? 5 :
                         calibrated || audit || dccTrust is not null ||
                         record?.ChargingSessions.Any(s => s.EVVerificationResult?.DCCVerification is not null) == true ? 6 : 0;
        if (dccVersion > 0) policy["dccTrustSha256"] = Digest(Json((dccTrust ?? DCCTrustPolicy.Empty).ToJSON()));
        var sessions = record?.ChargingSessions.Select(s => (Session: s, JSON: Session(s,balance,dccVersion,trust,trust?.Verifier is null ? null :
            record.Originals.SingleOrDefault(o => o.Sessions.Any(x => ReferenceEquals(s,x)))))).ToArray() ?? [];
        var software = new JObject { ["name"] = SoftwareName, ["version"] = SoftwareVersion };
        if (audit)
        {
            foreach (var (session, description) in sessions) description["costEvidence"] = CostEvidence(session);
            software["components"] = VerificationInventory.Build.Components(sessions.Select(s => s.Session.VerifiedBy));
        }
        var json = new JObject {
            ["@context"] = Prefix + (audit ? "7" : dccVersion > 0 ? dccVersion.ToString(CultureInfo.InvariantCulture) : balance is not null ? "4" : trust is null ? "1" : trust.Verifier is null ? "2" : "3"),
            ["software"] = software,
            ["createdAt"] = createdAt?.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
            ["inputs"] = inventory, ["policy"] = policy, ["policySha256"] = Digest(Json(policy)),
            ["recordId"] = record?.Id, ["importStatus"] = record is not null ? "record" :
                result is SessionCryptoResult { IsUnrecognized: false } invalid ? invalid.Status.AsText() : "unsupported",
            ["recordWarningCount"] = record?.Warnings.Count ?? 0, ["recordErrorCount"] = record?.Errors.Count ?? 0,
            ["invalidDataSetCount"] = record?.InvalidDataSets.Count ?? 0,
            ["sessions"] = new JArray(sessions.Select(s => s.JSON))
        };
        var report = new VerificationReport(json, true) { Sessions = sessions.Select(s => s.Session).ToArray() };
        observe?.Invoke(sessions.Select(s => new SignatureHistory.Source(s.Session, s.JSON["dimensions"]?["proofChecks"] as JArray)).ToArray());
        return report;
    }

    /// <summary>Recompute from independent original inputs with the original creation time.</summary>
    public async Task<Boolean> Reproduce(IEnumerable<FileInfo> inputs, ValidationRules rules, BalancePolicy? balance = null, MeterTrustPolicy? trust = null,
                                         DCCTrustPolicy? dccTrust = null)
        => await Reproduce(inputs, rules, balance, trust, dccTrust, null, null).ConfigureAwait(false);

    internal async Task<Boolean> Reproduce(IEnumerable<FileInfo> inputs, ValidationRules rules, BalancePolicy? balance, MeterTrustPolicy? trust,
                                           DCCTrustPolicy? dccTrust, IReadOnlyList<DocumentPublicKey>? evPublicKeys, Byte[]? configuration)
        => EquivalentTo(await CreateCore(inputs, rules, (String?)value["createdAt"] is { } t
            ? DateTimeOffset.Parse(t, CultureInfo.InvariantCulture) : null,balance,trust,null,evPublicKeys,dccTrust,Version,
              configuration: configuration).ConfigureAwait(false));

    private static JObject Session(ChargingSession session, BalancePolicy? balance, Int32 dccVersion, MeterTrustPolicy? trust, RecordOriginal? original)
    {
        var dim = session.Dimensions ?? throw new InvalidOperationException("Missing verification");
        var context = session.JSONLDContext.Count == 1 ? session.JSONLDContext[0] : null;
        var measurements = new JArray();
        foreach (var (i, m) in session.Measurements.Index())
        {
            var json = m.SourceJSON ?? m.ToJSON();
            var register = dim.Registers.SingleOrDefault(r => r.Index == i);
            var readings = new JArray();
            for (var j = 0; j < m.Values.Count; j++)
            {
                var reading = m.Values[j];
                var energy = register is null ? null : EnergyQuantities.StationReadingEnergy(
                    new JObject { ["@context"] = context }, json, reading.Shown);
                var errors = new JArray(reading.Result?.Errors.Select(e => e.Code).OfType<String>() ?? []);
                if (energy?.Issue is { } issue) errors.Add(issue);
                JObject? ocmf = null;
                if ((reading as OCMFMeasurementValue ?? reading.ReverifiedOCMF) is { } v && reading.Result?.Status == VerificationResult.ValidSignature)
                {
                    var doc = v.Document;
                    ocmf = new JObject {
                        ["documentSha256"] = Digest(System.Text.Encoding.UTF8.GetBytes(doc.Raw)),
                        ["payloadSha256"] = Digest(System.Text.Encoding.UTF8.GetBytes(doc.RawPayload)),
                        ["signatureAlgorithm"] = doc.SignatureAlgorithmName ?? OCMFSignatureAlgorithm.Default.Name,
                        ["ecPointSha256"] = doc.PublicKeyX is { } x && doc.PublicKeyY is { } y ? Digest(Convert.FromHexString("04" + x + y)) : null
                    };
                }
                readings.Add(new JObject {
                    ["timestamp"] = reading.Timestamp, ["status"] = reading.Result?.Status.AsText(), ["errorCodes"] = errors,
                    ["energy"] = energy?.Joules is { } joules ? joules.ToFixed() + " J" : null, ["ocmf"] = ocmf
                });
            }
            measurements.Add(new JObject {
                ["meterId"] = m.EnergyMeterId, ["obis"] = m.OBIS, ["direction"] = register?.Direction,
                ["energyDelta"] = register?.Delta.Joules is { } delta ? delta.ToFixed() + " J" : null, ["readings"] = readings
            });
        }
        var result = session.VerificationResult!;
        var dimensions = new JObject {
            ["format"] = dim.Format, ["verifierStatus"] = dim.VerifierStatus.AsText(), ["signatureScope"] = dim.SignatureScope,
            ["signature"] = dim.Signature, ["publicKey"] = dim.PublicKey, ["keyTrust"] = dim.KeyTrust,
            ["timestampOrder"] = dim.TimestampOrder, ["completeness"] = dim.Completeness,
            ["totalEnergyPlausibility"] = dim.TotalEnergyPlausibility, ["ev"] = dim.EV?.AsText() ?? "not-evaluated",
            ["evReconciliation"] = new JObject { ["charge"] = dim.Charge, ["discharge"] = dim.Discharge },
            ["readings"] = new JObject {
                ["valid"] = dim.Readings.Count(r => r.Outcome == "valid"), ["invalid"] = dim.Readings.Count(r => r.Outcome == "invalid"),
                ["notEvaluated"] = dim.Readings.Count(r => r.Outcome == "not-evaluated")
            }
        };
        trust?.Apply(session,dimensions,original);
        var output = new JObject {
            ["id"] = session.Id, ["context"] = context, ["evseId"] = session.EVSEId, ["status"] = result.Status.AsText(),
            ["dimensions"] = dimensions, ["errorCodes"] = new JArray(result.Errors.Select(e => e.Code).OfType<String>()),
            ["evFindingCodes"] = new JArray(session.EVVerificationResult is { } ev ? EVMeasurementVerification.BuildEVSessionDetailSummary(ev).FindingCodes : []),
            ["measurements"] = measurements
        };
        if (dim.VerifierStatus == SessionVerificationResult.ValidSignature)
        {
            var issues = dim.Registers.Where(r => r.Direction == "charge" && r.Decision.Result == "not-evaluated")
                .Select(r => r.Decision.Reason).Distinct();
            foreach (var issue in issues) ((JArray)output["errorCodes"]!).Add(issue);
        }
        if (balance is not null)
        {
            var reconciliation = session.EVVerificationResult?.ReconciliationResult;
            output["energyBalances"] = new JObject {
                ["charge"] = reconciliation?.Charge?.Metrology(balance),
                ["discharge"] = reconciliation?.Discharge?.Metrology(balance)
            };
        }
        if (dccVersion > 0) output["dccVerification"] = Certificates(session, balance, dccVersion);
        return output;
    }

    // The certificate section since v5. v7 states it as v6 does.
    private static JObject Certificates(ChargingSession session, BalancePolicy? balance, Int32 version)
    {
        static JArray Codes(IEnumerable<EVFinding> findings) => new(findings.Select(f => f.Code).Distinct(StringComparer.Ordinal));
        static JObject? Direction(DCCDirectionalCalibration? calibration) => calibration is null ? null : new JObject {
            ["relativePercent"] = calibration.RelativePercent, ["absoluteEnergyJoules"] = calibration.AbsoluteEnergyJoules,
            ["coverageFactor"] = calibration.CoverageFactor, ["systematicBiasPercent"] = calibration.SystematicBiasPercent
        };
        JObject Meter(String role, String id, DCCMeterVerification meter)
        {
            var json = meter.ToJSON();
            json.Remove("findings");
            json.Remove("calibratedRanges");
            json.Remove("connectorCheck");
            if (version < 6)
                foreach (var name in new[] { "binding", "schema", "signature", "signer", "contentBasis" }) json.Remove(name);
            json["meterId"] = id;
            json["role"] = role;
            json["chargeCalibration"] = Direction(meter.ChargeCalibration);
            json["dischargeCalibration"] = Direction(meter.DischargeCalibration);
            json["v2gRoundTripBiasPercent"] = meter.V2GRoundTripBiasPercent;
            json["cableResistance"] = meter.CableResistance?.ToJSON();
            json["findingCodes"] = Codes(meter.Findings);
            return json;
        }
        var dcc = session.EVVerificationResult?.DCCVerification;
        var stations = dcc?.StationMeters.OrderBy(m => m.Key, StringComparer.InvariantCulture).ToArray() ?? [];
        var vehicles = dcc?.EVMeters.OrderBy(m => m.Key, StringComparer.InvariantCulture).ToArray() ?? [];
        var declared = session.SourceJSON?["evReconciliation"] as JObject;
        JObject? Balance(DCCEnergyBalance? item, EVDirectionReconciliationVerification? reconciliation)
        {
            if (item is null) return null;
            var metrology = balance is null ? null : reconciliation?.Metrology(balance);
            return new JObject {
                ["direction"] = item.Direction,
                ["stationMeterId"] = (String?)metrology?["stationMeterId"] ?? (String?)declared?["stationEnergyMeterId"] ?? stations.FirstOrDefault().Key,
                ["vehicleMeterId"] = (String?)metrology?["vehicleMeterId"] ?? (String?)declared?["evPrimaryEnergyMeterId"] ?? vehicles.FirstOrDefault().Key,
                ["stationDCCTrusted"] = item.StationDCC?.Trusted == true, ["vehicleDCCTrusted"] = item.VehicleDCC?.Trusted == true,
                ["budget"] = EV.MeasurementUncertainty.Json(item.Budget),
                ["estimatedStationSystematicBiasKWh"] = item.EstimatedStationSystematicBiasKWh,
                ["biasCorrectedResidualKWh"] = item.BiasCorrectedResidualKWh, ["findingCodes"] = Codes(item.Findings)
            };
        }
        var reconciled = session.EVVerificationResult?.ReconciliationResult;
        var json = new JObject {
            ["status"] = dcc?.Status ?? "not-evaluated",
            ["meters"] = new JArray(stations.Select(m => Meter("station", m.Key, m.Value)).Concat(vehicles.Select(m => Meter("vehicle", m.Key, m.Value)))),
            ["balances"] = new JObject {
                ["charge"] = Balance(dcc?.ChargeBalance, reconciled?.Charge), ["discharge"] = Balance(dcc?.DischargeBalance, reconciled?.Discharge)
            },
            ["connectorCheck"] = dcc?.ConnectorCheck is not { } check ? null : new JObject {
                ["status"] = check.Status, ["calibratedResistance"] = check.CalibratedResistance, ["observedResistance"] = check.ObservedResistance,
                ["excessResistanceOhm"] = check.ExcessResistanceOhm, ["peakExcessHeatPowerWatts"] = check.PeakExcessHeatPowerWatts,
                ["estimatedUncompensatedLossKWh"] = check.EstimatedUncompensatedLossKWh
            },
            ["findingCodes"] = Codes(dcc?.Findings ?? [])
        };
        if (version >= 6) json["declaredMeters"] = new JArray(dcc?.DeclaredMeters.Select(m => m.ToJSON()) ?? []);
        return json;
    }
}
