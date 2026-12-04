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

using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.Crypto;
using cloud.charging.open.chargy.Formats.EDL40;
using cloud.charging.open.chargy.Formats.PCDF;

using static cloud.charging.open.chargy.EV.EVMetrologicalCBOR;

#endregion

namespace cloud.charging.open.chargy.EV
{

    /// <summary>
    /// The verification of digitally signed EV confirmations: what the EV
    /// accepted, rejected or only acknowledged, bound to the station and EV
    /// readings it refers to.
    /// </summary>
    public static partial class EVConfirmationVerification
    {

        #region Data

        /// <summary>
        /// The OBIS code of an EDL40 energy register.
        /// </summary>
        public const String EDL40OBIS = "1-0:1.8.0*255";

        private static readonly String[] confirmationHashExcludedProperties = [
            "stationCountersignatures",
            "verificationResult",
            "result",
            "errors",
            "warnings"
        ];

        [GeneratedRegex(@"(Z|[+-]\d{2}:?\d{2})$", RegexOptions.IgnoreCase)]
        private static partial Regex TimeZoneSuffix();

        [GeneratedRegex(@"\.(\d+)")]
        private static partial Regex Fraction();

        [GeneratedRegex(@"([+-]\d{2})(\d{2})$")]
        private static partial Regex CompactOffset();

        #endregion


        #region VerifyEVConfirmations(Confirmations, Session, Document, PublicKeys = null)

