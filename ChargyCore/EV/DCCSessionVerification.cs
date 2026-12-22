using Newtonsoft.Json.Linq;

using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

using static cloud.charging.open.chargy.EV.DCCMetrologicalProfile;
using static cloud.charging.open.chargy.EV.EVMetrologicalCBOR;

namespace cloud.charging.open.chargy.EV;

// The calibration certificates of a whole charging session, and the energy balances they support.
public static partial class DCCVerification
{

    #region Meters of the session

    /// <summary>The meters by identification; the first one wins.</summary>
    private static Dictionary<String, JObject> Index(IEnumerable<JObject> meters)
    {
        var map = new Dictionary<String, JObject>(StringComparer.Ordinal);
        foreach (var meter in meters)
            if (EVJSON.Str(meter["@id"]) is { } id) map.TryAdd(id, meter);
        return map;
    }

    private static Dictionary<String, JObject> StationMetersIn(JObject document)
    {
        static IEnumerable<JObject> Each(IEnumerable<JObject> parents, String name) => parents.SelectMany(parent => EVJSON.Objects(parent[name]));
        var pools    = Each(EVJSON.Objects(document["chargingStationOperators"]), "chargingPools").Concat(EVJSON.Objects(document["chargingPools"]));
        var stations = Each(pools, "chargingStations").Concat(EVJSON.Objects(document["chargingStations"]));
        return Index(stations.SelectMany(station => EVJSON.Objects(station["energyMeters"]).Concat(Each(EVJSON.Objects(station["EVSEs"]), "energyMeters"))).
                         Concat(EVJSON.Objects(document["energyMeters"])));
    }

    private static Dictionary<String, JObject> EVMetersIn(JObject document, JObject session)
        => Index(EVJSON.Objects(document["electricVehicles"]).
                     Where     (vehicle => session["electricVehicleId"] is not { } id || EVJSON.StrictEquals(vehicle["@id"], id)).
                     SelectMany(vehicle => EVJSON.Objects(vehicle["energyMeters"])));

    /// <summary>The meters the session measured with, in the order they appear.</summary>
    private static String[] MeterIds(JObject session, String measurements, params String[] references)
        => [ .. EVJSON.Objects(session[measurements]).Select(series => EVJSON.Str(series["energyMeterId"])).Where(id => !String.IsNullOrWhiteSpace(id)).
                    Concat(references.Select(name => EVJSON.Str((session["evReconciliation"] as JObject)?[name]))).
                    OfType<String>().Distinct(StringComparer.Ordinal) ];

    private static String[] StationMeterIds(JObject session) => MeterIds(session, "measurements",   "stationEnergyMeterId");
    private static String[] EVMeterIds     (JObject session) => MeterIds(session, "evMeasurements", "evPrimaryEnergyMeterId", "evAuxiliaryEnergyMeterId");

    private static String? InlineXml(JObject? meter) => EVJSON.Str(meter?["dccXml"]) is { } xml && !String.IsNullOrWhiteSpace(xml) ? xml : null;

    /// <summary>
    /// Every calibration certificate the energy meters of a session refer to,
    /// whether or not anything about them is trusted or verified.
    /// </summary>
    /// <param name="Session">The charging session, as JSON.</param>
    /// <param name="Document">The charge transparency record it is part of, as JSON.</param>
    public static IReadOnlyList<DCCDeclaredMeter> DeclaredMeters(JObject Session, JObject Document)
    {
        static IEnumerable<DCCDeclaredMeter> Declared(String role, String[] ids, Dictionary<String, JObject> meters)
            => from   id in ids.Order(StringComparer.Ordinal)
               where  meters.ContainsKey(id)
               let    meter  = meters[id]
               let    inline = InlineXml(meter) is not null
               where  inline || !EVJSON.IsNullish(meter["dccHash"]) || !EVJSON.IsNullish(meter["dccUrl"])
               select new DCCDeclaredMeter(role, id, EVJSON.Str(meter["dccHash"]), EVJSON.Str(meter["dccUrl"]), inline);
        return [ .. Declared("station", StationMeterIds(Session), StationMetersIn(Document)),
                 .. Declared("vehicle", EVMeterIds(Session),      EVMetersIn(Document, Session)) ];
    }

