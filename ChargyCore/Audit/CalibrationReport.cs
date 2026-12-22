using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Newtonsoft.Json.Linq;
using cloud.charging.open.chargy.Crypto;
using cloud.charging.open.chargy.EV;
using org.GraphDefined.Vanaheimr.DCC;
using static cloud.charging.open.chargy.Audit.AuditEncoding;

namespace cloud.charging.open.chargy.Audit;

public sealed partial class VerificationReport
{
    /// <summary>Verify a single CTR with detached DCC XML companions and caller-selected EV and laboratory keys.
    /// This profile accepts relative charge uncertainty and rejects unsupported claims.</summary>
    public static async Task<VerificationReport> CreateCalibrated(IEnumerable<FileInfo> inputs, JObject options)
        => new(await EvaluatePortable(inputs, options, false), true);

    /// <summary>Recompute the non-software fields of a v7 report independently. The v7 software inventory
    /// requires TypeScript source paths and npm integrity pins and cannot describe a .NET build.</summary>
    public static async Task<JObject> EvaluateV7Findings(IEnumerable<FileInfo> inputs, JObject options)
    {
        var result = await EvaluatePortable(inputs, options, true);
        result.Remove("software");
        return result;
    }

    private static async Task<JObject> EvaluatePortable(IEnumerable<FileInfo> inputs, JObject settings, bool audit)
    {
        var options = ChargyLib.ParseJSONWithoutDuplicateKeys(Encoding.UTF8.GetString(Json(settings)));
        if (options.Properties().Any(p => p.Name is not ("createdAt" or "validationRules" or "evPublicKeys" or "dccTrust" or "reportVersion")) ||
            options["reportVersion"] is { } version && (int)version != (audit ? 7 : 6))
            throw new NotSupportedException("Unsupported verification options");
        var supplied = inputs.Take(18).ToArray();
        if (supplied.Length is < 1 or > 17 || supplied.Any(f => f.Data.Length > 16 * 1024 * 1024) ||
            supplied.Sum(f => (long)f.Data.Length) > 64 * 1024 * 1024)
            throw new InvalidDataException("Expected one CTR with bounded XML companions");
        var files = supplied.Select(f => new FileInfo(f.Name,f.Data.ToArray(),f.Type)).ToArray();
        var raw = ChargyLib.ParseJSONWithoutDuplicateKeys(new UTF8Encoding(false,true).GetString(files[0].Data.Span));
        var validation = (JObject?)options["validationRules"] ?? ChargyResources.GetDefaultValidationRulesJSON();
        var rules = ValidationRules.Parse(validation);
        if (validation.Properties().Any(p => p.Name != "chargingSession") ||
            validation["chargingSession"] is not JObject limits ||
            limits.Properties().Any(p => p.Name is not ("totalEnergy" or "energyBalance")) ||
            limits.ContainsKey("totalEnergy") && rules.TotalEnergy is null)
            throw new NotSupportedException("Unsupported validation rule");
        var balance = validation["chargingSession"]?["energyBalance"]?.ToObject<BalancePolicy>();
        var pins = options["evPublicKeys"]?.ToObject<DocumentPublicKey[]>();
        var dcc = (JObject?)options["dccTrust"] ?? new JObject { ["trustedKeys"] = new JArray() };
        if (dcc["trustedKeys"] is not JArray labs || dcc.Properties().Any(p => p.Name is not ("trustedKeys" or "signaturePolicy" or "maxCalibrationAgeDays")) ||
            dcc["signaturePolicy"] is not null && (string?)dcc["signaturePolicy"] != "RequireAllPresentValid" ||
            dcc["maxCalibrationAgeDays"] is { } days && (days.Type != JTokenType.Integer || (int)days <= 0))
            throw new NotSupportedException("Unsupported calibration policy");
        foreach (var key in labs.Cast<JObject>())
        {
            if (key.Properties().Any(p => p.Name is not ("keyId" or "spkiHex" or "laboratoryCode" or "algorithm")) ||
                key["spkiHex"]?.Type != JTokenType.String || key["algorithm"]?.Type != JTokenType.String)
                throw new NotSupportedException("Expected an SPKI pin");
            key["spkiHex"] = ((string)key["spkiHex"]!).Trim().ToLowerInvariant();
        }
        var when = options["createdAt"] is { } timestamp
            ? DateTimeOffset.ParseExact((string)timestamp!, "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal)
            : (DateTimeOffset?)null;
        var native = await CreateCore([files[0]], rules, when, balance, null, null, pins).ConfigureAwait(false);
        var root = native.ToJSON();
        root["@context"] = Prefix + (audit ? "7" : "6");
        var session = (JObject)root["sessions"]!.Single();
        var policy = (JObject)root["policy"]!;
        policy["dccTrustSha256"] = Digest(Json(dcc));
        var archive = new JObject { ["validationRules"] = validation, ["evPublicKeys"] = options["evPublicKeys"],
            ["meterKeyTrust"] = null };
        if (options.ContainsKey("dccTrust")) archive["dccTrust"] = dcc;
        var certificates = new Dictionary<string,byte[]>(StringComparer.Ordinal);
        foreach (var file in files.Skip(1))
        {
            var bytes = file.Data.ToArray();
            var sha = Digest(bytes);
            certificates.Add("sha256:"+sha,bytes);
            ((JArray)root["inputs"]!).Add(new JObject {
                ["name"] = file.Name.Replace('\\','/').Split('/')[^1], ["mediaType"] = file.Type,
                ["bytes"] = bytes.Length, ["sha256"] = sha
            });
        }
        if (audit)
        {
            var anchors = new JArray();
            void Pin(string kind, JToken key) => anchors.Add(new JObject { ["kind"] = kind, ["sha256"] = Digest(Json(key)) });
            foreach (var key in options["evPublicKeys"] ?? new JArray()) Pin("ev-key",key);
            foreach (var key in labs) Pin("dcc-key",key);
            policy["trust"] = new JObject { ["profile"] = "evqi-trust/v1", ["association"] = null,
                ["evaluatedAt"] = null, ["configurationSha256"] = Digest(Json(archive)), ["anchors"] = anchors };
            var costs = new JArray();
            var alfen = (string?)session["context"] == "https://open.charging.cloud/contexts/SessionSignatureFormats/AlfenCrypt01+json"
                        && raw["signedMeterValues"] is JArray { Count: > 0 } values && values.All(v => (string?)v["@context"] == "ALFEN");
            var source = alfen ? raw : (raw["chargingSessions"] as JArray)?.Single() as JObject;
            foreach (var field in new[] {"chargingTariffs","chargingPeriods","totalCosts"})
                if (source?[field] is { Type: not JTokenType.Null } value)
                    costs.Add(new JObject { ["field"] = field, ["source"] = alfen ? "alfen-container" : "session",
                        ["meterSignature"] = alfen ? "not-covered" : "not-evaluated", ["verification"] = "not-evaluated",
                        ["sourceSha256"] = root["inputs"]![0]!["sha256"], ["valueSha256"] = Digest(Json(value)) });
            session["costEvidence"] = costs;
        }
        root["policySha256"] = Digest(Json(policy));
        session["dccVerification"] = Calibration(raw,session,balance,dcc,certificates);
        if (certificates.Count != 0) throw new InvalidDataException("Unbound calibration companion");
        return root;
    }

    private static JObject Calibration(JObject raw, JObject session, BalancePolicy? policy, JObject trust,
                                       Dictionary<string,byte[]> certificates)
    {
        var declarations = new JArray();
        var meters = new JArray();
        var findings = new JArray();
        var balances = new JObject { ["charge"] = null, ["discharge"] = null };
        var summary = new JObject { ["declaredMeters"] = declarations, ["meters"] = meters, ["findingCodes"] = findings,
            ["balances"] = balances, ["connectorCheck"] = null, ["status"] = "not-evaluated" };
        if (certificates.Count == 0 && !raw.Descendants().OfType<JProperty>().Any(p => p.Name is "dccHash" or "dccUrl" or "dccXml"))
            return summary;
        if (raw.Descendants().OfType<JProperty>().Any(p => p.Name is "operatingConditions" or "operatingSamples"))
            throw new NotSupportedException("Operating sample checks are outside this calibration profile");
        if (policy is null || session["energyBalances"]?["charge"] is not JObject charge ||
            session["energyBalances"]?["discharge"] is JObject || session["dimensions"]?["signature"]?.ToString() != "valid")
            throw new NotSupportedException("Requires verified charge readings with an energy balance");
        var original = raw["chargingSessions"]!.Single();
        if (!JToken.DeepEquals(original["@id"],session["id"])) throw new InvalidDataException("Session mismatch");
        var interval = charge["interval"]!;
        DateOnly Day(string side) => DateOnly.FromDateTime(DateTimeOffset.Parse((string)interval[side]!,CultureInfo.InvariantCulture).UtcDateTime);
        var terms = new List<BalanceTerm>();
        foreach (var role in new[] { "station", "vehicle" })
        {
            var group = role == "station" ? "chargingStation" : "electricVehicle";
            var owner = raw[group+"s"]!.Single(o => (string)o["@id"]! == (string)original[group+"Id"]!);
            var id = (string)charge[role+"MeterId"]!;
            var declared = owner["energyMeters"]!.Single(m => (string)m["@id"]! == id);
            var hash = (string)declared["dccHash"]!;
            if (declared["dccXml"] is not null || !certificates.Remove(hash,out var bytes))
                throw new InvalidDataException("Missing, ambiguous or mismatched DCC companion");
            declarations.Add(new JObject { ["role"] = role, ["meterId"] = id, ["dccHash"] = hash,
                ["dccUrl"] = declared["dccUrl"], ["hasInlineXml"] = false });
            var meter = Certificate(bytes,role,declared,trust,Day("begin"),Day("end"));
            meters.Add(meter);
            foreach (var code in meter["findingCodes"]!) if (!findings.Values<string>().Contains((string)code!)) findings.Add(code.DeepClone());
            ExactDecimal Amount(string phase)
            {
                var term = charge["budget"]!["terms"]!.Single(x => (string)x["id"]! == role+"."+phase);
                var value = (string)term["energy"]!;
                if (!value.EndsWith(" J",StringComparison.Ordinal) || !ExactDecimal.TryParse(value[..^2],out var amount))
                    throw new InvalidDataException("Missing register energy");
                return amount;
            }
            var calibration = (bool)meter["trusted"]! ? meter["chargeCalibration"] : null;
            terms.Add(new BalanceTerm(role+".delta",role == "station" ? "+" : "-", (Amount("end")-Amount("begin")).ToFixed()+" J",
                (string?)calibration?["relativePercent"], (string?)calibration?["coverageFactor"] ?? "1",
                calibration is null ? null : "DCC:"+(string)meter["certificateId"]!));
        }
        var budget = MeasurementUncertainty.CalculateEnergyBalance(terms,policy);
        if (budget.Decision == "nonConforming") findings.Add("DCC_BALANCE_NON_CONFORMING");
        if (budget.Decision != "notEvaluated") summary["status"] = budget.Decision == "nonConforming" ? "warning" : "verified";
        balances["charge"] = new JObject {
            ["direction"] = "charge", ["stationMeterId"] = charge["stationMeterId"], ["vehicleMeterId"] = charge["vehicleMeterId"],
            ["stationDCCTrusted"] = meters[0]["trusted"], ["vehicleDCCTrusted"] = meters[1]["trusted"],
            ["estimatedStationSystematicBiasKWh"] = null, ["biasCorrectedResidualKWh"] = null,
            ["budget"] = MeasurementUncertainty.Json(budget), ["findingCodes"] = budget.Decision == "nonConforming"
                ? new JArray("DCC_BALANCE_NON_CONFORMING") : new JArray()
        };
        var ev = session["evFindingCodes"]!.Values<string>().OfType<string>().ToHashSet(StringComparer.Ordinal);
        if ((bool)meters[1]["trusted"]!) ev.Remove("RECONCILIATION_EV_UNCALIBRATED");
        else ev.Add("RECONCILIATION_EV_UNCALIBRATED");
        ev.UnionWith(findings.Values<string>().OfType<string>());
        session["evFindingCodes"] = new JArray(ev.Order(StringComparer.Ordinal));
        return summary;
    }

    private static JObject Certificate(byte[] bytes,string role,JToken meter,JObject trust,DateOnly begin,DateOnly end)
    {
        var xml = new UTF8Encoding(false,true).GetString(bytes);
        using var reader = XmlReader.Create(new StringReader(xml),new XmlReaderSettings {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 16 * 1024 * 1024
        });
        var root = XElement.Load(reader,LoadOptions.PreserveWhitespace);
        XNamespace d = "https://ptb.de/dcc", si = "https://ptb.de/si";
        XNamespace ds = "http://www.w3.org/2000/09/xmldsig#", keyInfo = "http://www.w3.org/2009/xmldsig11#";
        var signature = root.Descendants(ds+"Signature").Single();
        if (root.Name != d+"digitalCalibrationCertificate" || signature.Parent != root ||
            (string?)root.Attribute("schemaVersion") != "3.4.0-rc.4" ||
            (string?)signature.Element(ds+"SignedInfo")!.Elements(ds+"Reference").Single().Attribute("URI") != "")
            throw new InvalidDataException("Expected a single enveloped DCC signature");
        var verified = DCCXmlSignature.Verify(xml,validateSchema:true);
        if (!verified.IsSigned || !verified.AllValid) throw new InvalidDataException("Invalid DCC schema or signature");
        var descriptor = verified.Signatures.Single();
        var algorithm = descriptor.AlgorithmUri switch {
            "http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha256" => "p256",
            "http://www.w3.org/2026/08/xmldsig-more#mldsa44-ecdsa-p256-sha256" => "mldsa44-ecdsa-p256-sha256",
            _ => throw new NotSupportedException("Unsupported DCC signature profile")
        };
        var embedded = signature.Element(ds+"KeyInfo")!.Elements().Single();
        if (embedded.Name != keyInfo+"DEREncodedKeyValue") throw new InvalidDataException("Expected a single SPKI");
        var spki = Convert.FromBase64String(embedded.Value);
        var admin = root.Element(d+"administrativeData")!;
        var core = admin.Element(d+"coreData")!;
        var lab = admin.Element(d+"calibrationLaboratory")!;
        var code = lab.Element(d+"calibrationLaboratoryCode")!.Value;
        var keys = (JArray)trust["trustedKeys"]!;
        var trusted = keys.Any(k => (string?)k["algorithm"] == algorithm &&
            (k["laboratoryCode"] is null || (string?)k["laboratoryCode"] == code) &&
            (string?)k["spkiHex"] == Convert.ToHexStringLower(spki));
        var item = admin.Element(d+"items")!.Elements(d+"item").Single();
        var serial = item.Element(d+"identifications")!.Elements(d+"identification")
            .Single(i => (string?)i.Attribute("refType") == "basic_serialNumber").Element(d+"value")!.Value;
        var model = item.Element(d+"model")!.Value;
        var firmware = item.Element(d+"installedSoftwares")!.Elements(d+"software")
            .Single(s => (string?)s.Element(d+"type") == "firmware").Element(d+"release")!.Value;
        if (model != (string?)meter["model"]?["name"] || serial != (string?)meter["hardware"]?["serialNumber"] ||
            serial != (string?)meter["@id"] || firmware != (string?)meter["firmware"]?["version"])
            throw new InvalidDataException("Calibration identity mismatch");
        var statement = admin.Element(d+"statements")!.Elements(d+"statement").Single();
        var date = DateOnly.ParseExact(statement.Element(d+"date")!.Value,"yyyy-MM-dd",CultureInfo.InvariantCulture);
        var duration = statement.Element(d+"period")!.Value;
        if (!System.Text.RegularExpressions.Regex.IsMatch(duration,@"^P[1-9][0-9]{0,2}Y\z"))
            throw new NotSupportedException("Expected calibration interval in years");
        var until = date.AddYears(int.Parse(duration[1..^1],CultureInfo.InvariantCulture));
        var performed = DateOnly.ParseExact(core.Element(d+"endPerformanceDate")!.Value,"yyyy-MM-dd",CultureInfo.InvariantCulture);
        if ((int?)trust["maxCalibrationAgeDays"] is int days && days < until.DayNumber-performed.DayNumber)
            until = performed.AddDays(days);
        if (performed > begin || end > until ||
            (string?)statement.Element(d+"valid") != "true" || (string?)statement.Element(d+"conformity") != "pass")
            throw new InvalidDataException("Invalid or expired calibration");
        if (root.Descendants(d+"relativeUncertainty").Count() != 1)
            throw new NotSupportedException("Expected one relative uncertainty");
        var result = root.Element(d+"measurementResults")!.Elements(d+"measurementResult").Single();
        var relative = result.Descendants(d+"relativeUncertainty").Single();
        var percent = relative.Element(d+"relativeUncertaintyValue")!.Value;
        var factor = relative.Element(si+"coverageFactor")!.Value;
        if ((string?)result.Attribute("refType") != "chargy_charge" || (string?)relative.Element(si+"unitRelativeUncertainty") != @"\percent" ||
            !ExactDecimal.TryParse(percent,out var u) || u < 0 || !ExactDecimal.TryParse(factor,out var k) || k <= 0)
            throw new InvalidDataException("Unsupported calibration uncertainty");
        if (meter["estimatedRelativeUncertainty"] is { } claim)
        {
            var fields = System.Text.RegularExpressions.Regex.Match((string)claim!,@"^\([0-9.]+ ±([0-9.]+)\) %, k=([0-9.]+)\z");
            if (!fields.Success || !ExactDecimal.TryParse(fields.Groups[1].Value,out var declaredU) || !declaredU.Equals(u) ||
                !ExactDecimal.TryParse(fields.Groups[2].Value,out var declaredK) || !declaredK.Equals(k))
                throw new InvalidDataException("Contradictory relative uncertainty");
        }
        var missing = keys.Count == 0;
        return new JObject {
            ["meterId"] = meter["@id"], ["role"] = role, ["sha256"] = Digest(bytes), ["binding"] = "match",
            ["schema"] = "valid", ["schemaVersion"] = (string?)root.Attribute("schemaVersion"), ["signature"] = "intact",
            ["signatureAlgorithms"] = new JArray(algorithm), ["isHybridProtected"] = verified.IsHybridProtected,
            ["isQuantumResistant"] = verified.IsQuantumResistant, ["trusted"] = trusted,
            ["status"] = trusted ? "verified" : "untrusted-signer", ["contentBasis"] = trusted ? "authenticated" : "unauthenticated",
            ["signer"] = trusted ? "trusted" : missing ? "noTrustAnchors" : "unknown",
            ["certificateId"] = (string?)core.Element(d+"uniqueIdentifier"),
            ["laboratoryCode"] = code, ["laboratoryName"] = lab.Element(d+"contact")!.Element(d+"name")!.Elements(d+"content").First().Value,
            ["beginPerformanceDate"] = (string?)core.Element(d+"beginPerformanceDate"), ["endPerformanceDate"] = (string?)core.Element(d+"endPerformanceDate"),
            ["validUntilDate"] = until.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),
            ["matchedModel"] = model, ["matchedItemIdentifications"] = new JArray(serial), ["matchedFirmwareVersions"] = new JArray(firmware),
            ["cableResistance"] = null, ["v2gRoundTripBiasPercent"] = null, ["dischargeCalibration"] = null,
            ["chargeCalibration"] = new JObject { ["relativePercent"] = u.ToFixed()+" %", ["coverageFactor"] = k.ToFixed(),
                ["absoluteEnergyJoules"] = null, ["systematicBiasPercent"] = null },
            ["rangeViolations"] = new JArray(), ["uncertaintyConsistent"] = true,
            ["findingCodes"] = trusted ? new JArray() : new JArray(missing ? "DCC_NO_TRUST_ANCHORS" : "DCC_UNTRUSTED_SIGNER")
        };
    }
}