        /// <summary>
        /// Verify all digitally signed EV confirmations of a charging session:
        /// the decision semantics, the sequence numbers and the hash chain that
        /// expose omitted confirmations, the station and EV readings they refer
        /// to, and their signatures and station countersignatures.
        /// </summary>
        /// <param name="Confirmations">The EV confirmations.</param>
        /// <param name="Session">The charging session, as JSON.</param>
        /// <param name="Document">The charge transparency record it is part of, as JSON.</param>
        /// <param name="PublicKeys">Caller-supplied trusted keys; null to fall back to the keys the document lists.</param>
        public static IReadOnlyList<EVConfirmationVerificationResult> VerifyEVConfirmations(JArray                             Confirmations,
                                                                                            JObject                            Session,
                                                                                            JObject                            Document,
                                                                                            IReadOnlyList<DocumentPublicKey>?  PublicKeys   = null)
        {

            var results       = new List<EVConfirmationVerificationResult>();
            String? previousHash  = null;
            JToken? previousSeq   = null;

            for (var index = 0; index < Confirmations.Count; index++)
            {

                var confirmation  = Confirmations[index] as JObject ?? [];
                var findings      = new List<EVFinding>();
                var hasError      = false;
                var hasWarning    = false;
                var id            = EVJSON.JSString(confirmation["@id"]);

                #region Decision semantics

                var decision = EVJSON.Str(confirmation["decision"]);

                if (decision == "rejected")
                {
                    if (EVJSON.Str(confirmation["errorCode"]) is not String errorCode || errorCode.Trim().Length == 0)
                    {
                        hasError = true;
                        findings.Add(EVFinding.Error("EV_CONFIRMATION_MISSING_ERROR_CODE",
                                                     $"Rejected EV confirmation '{id}' must carry a non-empty errorCode."));
                    }
                }

                else if (decision == "acknowledged")
                    findings.Add(EVFinding.Info("EV_CONFIRMATION_RECEIPT_ONLY",
                                                $"EV confirmation '{id}' is receipt-only ('acknowledged') and does not confirm measurement correctness."));

                #endregion

                #region Sequence numbers

                if (confirmation.Property("sequenceNumber") is JProperty sequenceNumber)
                {

                    if (previousSeq is not null && !EVJSON.StrictEquals(sequenceNumber.Value, JSPlusOne(previousSeq)))
                    {
                        hasError = true;
                        findings.Add(EVFinding.Error("EV_CONFIRMATION_SEQUENCE_GAP",
                                                     $"Confirmation sequence jumped from {EVJSON.JSString(previousSeq)} to {EVJSON.JSString(sequenceNumber.Value)} at '{id}'."));
                    }

                    previousSeq = sequenceNumber.Value;

                }

                #endregion

                #region Hash chain

                Boolean? chainValid  = null;
                var previousConfirmationHash = confirmation["previousConfirmationHash"];

                if (index == 0)
                {

                    if (previousConfirmationHash?.Type == JTokenType.Null)
                        chainValid = true;

                    else if (EVJSON.Str(previousConfirmationHash) is String { Length: > 0 } earlierHash)
                    {
                        chainValid = false;
                        hasWarning = true;
                        findings.Add(EVFinding.Warning("EV_CONFIRMATION_CHAIN_TRUNCATED_HEAD",
                                                       $"First EV confirmation '{id}' references an earlier confirmation hash '{earlierHash}' that is not present in this CTR."));
                    }

                }
                else if (previousConfirmationHash is not null)
                {

                    var actualHash = EVJSON.Str(previousConfirmationHash)?.ToLowerInvariant();
                    chainValid     = previousHash is not null && actualHash == previousHash;

                    if (chainValid == false)
                    {
                        hasError = true;
                        findings.Add(EVFinding.Error("EV_CONFIRMATION_CHAIN_BROKEN",
                                                     $"Confirmation '{id}' previousConfirmationHash '{EVJSON.JSString(previousConfirmationHash)}' does not match preceding hash '{previousHash ?? "null"}'."));
                    }

                }

                previousHash = DocumentSignatures.ComputeCanonicalObjectHash(confirmation, confirmationHashExcludedProperties);

                #endregion

                #region Clock reference

                if (EVJSON.Has(confirmation, "clockComparisonSeriesId"))
                {

                    var clocks = Session["clockComparisons"] is JArray clockComparisons
                                     ? clockComparisons.OfType<JObject>().Count(series => EVJSON.StrictEquals(series["@id"], confirmation["clockComparisonSeriesId"]) &&
                                                                                          (!EVJSON.Has(confirmation, "clockId") ||
                                                                                           EVJSON.StrictEquals((series["evClock"] as JObject)?["clockId"], confirmation["clockId"])))
                                     : -1;

                    if (clocks != 1)
                        findings.Add(EVFinding.Warning("EV_CONFIRMATION_CLOCK_UNRESOLVED",
                                                       "Referenced clock comparison does not uniquely identify the confirmation clock."));

                }

                #endregion

                #region Reading references

                var stationReadingMatched = MatchStationReading(confirmation, Session, findings);

                if (stationReadingMatched == false)
                {
                    var stationReadingRef = confirmation["stationReadingRef"] as JObject;
                    hasError = true;
                    findings.Add(EVFinding.Error("EV_CONFIRMATION_STATION_READING_NOT_FOUND",
                                                 $"stationReadingRef (meter '{EVJSON.JSString(stationReadingRef?["energyMeterId"])}', reading '{EVJSON.JSString(stationReadingRef?["reading"])}') was not found in session.measurements[]."));
                }

                var evReadingMatched = MatchEVReading(confirmation, Session);

                if (evReadingMatched == false)
                {
                    var evMeterId = (confirmation["evReadingRef"] as JObject)?["energyMeterId"];
                    hasWarning = true;
                    findings.Add(EVFinding.Warning("EV_CONFIRMATION_EV_READING_NOT_FOUND",
                                                   $"evReadingRef (meter '{(EVJSON.IsNullish(evMeterId) ? "" : EVJSON.JSString(evMeterId))}') was not found in session.evMeasurements[]."));
                }

                #endregion

                #region Signatures and station countersignatures

                var policy = new EVReceiptPolicy(
                                 EVReceipt.Confirmation,
                                 "electricVehicle",
                                 EVSignaturePolicy.CreateEVSignatureContext(EVReceipt.Confirmation, Session),
                                 ReferencesValid: !EVJSON.Has(confirmation, "electricVehicleId") ||
                                                  !EVJSON.Has(Session,      "electricVehicleId") ||
                                                  EVJSON.StrictEquals(confirmation["electricVehicleId"], Session["electricVehicleId"])
                             );

                var signatureVerification = EVSignaturePolicy.VerifyEVSignatures(confirmation, Document, "signatures", PublicKeys, policy);

                if (signatureVerification.Status is DocumentSignaturesStatus.NoneValid or DocumentSignaturesStatus.SomeValid)
                {
                    hasError = true;
                    findings.Add(EVFinding.Error("EV_CONFIRMATION_SIGNATURE_INVALID",
                                                 $"EV confirmation '{id}' signature verification returned '{signatureVerification.Status.AsText()}'."));
                }

                // Station countersignatures cover the EV's signatures, too!
                var countersignatureVerification = confirmation["stationCountersignatures"] is JArray { Count: > 0 }
                                                       ? EVSignaturePolicy.VerifyEVSignatures(confirmation, Document, "stationCountersignatures", PublicKeys, policy, signatureVerification)
                                                       : null;

                if (countersignatureVerification?.Status is DocumentSignaturesStatus.NoneValid or DocumentSignaturesStatus.SomeValid)
                {
                    hasWarning = true;
                    findings.Add(EVFinding.Warning("EV_CONFIRMATION_COUNTERSIGNATURE_INVALID",
                                                   $"Station countersignature on '{id}' returned '{countersignatureVerification.Status.AsText()}'."));
                }

                var countersignatureStatus = EVJSON.Str(confirmation["countersignatureStatus"]);

                if (countersignatureStatus == "countersigned" && countersignatureVerification is null)
                {
                    hasError = true;
                    findings.Add(EVFinding.Error("EV_CONFIRMATION_COUNTERSIGNATURE_ABSENT",
                                                 "The confirmation claims a station countersignature but contains none."));
                }

                if (countersignatureStatus is "refused" or "timeout")
                {
                    hasWarning = true;
                    findings.Add(EVFinding.Warning("EV_CONFIRMATION_COUNTERSIGNATURE_MISSING",
                                                   $"Station countersignature status is '{countersignatureStatus}' on '{id}'."));
                }

                EVSignaturePolicy.RecordEVSignatureFindings(findings, signatureVerification, countersignatureVerification);

                hasError   |= findings.Any(finding => finding.Severity == EVFindingSeverity.Error);
                hasWarning |= findings.Any(finding => finding.Severity == EVFindingSeverity.Warning);

                #endregion

                results.Add(new EVConfirmationVerificationResult(
                                confirmation["@id"],
                                index,
                                confirmation["decision"],
                                hasError
                                    ? EVVerificationStatus.Invalid
                                    : hasWarning
                                          ? EVVerificationStatus.Warning
                                          : signatureVerification.Status == DocumentSignaturesStatus.AllValid
                                                ? EVVerificationStatus.Valid
                                                : EVVerificationStatus.Unsigned,
                                signatureVerification,
                                findings,
                                confirmation["sequenceNumber"],
                                confirmation["errorCode"],
                                confirmation["errorUrn"],
                                confirmation["description"],
                                stationReadingMatched,
                                evReadingMatched,
                                chainValid,
                                countersignatureVerification
                            ));

            }

            return results;

        }