    private static DCCDocument? Select(JObject? meter, String meterId, IReadOnlyList<DCCDocument> certificates)
    {
        if (InlineXml(meter) is { } xml) return DCCDocument.FromText(xml);
        if (EVJSON.Str(meter?["dccHash"]) is { } declared)
        {
            if (NormalizeHash(declared) is { } hash && certificates.FirstOrDefault(item => item.SHA256Hex == hash) is { } match) return match;
            // A single certificate that does not match is reported as a mismatch, not as missing.
            if (certificates.Count == 1) return certificates[0];
        }
        var candidates = new[] { meterId, EVJSON.Str(meter?["@id"]), EVJSON.Str((meter?["hardware"] as JObject)?["serialNumber"]) }.
                             Select(id => id?.Trim() ?? "").Where(id => id.Length > 0).ToHashSet(StringComparer.Ordinal);
        return certificates.FirstOrDefault(item => TryParse(item)?.AdministrativeData.Items is { } items &&
                                                   (items.Identifications ?? []).Concat(Flatten(items).SelectMany(part => part.Identifications)).
                                                       Any(id => candidates.Contains(id.Value.Trim())));
    }

    #endregion

    #region Observations

    private static DCCObservedTelemetry Telemetry(JObject session)
    {
        List<ExactDecimal> currents = [], voltages = [], powers = [], temperatures = [];
        static ParsedMetrologicalMeasurement? Parse(JToken? text, params UnitOfMeasure[] units)
            => ParseMetrologicalMeasurement(EVJSON.Str(text)) is { } parsed && units.Any(unit => unit.Numeric == parsed.UnitId) ? parsed : null;

        foreach (var series in EVJSON.Objects(session["evMeasurements"]))
            foreach (var entry in EVJSON.Objects(series["values"]))
            {
                var context = entry["contextTelemetry"] as JObject;
                if (Parse(context?["current"],            UnitOfMeasure.Ampere) is { } a) currents.Add(a.MagnitudeBase.Abs());
                if (Parse(context?["voltage"],            UnitOfMeasure.Volt)   is { } v) voltages.Add(v.MagnitudeBase);
                if (Parse(context?["batteryTemperature"], UnitOfMeasure.Kelvin, UnitOfMeasure.Celsius) is { } t)
                    temperatures.Add(t.UnitId == UnitOfMeasure.Celsius.Numeric ? t.MagnitudeBase+KelvinOffset : t.MagnitudeBase);
                if (EVJSON.Str(series["name"]) == "EV_POWER_ACTIVE" && Parse(entry["value"], UnitOfMeasure.Watt) is { } w)
                    powers.Add(w.MagnitudeBase.Abs());
            }

        var diagnostics = (session["evReconciliation"] as JObject)?["connectorDiagnostics"] as JObject;
        if (Parse(diagnostics?["maxCurrentObserved"], UnitOfMeasure.Ampere) is { } max) currents.Add(max.MagnitudeBase.Abs());
        var loop = Parse(diagnostics?["estimatedContactAndCableResistance"], UnitOfMeasure.Ohm);
        return new() {
            Currents = currents, Voltages = voltages, Powers = powers, Temperatures = temperatures, LoopResistance = loop?.MagnitudeBase,
            LoopResistanceUncertainty = loop is not null ? UncertaintyOf(loop.MetrologicalValue)?.Standard : null
        };
    }

    private static (Int64 Begin, Int64 End)? Interval(JObject session)
    {
        var times = new[] { session["begin"], session["end"] }.
                        Concat(new[] { "measurements", "evMeasurements" }.SelectMany(name => EVJSON.Objects(session[name])).
                                   SelectMany(series => EVJSON.Objects(series["values"])).Select(value => value["timestamp"])).
                        Select(time => EVJSON.ParseTimestampMs(EVJSON.Str(time))).OfType<Int64>().ToArray();
        return times.Length > 0 ? (times.Min(), times.Max()) : null;
    }

    /// <summary>What the last reading of each EV register claims about its uncertainty.</summary>
    private static List<(ExactDecimal, ExactDecimal)> DeclaredUncertainties(JObject session, String meterId)
    {
        var result = new List<(ExactDecimal, ExactDecimal)>();
        foreach (var series in EVJSON.Objects(session["evMeasurements"]).Where(series => EVJSON.Str(series["energyMeterId"]) == meterId))
        {
            if (series["values"] is not JArray { Count: >= 2 } values) continue;
            var last = EVJSON.Str((values[^1] as JObject)?["value"]);
            if (ParseMetrologicalEnergyToJoules(EVJSON.Str((values[0] as JObject)?["value"])) is { } begin &&
                ParseMetrologicalMeasurement(last) is { EnergyJoules: { } end } parsed && end > begin &&
                EnergyUncertaintyJoules(last) is { } uncertainty && parsed.MetrologicalValue.Uncertainty is { CoverageFactor: > 0 } stated)
                result.Add((EnergyQuantities.SubtractQuantities(end, begin), uncertainty.DividedBy(ExactDecimal.From(stated.CoverageFactor))));
        }
        return result;
    }

    #endregion

    #region EnergyBalance(...)

    private static BalanceTerm? CertifiedTerm(String id, String sign, ExactDecimal joules, DCCMeterVerification? certificate, Boolean charge)
        => certificate is { Trusted: true } && (charge ? certificate.ChargeCalibration : certificate.DischargeCalibration) is { } calibration &&
           (calibration.RelativePercent ?? calibration.AbsoluteEnergyJoules) is { } uncertainty
               ? new(id, sign, joules.ToFixed()+" J", uncertainty, calibration.CoverageFactor, "DCC:"+certificate.CertificateId)
               : null;

    /// <summary>
    /// The energy balance of one direction with the uncertainties of verified
    /// certificates. A certificate that is not trusted contributes none, which
    /// leaves the balance undecided. It never falls back to what the EV states itself.
    /// </summary>
    /// <param name="Direction">"charge" or "discharge".</param>
    /// <param name="StationDelta">The energy the station measured, in J.</param>
    /// <param name="VehicleDelta">The energy the EV measured, in J.</param>
    /// <param name="Policy">Tolerance, coverage factor and correlations.</param>
    /// <param name="StationDCC">The certificate of the station energy meter.</param>
    /// <param name="VehicleDCC">The certificate of the EV energy meter.</param>
    /// <param name="VehicleBegin">The first EV reading as text, for its own uncertainty when there is no certificate at all.</param>
    /// <param name="VehicleEnd">The last EV reading as text.</param>
    /// <param name="IncludeAlignment">Whether the policy's alignment uncertainty is part of the budget.</param>
    /// <param name="StationMeterId">The station energy meter.</param>
    /// <param name="VehicleMeterId">The EV energy meter.</param>
    public static DCCEnergyBalance EnergyBalance(String Direction, ExactDecimal StationDelta, ExactDecimal VehicleDelta, BalancePolicy Policy,
                                                 DCCMeterVerification? StationDCC = null, DCCMeterVerification? VehicleDCC = null,
                                                 String? VehicleBegin = null, String? VehicleEnd = null, Boolean IncludeAlignment = false,
                                                 String? StationMeterId = null, String? VehicleMeterId = null)
    {

        var charge   = Direction == "charge";
        var findings = new List<EVFinding>();
        var (stationSign, vehicleSign) = charge ? ("+", "-") : ("-", "+");

        static BalanceTerm Unknown(String id, String sign, ExactDecimal joules) => new(id, sign, joules.ToFixed()+" J", null);

        var terms = new List<BalanceTerm> {
            CertifiedTerm("station.delta", stationSign, StationDelta, StationDCC, charge) ?? Unknown("station.delta", stationSign, StationDelta)
        };

        if (CertifiedTerm("vehicle.delta", vehicleSign, VehicleDelta, VehicleDCC, charge) is { } certified)
            terms.Add(certified);
        else if (VehicleDCC is not { Trusted: false } &&
                 ParseMetrologicalEnergyToJoules(VehicleBegin).HasValue && ParseMetrologicalEnergyToJoules(VehicleEnd).HasValue)
        {
            terms.Add(MeasurementUncertainty.FromSource("vehicle.begin", stationSign, VehicleBegin!));
            terms.Add(MeasurementUncertainty.FromSource("vehicle.end",   vehicleSign, VehicleEnd!));
        }
        else
            terms.Add(Unknown("vehicle.delta", vehicleSign, VehicleDelta));

        if (IncludeAlignment)
            terms.Add(new("alignment", "+", "0 J", Policy.AlignmentUncertainty));

        var budget = MeasurementUncertainty.CalculateEnergyBalance(terms, Policy);

        #region The certified systematic error of the station

        String? bias = null, corrected = null;
        if (StationDCC is { Trusted: true } && (charge ? StationDCC.ChargeCalibration : StationDCC.DischargeCalibration)?.SystematicBiasPercent is { } text)
        {
            // indicated = true * (1 + bias), so indicated - true = indicated * bias / (100 + bias)
            var percent = Percent(text);
            if (Hundred+percent > 0)
            {
                var joules   = Number(Clean(Div(Round(StationDelta*percent), Hundred+percent), 6));
                var residual = charge ? EnergyQuantities.SubtractQuantities(StationDelta, VehicleDelta) : EnergyQuantities.SubtractQuantities(VehicleDelta, StationDelta);
                bias         = FormatKWhAsMetrologicalText(EnergyQuantities.JoulesToKWh(joules));
                corrected    = FormatKWhAsMetrologicalText(EnergyQuantities.JoulesToKWh(EnergyQuantities.SubtractQuantities(residual, charge ? joules : -joules)));
                if (!percent.IsZero)
                    findings.Add(EVFinding.Info("DCC_SYSTEMATIC_BIAS_PRESENT",
                                                $"Station DCC documents a {text} systematic {Direction} error ({bias} over the session)."));
            }
        }

        #endregion

        if (budget.Decision == "nonConforming")
            findings.Add(EVFinding.Warning("DCC_BALANCE_NON_CONFORMING",
                $"DCC-authenticated GUM energy balance proved non-conformance ({budget.Reason}): residual={budget.Residual ?? "n/a"}, U={budget.ExpandedUncertainty ?? "n/a"}."));

        return new(Direction, StationMeterId, VehicleMeterId, StationDCC, VehicleDCC, budget, bias, corrected,
                   StationDCC?.ConnectorCheck ?? VehicleDCC?.ConnectorCheck, findings);

    }