        #endregion


        #region (internal) SameTime(Left, Right)

        /// <summary>
        /// Whether two timestamps with explicit offsets name the same instant,
        /// down to the digits below the millisecond.
        /// </summary>
        internal static Boolean SameTime(JToken? Left, JToken? Right)

            => SameTime(EVJSON.JSString(Left), EVJSON.JSString(Right));

        /// <summary>
        /// Whether two timestamps with explicit offsets name the same instant,
        /// down to the digits below the millisecond.
        /// </summary>
        internal static Boolean SameTime(String Left, String Right)
        {

            if (!TimeZoneSuffix().IsMatch(Left) || !TimeZoneSuffix().IsMatch(Right))
                return false;

            static String SubMilliseconds(String Value)
            {
                var digits = Fraction().Match(Value) is { Success: true } match ? match.Groups[1].Value : "";
                return (digits.Length > 3 ? digits[3..] : "").TrimEnd('0');
            }

            var left  = EVJSON.ParseTimestampMs(Left);
            var right = EVJSON.ParseTimestampMs(Right);

            return left.HasValue && right.HasValue && left.Value == right.Value &&
                   SubMilliseconds(Left) == SubMilliseconds(Right);

        }

        #endregion

        #region (private)  JSPlusOne(Value)

        /// <summary>
        /// What JavaScript makes of value + 1.
        /// </summary>
        private static JToken JSPlusOne(JToken Value)