    private static DCCEnergyBalance? EnergyBalance(String direction, JObject session, BalancePolicy policy,
                                                   Dictionary<String, DCCMeterVerification> stationMeters, Dictionary<String, DCCMeterVerification> evMeters)
    {
        var model    = session["evReconciliation"] as JObject;
        var stations = EVJSON.Objects(session["measurements"]).
                           Where(series => (model is null || EVJSON.StrictEquals(series["energyMeterId"], model["stationEnergyMeterId"])) &&
                                           EnergyQuantities.StationEnergyDirection(series) == direction).ToArray();
        var vehicles = EVJSON.Objects(session["evMeasurements"]).
                           Where(series => EVJSON.Str(series["direction"]) == direction && EVJSON.Str(series["valueType"]) != "gauge" &&
                                           EVJSON.Str(series["name"]) != "EV_POWER_ACTIVE" &&
                                           ParseMetrologicalEnergyToJoules(Reading(series, 0)).HasValue &&
                                           (model is null || EVJSON.StrictEquals(series["energyMeterId"], model["evPrimaryEnergyMeterId"]))).ToArray();
        static String? Reading(JObject series, Int32 index)
            => series["values"] is JArray { Count: > 0 } values ? EVJSON.Str((values[index < 0 ? values.Count+index : index] as JObject)?["value"]) : null;

        // Anywhere behind the inlet there are losses no certificate covers.
        if (stations.Length != 1 || vehicles.Length != 1 || EVJSON.Str(vehicles[0]["measuringPoint"]) is not ("referenceMeter" or "inlet") ||
            vehicles[0]["values"] is not JArray { Count: >= 2 } ||
            EnergyQuantities.StationDeltaEnergy(session, stations[0]).Joules is not { } stationDelta ||
            ParseMetrologicalEnergyToJoules(Reading(vehicles[0],  0)) is not { } begin ||
            ParseMetrologicalEnergyToJoules(Reading(vehicles[0], -1)) is not { } end || end < begin)
            return null;

        var (stationId, vehicleId) = (EVJSON.Str(stations[0]["energyMeterId"]) ?? "", EVJSON.Str(vehicles[0]["energyMeterId"]) ?? "");
        var stationDCC = stationMeters.GetValueOrDefault(stationId);
        var vehicleDCC = evMeters.     GetValueOrDefault(vehicleId);
        return stationDCC is null && vehicleDCC is null
                   ? null
                   : EnergyBalance(direction, stationDelta, EnergyQuantities.SubtractQuantities(end, begin), policy, stationDCC, vehicleDCC,
                                   Reading(vehicles[0], 0), Reading(vehicles[0], -1), false, stationId, vehicleId);
    }

    #endregion

    #region VerifySession(Session, Document, Policy, Balance = null)

    /// <summary>
    /// Verify every calibration certificate of the station and EV energy meters
    /// of a charging session against its operating values, and evaluate the
    /// energy balances they support.
    /// </summary>
    /// <param name="Session">The charging session, as JSON.</param>
    /// <param name="Document">The charge transparency record it is part of, as JSON.</param>
    /// <param name="Policy">What the caller trusts.</param>
    /// <param name="Balance">How to decide an energy balance; null to evaluate none.</param>
    public static SessionDCCVerification VerifySession(JObject Session, JObject Document, DCCTrustPolicy Policy, BalancePolicy? Balance = null)
    {

        var declared      = DeclaredMeters(Session, Document);
        var certificates  = Policy.Certificates ?? [];
        var stationMeters = new Dictionary<String, DCCMeterVerification>(StringComparer.Ordinal);
        var evMeters      = new Dictionary<String, DCCMeterVerification>(StringComparer.Ordinal);
        var findings      = new List<EVFinding>();

        if (declared.Count > 0 || certificates.Count > 0)
        {
            var telemetry = Telemetry(Session);
            var interval  = Interval (Session);

            void Meters(String[] ids, Dictionary<String, JObject> meters, Dictionary<String, DCCMeterVerification> results, Boolean vehicle)
            {
                foreach (var id in ids)
                {
                    var meter    = meters.GetValueOrDefault(id);
                    var document = Select(meter, id, certificates);
                    if (document is null && EVJSON.IsNullish(meter?["dccHash"]) && EVJSON.IsNullish(meter?["dccUrl"])) continue;
                    results[id] = Verify(document, Policy, new() {
                        Meter = meter, MeterId = id, Interval = interval, Telemetry = telemetry,
                        DeclaredSeries = vehicle ? DeclaredUncertainties(Session, id) : []
                    });
                    findings.AddRange(results[id].Findings);
                }
            }
            Meters(StationMeterIds(Session), StationMetersIn(Document),      stationMeters, false);
            Meters(EVMeterIds(Session),      EVMetersIn(Document, Session),  evMeters,      true);
        }

        DCCMeterVerification[] all = [ .. stationMeters.Values, .. evMeters.Values ];
        if (all.Length == 0)
            return new("not-evaluated", declared, stationMeters, evMeters, null, null, null, findings);

        DCCEnergyBalance? charge = null, discharge = null;
        if (Balance is not null)
        {
            charge    = EnergyBalance("charge",    Session, Balance, stationMeters, evMeters);
            discharge = EnergyBalance("discharge", Session, Balance, stationMeters, evMeters);
            findings.AddRange([ .. charge?.Findings ?? [], .. discharge?.Findings ?? [] ]);
        }

        return new(findings.Any(finding => finding.Severity == EVFindingSeverity.Error)   ? "invalid"  :
                   findings.Any(finding => finding.Severity == EVFindingSeverity.Warning) ? "warning"  :
                   all.Any(meter => meter.Trusted)                                        ? "verified" : "not-evaluated",
                   declared, stationMeters, evMeters, charge, discharge,
                   all.FirstOrDefault(meter => meter.Trusted && meter.ConnectorCheck is not null)?.ConnectorCheck, findings);

    }

    #endregion

    #region BuildSummary(Result)