            => Value.Type switch {
                   JTokenType.Integer  => new JValue(Value.Value<Double>() + 1),
                   JTokenType.Float    => new JValue(Value.Value<Double>() + 1),
                   JTokenType.Boolean  => new JValue((Value.Value<Boolean>() ? 1 : 0) + 1),
                   JTokenType.Null     => new JValue(1),
                   JTokenType.String   => new JValue(EVJSON.JSString(Value) + "1"),
                   _                   => new JValue(EVJSON.JSString(Value) + "1")
               };

        #endregion

        #region (private)  MatchStationReading(Confirmation, Session, Findings)

        private static Boolean? MatchStationReading(JObject Confirmation, JObject Session, List<EVFinding> Findings)
        {

            if (Session["measurements"] is not JArray { Count: > 0 } measurements)
            {
                Findings.Add(EVFinding.Warning("EV_CONFIRMATION_ORIGINAL_UNAVAILABLE",
                                               "This original contains no station readings."));
                return null;
            }

            var reference  = Confirmation["stationReadingRef"] as JObject ?? [];
            var expected   = ParseMetrologicalEnergyToJoules(EVJSON.Str(reference["reading"]));
            var matches    = new List<(JObject Original, JObject Measurement)>();

            foreach (var measurement in measurements.OfType<JObject>())
            {

                if (!EVJSON.StrictEquals(measurement["energyMeterId"], reference["energyMeterId"]) ||
                    (EVJSON.Has(reference, "obis") && !EVJSON.StrictEquals(measurement["obis"], reference["obis"])))
                    continue;

                foreach (var value in EVJSON.Objects(measurement["values"]))
                {

                    var pagination = !EVJSON.IsNullish(value["paginationId"])
                                         ? value["paginationId"]
                                         : ((value["ocmfDocument"] as JObject)?["payload"] as JObject)?["PG"] is JValue { Type: JTokenType.String } pg
                                               ? pg
                                               : value["pagination"];

                    var actual     = EnergyQuantities.StationReadingJoules(Session, measurement, value);

                    if (SameTime(reference["timestamp"], value["timestamp"]) &&
                        expected.HasValue && actual.HasValue && expected.Value == actual.Value &&
                        (!EVJSON.Has(reference, "paginationId") || EVJSON.JSString(reference["paginationId"]) == EVJSON.JSString(pagination)) &&
                        (!EVJSON.Has(reference, "trigger")      || EVJSON.StrictEquals(reference["trigger"], EVJSON.IsNullish(value["trigger"]) ? value["transaction"] : value["trigger"])))
                    {
                        matches.Add((value, measurement));
                    }

                }

            }

            if (matches.Count != 1)
                return false;

            var match      = matches[0];
            var hashText   = EVJSON.Str(reference["rawPayloadHash"]) ?? "";
            var hashParts  = hashText.ToLowerInvariant().Split(':');
            var algorithm  = hashParts[0];
            var digest     = hashParts.Length > 1 ? hashParts[1] : null;

            Func<Byte[], Byte[]>? hash = algorithm switch {
                                             "sha256" => SHA256.HashData,
                                             "sha384" => SHA384.HashData,
                                             "sha512" => SHA512.HashData,
                                             _        => null
                                         };

            if (hash is null)
            {
                Findings.Add(EVFinding.Warning("EV_CONFIRMATION_HASH_UNSUPPORTED",
                                               "Unsupported original-payload hash algorithm."));
                return null;
            }

            var documents  = match.Original;
            var formats    = new List<String>();

            if (EVJSON.IsTruthy(documents["ocmfDocument"]))  formats.Add("OCMF");
            if (EVJSON.IsTruthy(documents["edl40Document"])) formats.Add("EDL40");
            if (EVJSON.IsTruthy(documents["pcdfDocument"]))  formats.Add("PCDF");

            var format     = EVJSON.Str(reference["rawPayloadFormat"])?.ToUpperInvariant() ??
                             (formats.Count == 1 ? formats[0] : null);

            Boolean CheckHash(Byte[] Bytes)
            {

                if (hashText.Split(':').Length == 2 && Convert.ToHexStringLower(hash(Bytes)) == digest)
                    return true;

                Findings.Add(EVFinding.Error("EV_CONFIRMATION_HASH_MISMATCH",
                                             "The original bytes disagree with rawPayloadHash."));

                return false;

            }

            if (format is not null and not ("OCMF" or "OCMF-PAYLOAD" or "PCDF" or "EDL40"))
            {
                Findings.Add(EVFinding.Warning("EV_CONFIRMATION_FORMAT_UNSUPPORTED",
                                               $"Unsupported original-payload format '{format}'."));
                return null;
            }

            try
            {

                #region EDL40

                if (format == "EDL40" && (documents["edl40Document"] as JObject)?["raw"] is JValue { Type: JTokenType.String } edl40Raw)
                {

                    var decoded = AEDL40SignatureData.Parse(edl40Raw.Value<String>()!);

                    if (!CheckHash(decoded.SignedData) ||
                        Convert.ToHexStringLower(decoded.ServerId) != EVJSON.Str(reference["energyMeterId"]) ||
                        EVJSON.Str(match.Measurement["obis"]) != EDL40OBIS ||
                        EVJSON.Has(reference, "trigger") ||
                        (EVJSON.Has(reference, "paginationId") && decoded.Pagination.ToString(CultureInfo.InvariantCulture) != EVJSON.JSString(reference["paginationId"])))
                        return false;

                    (DateTimeOffset Date, BigInteger Value, Int32 Scale)[] readings = decoded switch {
                        ISAEDL40SignatureData isa  => [ (isa.StartECTimestamp,  isa.StartECValue,  isa.StartECScaler),
                                                        (isa.ActualECTimestamp, isa.ActualECValue, isa.ActualECScaler) ],
                        EDL40PSignatureData   edl  => [ (edl.MeterTimestamp,    edl.MeterValue,    edl.Scaler) ],
                        _                          => []
                    };

                    return readings.Count(reading => {
                               var energy = EnergyQuantities.StationEnergyJoules(new ExactDecimal(reading.Value), "Wh", reading.Scale);
                               return SameTime(ChargyLib.ToISO8601(reading.Date), EVJSON.JSString(reference["timestamp"])) &&
                                      energy.HasValue && expected.HasValue && expected.Value == energy.Value;
                           }) == 1;

                }

                #endregion

                #region PCDF

                if (format == "PCDF" && (documents["pcdfDocument"] as JObject)?["raw"] is JValue { Type: JTokenType.String } pcdfRaw)
                {

                    var decoded = PCDFDocument.Parse(pcdfRaw.Value<String>()!);

                    if (!CheckHash(Encoding.UTF8.GetBytes(decoded.SignedPayload)))
                        return false;

                    var data   = PCDFDocument.Validate(decoded);
                    var energy = EnergyQuantities.StationEnergyJoules(ExactDecimal.From(data.ReadingValue), data.ReadingUnit, 0);

                    return data.HardwareSerial == EVJSON.Str(reference["energyMeterId"]) &&
                           EVJSON.Str(match.Measurement["obis"]) == PCDFDocument.Prefix &&
                           SameTime(data.StopTime, EVJSON.JSString(reference["timestamp"])) &&
                           !EVJSON.Has(reference, "trigger") &&
                           !EVJSON.Has(reference, "paginationId") &&
                           energy.HasValue && expected.HasValue && expected.Value == energy.Value;

                }

                #endregion

                #region OCMF

                var document = documents["ocmfDocument"] as JObject;
                var raw      = EVJSON.Str(document?["raw"]);
                var payload  = EVJSON.Str(document?["rawPayload"]);

                if ((format is not "OCMF" and not "OCMF-PAYLOAD") || raw is null || payload is null || !raw.StartsWith($"OCMF|{payload}|", StringComparison.Ordinal))
                {
                    Findings.Add(EVFinding.Warning("EV_CONFIRMATION_ORIGINAL_UNAVAILABLE",
                                                   "Original bytes for the referenced format are unavailable."));
                    return null;
                }

                if (!CheckHash(Encoding.UTF8.GetBytes(format == "OCMF-PAYLOAD" ? payload : raw)))
                    return false;

                // Keep the numeric tokens of the hashed bytes as exact as possible.
                if (ParseOCMFPayload(payload) is not JObject original ||
                    !EVJSON.StrictEquals(EVJSON.IsNullish(original["MS"]) ? original["GS"] : original["MS"], reference["energyMeterId"]) ||
                    (EVJSON.Has(reference, "paginationId") && EVJSON.JSString(original["PG"]) != EVJSON.JSString(reference["paginationId"])) ||
                    original["RD"] is not JArray readingData)
                    return false;

                var reading = new JObject();
                var count   = 0;

                foreach (var item in readingData)
                {

                    if (item is JObject itemObject)
                        foreach (var property in itemObject.Properties())
                            reading[property.Name] = property.Value;

                    var timeText   = EVJSON.JSString(reading["TM"]).Split(' ')[0];
                    var comma      = timeText.IndexOf(',');
                    var time       = CompactOffset().Replace(comma < 0 ? timeText : timeText[..comma] + "." + timeText[(comma + 1)..], "$1:$2");
                    var magnitude  = reading["RV"];
                    var unit       = reading["RU"];

                    if (!SameTime(time, EVJSON.JSString(reference["timestamp"])) ||
                        !EVJSON.StrictEquals(EVJSON.IsNullish(reading["RI"]) ? new JValue("?") : reading["RI"], match.Measurement["obis"]) ||
                        (EVJSON.Has(reference, "trigger") && !EVJSON.StrictEquals(reading["TX"], reference["trigger"])) ||
                        unit?.Type != JTokenType.String ||
                        (magnitude?.Type is not JTokenType.String and not JTokenType.Integer and not JTokenType.Float))
                        continue;

                    var energy = EnergyQuantities.StationEnergyJoules(magnitude, unit.Value<String>(), 0);

                    if (energy.HasValue && expected.HasValue && expected.Value == energy.Value)
                        count++;

                }

                return count == 1;

                #endregion

            }
            catch
            {
                return false;
            }

        }