    /// <summary>
    /// A language-neutral summary for user interfaces, in the shape of
    /// IDCCSessionDetailSummary of ChargyCore.TS.
    /// </summary>
    /// <param name="Result">The verification of a session.</param>
    public static JObject BuildSummary(SessionDCCVerification Result)
    {

        static JArray Codes(IEnumerable<EVFinding> findings) => new(findings.Select(finding => finding.Code).Distinct(StringComparer.Ordinal));
        static void Add(JObject json, String name, String? value) { if (value is not null) json[name] = value; }

        static JObject Meter(String role, String id, DCCMeterVerification meter)
        {
            var json = new JObject { ["role"] = role, ["meterId"] = id };
            var full = meter.ToJSON();
            foreach (var name in new[] { "status", "binding", "schema", "signature", "signer", "contentBasis", "trusted", "sha256", "certificateId", "schemaVersion",
                                         "laboratoryName", "laboratoryCode", "beginPerformanceDate", "endPerformanceDate", "validUntilDate", "signatureAlgorithms",
                                         "isHybridProtected", "isQuantumResistant", "matchedItemIdentifications", "matchedModel", "matchedFirmwareVersions" })
                json[name] = full[name];
            json["calibratedRangesCount"] = meter.CalibratedRanges.Count;
            json["rangeViolationsCount"]  = meter.RangeViolations. Count;
            json["uncertaintyConsistent"] = meter.UncertaintyConsistent;
            foreach (var (prefix, calibration) in new[] { ("charge", meter.ChargeCalibration), ("discharge", meter.DischargeCalibration) })
            {
                Add(json, prefix+"RelativeUncertainty",       calibration?.RelativePercent);
                Add(json, prefix+"AbsoluteUncertaintyJoules", calibration?.AbsoluteEnergyJoules);
                Add(json, prefix+"CoverageFactor",            calibration?.CoverageFactor);
                Add(json, prefix+"SystematicBiasPercent",     calibration?.SystematicBiasPercent);
            }
            Add(json, "v2gRoundTripBiasPercent", meter.V2GRoundTripBiasPercent);
            Add(json, "cableResistance",         meter.CableResistance?.DisplayText);
            json["findingCodes"] = Codes(meter.Findings);
            return json;
        }

        static JObject Balance(DCCEnergyBalance balance)
        {
            static String? KWh(String? joules) => ParseMetrologicalEnergyToKWh(joules) is { } kWh ? FormatKWhAsMetrologicalText(kWh) : null;
            var budget = balance.Budget;
            var json   = new JObject {
                ["direction"]                       = balance.Direction,
                ["stationDCCTrusted"]               = balance.StationDCC?.Trusted == true,
                ["vehicleDCCTrusted"]               = balance.VehicleDCC?.Trusted == true,
                ["decision"]                        = budget.Decision,
                ["reason"]                          = budget.Reason,
                ["residual"]                        = budget.Residual,
                ["residualKWh"]                     = KWh(budget.Residual),
                ["combinedStandardUncertainty"]     = budget.CombinedStandardUncertainty,
                ["combinedStandardUncertaintyKWh"]  = KWh(budget.CombinedStandardUncertainty),
                ["expandedUncertainty"]             = budget.ExpandedUncertainty,
                ["expandedUncertaintyKWh"]          = KWh(budget.ExpandedUncertainty)
            };
            Add(json, "estimatedStationSystematicBiasKWh", balance.EstimatedStationSystematicBiasKWh);
            Add(json, "biasCorrectedResidualKWh",          balance.BiasCorrectedResidualKWh);
            json["findingCodes"] = Codes(balance.Findings);
            return json;
        }

        var meters  = new[] { ("station", Result.StationMeters), ("vehicle", Result.EVMeters) }.
                          SelectMany(role => role.Item2.OrderBy(item => item.Key, StringComparer.Ordinal).Select(item => (Role: role.Item1, Id: item.Key, item.Value))).ToArray();
        var trusted = meters.Where(meter => meter.Value.Trusted).Select(meter => meter.Value).ToArray();
        var summary = new JObject {
            ["status"]                      = Result.Status,
            ["declaredMeters"]              = new JArray(Result.DeclaredMeters.Select(meter => meter.ToJSON())),
            ["totalMetersCount"]            = meters.Length,
            ["verifiedMetersCount"]         = trusted.Length,
            ["quantumResistantMetersCount"] = trusted.Count(meter => meter.IsQuantumResistant),
            ["hybridProtectedMetersCount"]  = trusted.Count(meter => meter.IsHybridProtected),
            ["meters"]                      = new JArray(meters.Select(meter => Meter(meter.Role, meter.Id, meter.Value)))
        };
        if (Result.ChargeBalance    is not null) summary["chargeBalance"]    = Balance(Result.ChargeBalance);
        if (Result.DischargeBalance is not null) summary["dischargeBalance"] = Balance(Result.DischargeBalance);
        if (Result.ConnectorCheck   is not null) summary["connectorCheck"]   = Result.ConnectorCheck.ToJSON();
        summary["findingCodes"] = Codes([ .. Result.Findings, .. meters.SelectMany(meter => meter.Value.Findings),
                                          .. Result.ChargeBalance?.Findings ?? [], .. Result.DischargeBalance?.Findings ?? [] ]);
        return summary;

    }

    #endregion

}