        #endregion

        #region (private)  ParseOCMFPayload(Payload)

        /// <summary>
        /// Parse an OCMF payload, refusing duplicate keys, and keep its
        /// fractional numbers as decimal strings.
        /// </summary>
        private static JObject? ParseOCMFPayload(String Payload)
        {

            using var reader = new JsonTextReader(new StringReader(Payload)) {
                                   FloatParseHandling  = FloatParseHandling.Decimal,
                                   DateParseHandling   = DateParseHandling.None
                               };

            var token = JToken.ReadFrom(reader, new JsonLoadSettings {
                                                    DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
                                                });

            if (reader.Read())
                throw new JsonReaderException("Additional text after the OCMF payload!");

            foreach (var number in token.SelectTokens("$.RD[*].RV").OfType<JValue>().Where(value => value.Value is Decimal).ToArray())
                number.Replace(new JValue(((Decimal) number.Value!).ToString(CultureInfo.InvariantCulture)));

            return token as JObject;

        }

        #endregion

        #region (private)  MatchEVReading(Confirmation, Session)

        private static Boolean? MatchEVReading(JObject Confirmation, JObject Session)
        {

            if (EVJSON.IsNullish(Confirmation["evReadingRef"]))
                return null;

            var reference  = Confirmation["evReadingRef"] as JObject ?? [];
            var expected   = ParseMetrologicalEnergyToJoules(EVJSON.Str(reference["reading"]));
            var count      = 0;

            foreach (var series in EVJSON.Objects(Session["evMeasurements"]))
            {

                if (!EVJSON.StrictEquals(series["energyMeterId"], reference["energyMeterId"]) ||
                    (EVJSON.Has(series, "electricVehicleId") && EVJSON.Has(Confirmation, "electricVehicleId") &&
                     !EVJSON.StrictEquals(series["electricVehicleId"], Confirmation["electricVehicleId"])))
                    continue;

                foreach (var value in EVJSON.Objects(series["values"]))
                {

                    var actual = ParseMetrologicalEnergyToJoules(EVJSON.Str(value["value"]));

                    if (SameTime(reference["timestamp"], value["timestamp"]) &&
                        (!EVJSON.Has(reference, "paginationId") || EVJSON.JSString(reference["paginationId"]) == EVJSON.JSString(value["paginationId"])) &&
                        actual.HasValue && expected.HasValue && expected.Value == actual.Value)
                        count++;

                }

            }

            return count == 1;

        }

        #endregion

    }

}
