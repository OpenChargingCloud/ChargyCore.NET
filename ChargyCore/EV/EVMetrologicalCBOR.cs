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

using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

using Newtonsoft.Json.Linq;

using org.GraphDefined.Vanaheimr.Illias;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;
using org.GraphDefined.Vanaheimr.COSE;

using cloud.charging.open.chargy.Crypto;

#endregion

namespace cloud.charging.open.chargy.EV
{

    /// <summary>
    /// The metrological side of CTR-EV: reading Metrological Text into exact
    /// quantities, the JSON &lt;-&gt; Metrological CBOR (tag 44252) binding of
    /// CTR-EV objects, and COSE_Sign1 signing, RFC 9338 countersigning and
    /// verification of them.
    ///
    /// Only schema-selected fields are ever converted to tag 44252, so that a
    /// free text, an identifier, a key or a signature can never be mistaken
    /// for a physical reading.
    /// </summary>
    public static partial class EVMetrologicalCBOR
    {

        #region Data

        /// <summary>
        /// The CTR-EV property names whose string values are Metrological Text.
        /// </summary>
        public static readonly IReadOnlySet<String> CTREVMetrologicalFields = new HashSet<String>(StringComparer.Ordinal) {
            "offset",                 "computedOffset",          "initialOffset",            "finalOffset",
            "observedDrift",          "driftRate",               "stationToMeterOffset",     "offsetDelta",
            "uptimeDiscrepancy",      "roundTripDelay",          "computedRoundTripDelay",   "measurementUncertainty",
            "estimatedUncertainty",   "estimatedRelativeUncertainty", "tolerance",           "peerTimestampResolution",
            "maxTimeDeviation",       "observedDeviation",       "stationObservedDeviation", "evObservedDeviation",
            "sampleInterval",         "interval",                "difference",               "duration",
            "uptime",                 "evSystemUptime",          "peerSystemUptime",         "value",
            "reading",                "energy",                  "stationEnergy",            "evEnergy",
            "evAuxiliaryEnergy",      "auxiliaryEnergy",         "estimatedCableLoss",       "estimatedObcLoss",
            "residual",               "declaredResidual",        "combinedUncertainty",      "stationDelta",
            "evDelta",                "expectedLoss",            "uncertaintyBound",         "estimatedContactAndCableResistance",
            "maxCurrentObserved",     "voltage",                 "current",                  "power",
            "socPercent",             "batteryTemperature"
        };

        /// <summary>
        /// Subtrees whose descendants are never metrological, even where a
        /// property happens to share a metrological name such as "value".
        /// </summary>
        private static readonly HashSet<String> nonMetrologicalAncestors = new (StringComparer.Ordinal) {
            "signatures",      "stationCountersignatures", "publicKeys",       "description",
            "manufacturer",    "model",                    "software",         "triggerEventRef",
            "errors",          "warnings",                 "phenomena",        "acknowledgement",
            "signatureContext", "signatureInfos"
        };

        /// <summary>
        /// The uptime fields, which also accept an ISO 8601 duration as plain text.
        /// </summary>
        private static readonly HashSet<String> uptimeDurationFields = new (StringComparer.Ordinal) {
            "uptime", "evSystemUptime", "peerSystemUptime"
        };

        [GeneratedRegex(@"^P(?:([0-9]+)D)?(?:T(?:([0-9]+)H)?(?:([0-9]+)M)?(?:([0-9]+(?:\.[0-9]+)?)S)?)?$")]
        private static partial Regex ISODurationPattern();

        [GeneratedRegex(@"^\s*([+-]?[0-9]+(?:\.[0-9]+)?)(\s+\S.*)$", RegexOptions.Singleline)]
        private static partial Regex PlainMeasurementPattern();

        private const UInt16 WattHourId  = 2;
        private const UInt16 SecondId    = 8;
        private const UInt16 HourId      = 18;
        private const UInt16 MinuteId    = 19;
        private const UInt16 JouleId     = 20;
        private const UInt16 DayId       = 60;

        #endregion


        #region Metrological Text

        #region ParseMetrologicalDurationToMs (Text)

        /// <summary>
        /// A Metrological Text time quantity, e.g. "120 ms", "(120 ±25) ms" or
        /// "15 min", or an ISO 8601 duration, e.g. "P2DT4H11M12.340S", in exact
        /// milliseconds; null for anything else.
        /// </summary>
        /// <param name="Text">A duration.</param>
        public static ExactDecimal? ParseMetrologicalDurationToMs(String? Text)
        {

            if (Text is null || Text.Trim().Length == 0)
                return null;

            if (Text.StartsWith('P') && Text != "P" && Text != "PT")
            {

                var match = ISODurationPattern().Match(Text);

                if (match.Success)
                {

                    static ExactDecimal Part(Group Group)
                        => Group.Success ? ExactDecimal.Parse(Group.Value) : ExactDecimal.Zero;

                    return Part(match.Groups[1]).Times(86400000).
                               Plus(Part(match.Groups[2]).Times(3600000)).
                               Plus(Part(match.Groups[3]).Times(60000)).
                               Plus(Part(match.Groups[4]).Times(1000));

                }

            }

            if (!TryParseMetrologicalValue(Text, out var value) || !value.Unit.IsSimple)
                return null;

            var magnitude = MagnitudeOf(value.Value, value.Prefix);

            return value.Unit.SingleUnit.Numeric switch {
                       SecondId  => magnitude.Times(1000),
                       MinuteId  => magnitude.Times(60000),
                       HourId    => magnitude.Times(3600000),
                       DayId     => magnitude.Times(86400000),
                       _         => null
                   };

        }

        #endregion

        #region OffsetUncertaintyMs           (Text)

        /// <summary>
        /// The absolute uncertainty a time quantity states, in milliseconds:
        /// zero when it states none, null when the text is not a time quantity.
        /// </summary>
        /// <param name="Text">A time quantity, e.g. "(120 ±25) ms".</param>
        public static ExactDecimal? OffsetUncertaintyMs(String? Text)
        {

            var parsed = ParseMetrologicalMeasurement(Text);

            if (parsed is null)
                return null;

            var value = parsed.MetrologicalValue;

            if (!value.Uncertainty.HasValue)
                return ExactDecimal.Zero;

            var magnitude = MagnitudeOf(value.Uncertainty.Value.Value, value.Prefix);

            return parsed.UnitId switch {
                       SecondId  => magnitude.Times(1000),
                       MinuteId  => magnitude.Times(60000),
                       HourId    => magnitude.Times(3600000),
                       DayId     => magnitude.Times(86400000),
                       _         => null
                   };

        }

        #endregion

        #region ParseMetrologicalEnergyToKWh  (Text)

        /// <summary>
        /// A Metrological Text energy, e.g. "68.420 kWh" or "48210 Wh", in kWh;
        /// a recurring result keeps 34 significant digits, rounded half to even.
        /// </summary>
        /// <param name="Text">An energy.</param>
        public static ExactDecimal? ParseMetrologicalEnergyToKWh(String? Text)
        {

            var joules = ParseMetrologicalEnergyToJoules(Text);

            return joules.HasValue
                       ? EnergyQuantities.JoulesToKWh(joules.Value)
                       : null;

        }

        #endregion

        #region ParseMetrologicalEnergyToJoules(Text)

        /// <summary>
        /// A Metrological Text energy in exact joules; null for anything that
        /// is not a Wh or J reading.
        /// </summary>
        /// <param name="Text">An energy.</param>
        public static ExactDecimal? ParseMetrologicalEnergyToJoules(String? Text)

            => ParseMetrologicalMeasurement(Text)?.EnergyJoules;

        #endregion

        #region EnergyUncertaintyJoules       (Text)

        /// <summary>
        /// The absolute uncertainty an energy states, in joules, keeping its
        /// prefix; null when it states none or is not an energy.
        /// </summary>
        /// <param name="Text">An energy, e.g. "(48210.000 ±0.190) kWh, k=2".</param>
        public static ExactDecimal? EnergyUncertaintyJoules(String? Text)
        {

            var parsed = ParseMetrologicalMeasurement(Text);

            if (parsed is null || !parsed.MetrologicalValue.Uncertainty.HasValue || !parsed.EnergyJoules.HasValue)
                return null;

            var amount = MagnitudeOf(parsed.MetrologicalValue.Uncertainty.Value.Value, parsed.MetrologicalValue.Prefix);

            return parsed.UnitId == WattHourId
                       ? EnergyQuantities.WattHoursToJoules(amount)
                       : amount;

        }

        #endregion

        #region ParseMetrologicalMeasurement  (Text)

        /// <summary>
        /// Any Metrological Text measurement, e.g. "(48210.000 ±0.190) kWh, k=2",
        /// "-22.4 kW" or "800.5 V"; null when it is none.
        /// </summary>
        /// <param name="Text">A measurement.</param>
        public static ParsedMetrologicalMeasurement? ParseMetrologicalMeasurement(String? Text)
        {

            if (Text is null || Text.Trim().Length == 0)
                return null;

            ExactDecimal magnitudeBase;

            if (TryParseMetrologicalValue(Text, out var value))
                magnitudeBase = MagnitudeOf(value.Value, value.Prefix);

            // A plain magnitude with more significant digits than System.Decimal
            // holds, e.g. a 30-digit energy register: Styx only reads the unit,
            // the magnitude is taken exactly from the text, like decimal.js does.
            else if (PlainMeasurementPattern().Match(Text) is { Success: true } plain &&
                     plain.Groups[1].Value.Count(Char.IsAsciiDigit) > 28                &&
                     TryParseMetrologicalValue("1" + plain.Groups[2].Value, out value)  &&
                     ExactDecimal.TryParse(plain.Groups[1].Value.TrimStart('+'), out var exactMagnitude))
                magnitudeBase = exactMagnitude.ScaleByPowerOfTen(value.Prefix.Exponent);

            else
                return null;

            if (!value.Unit.IsSimple)
                return new ParsedMetrologicalMeasurement(value, null, magnitudeBase, null, null);

            var unit          = value.Unit.SingleUnit;

            ExactDecimal? energyJoules = unit.Numeric switch {
                                             WattHourId  => EnergyQuantities.WattHoursToJoules(magnitudeBase),
                                             JouleId     => magnitudeBase,
                                             _           => null
                                         };

            return new ParsedMetrologicalMeasurement(value, energyJoules, magnitudeBase, unit.Numeric, unit.Symbol);

        }

        #endregion

        #region FormatMsAsMetrologicalText    (Milliseconds)

        /// <summary>
        /// Exact milliseconds as Metrological Text, e.g. "120 ms".
        /// </summary>
        /// <param name="Milliseconds">Milliseconds.</param>
        public static String FormatMsAsMetrologicalText(ExactDecimal Milliseconds)

            => $"{Milliseconds} ms";

        #endregion

        #region FormatKWhAsMetrologicalText   (KWh)

        /// <summary>
        /// Exact kWh as Metrological Text in plain notation, e.g. "68.42 kWh".
        /// </summary>
        /// <param name="KWh">Kilowatt-hours.</param>
        public static String FormatKWhAsMetrologicalText(ExactDecimal KWh)

            => $"{KWh.ToFixed()} kWh";

        #endregion

        #region (internal) TryParseMetrologicalValue(Text, out Value)

        /// <summary>
        /// Parse Metrological Text, never throwing.
        /// </summary>
        internal static Boolean TryParseMetrologicalValue(String Text, out MetrologicalValue Value)
            => TryParseMetrologicalValue(Text, out Value, out _);

        /// <summary>
        /// Parse Metrological Text, never throwing, and say why it failed.
        /// </summary>
        internal static Boolean TryParseMetrologicalValue(String Text, out MetrologicalValue Value, out String? ErrorResponse)
        {

            try
            {
                return MetrologicalValue.TryParse(Text, out Value, out ErrorResponse);
            }
            catch (Exception exception)
            {
                Value          = default;
                ErrorResponse  = exception.Message;
                return false;
            }

        }

        #endregion

        #region (private) MagnitudeOf(Value, Prefix)

        private static ExactDecimal MagnitudeOf(Decimal Value, SIPrefix Prefix)

            => ExactDecimal.From(Value).ScaleByPowerOfTen(Prefix.Exponent);

        #endregion

        #region (internal) SameUnitQuantity(Left, Right)

        /// <summary>
        /// Whether two unit expressions are the same product of unit powers,
        /// whatever their prefix and order.
        /// </summary>
        internal static Boolean SameUnitQuantity(UnitExpression Left, UnitExpression Right)
        {

            static String[] Normalise(UnitExpression Unit)
                => [ .. Unit.Factors.Select(factor => $"{factor.Unit.Numeric}^{factor.Numerator}/{factor.Denominator}").Order(StringComparer.Ordinal) ];

            return Normalise(Left).SequenceEqual(Normalise(Right));

        }

        #endregion

        #endregion


        #region Schema paths

        #region IsCTREVMetrologicalPath(Path)

        /// <summary>
        /// Whether the given CTR-EV path, a list of property names (String) and
        /// array positions (Int32), denotes a metrological quantity.
        /// </summary>
        /// <param name="Path">The path from the root of the object.</param>
        public static Boolean IsCTREVMetrologicalPath(IReadOnlyList<Object> Path)
        {

            if (Path.Count == 0 || Path[^1] is not String lastKey)
                return false;

            for (var i = 0; i < Path.Count - 1; i++)
                if (Path[i] is String segment && nonMetrologicalAncestors.Contains(segment))
                    return false;

            var parentKey = Path.Count >= 2 ? Path[^2] : null;

            if (parentKey is "comparisonSummary")
                return true;

            if (lastKey == "interval")
                return parentKey is "recurrence";

            return CTREVMetrologicalFields.Contains(lastKey);

        }

        #endregion

        #region ToJSONPointer(Path)

        /// <summary>
        /// The RFC 6901 JSON Pointer of the given path.
        /// </summary>
        /// <param name="Path">The path from the root of the object.</param>
        public static String ToJSONPointer(IEnumerable<Object> Path)
        {

            var pointer = new StringBuilder();

            foreach (var segment in Path)
                pointer.Append('/').Append((segment.ToString() ?? "").Replace("~", "~0").Replace("/", "~1"));

            return pointer.ToString();

        }

        #endregion

        #region (private) IsValidISO8601Duration(Text)

        private static Boolean IsValidISO8601Duration(String Text)
        {
            var trimmed = Text.Trim();
            return trimmed != "P" && trimmed != "PT" && ISODurationPattern().IsMatch(trimmed);
        }

        #endregion

        #endregion


        #region Metrological CBOR

        #region EncodeEVObjectToMcbor(Value, JCSSignaturePolicy = Strict)

        /// <summary>
        /// Encode a CTR-EV JSON object as deterministic Metrological CBOR, with
        /// every schema-selected quantity as tag 44252.
        /// </summary>
        /// <param name="Value">A CTR-EV object, e.g. an EV confirmation.</param>
        /// <param name="JCSSignaturePolicy">What to do with JCS signatures the object carries.</param>
        /// <exception cref="EVMcborValidationException">When a metrological field is invalid, or when the round trip would break existing JCS signatures under the strict policy.</exception>
        public static Byte[] EncodeEVObjectToMcbor(JToken                     Value,
                                                   EVMcborJCSSignaturePolicy  JCSSignaturePolicy = EVMcborJCSSignaturePolicy.Strict)
        {

            var target = JCSSignaturePolicy == EVMcborJCSSignaturePolicy.StripSignatures
                             ? StripJCSSignatures(Value)
                             : Value;

            var issues = new List<EVMcborFieldIssue>();
            ValidateJSONMetrologicalFields(target, [], issues);

            if (issues.Count > 0)
                throw new EVMcborValidationException(
                          "Invalid CTR-EV metrological field(s): " + String.Join("; ", issues.Select(issue => issue.Reason)),
                          issues
                      );

            var encoded = ToCBOR(target, []).ToByteArray(CBORWriterOptions.Canonical);

            if (JCSSignaturePolicy == EVMcborJCSSignaturePolicy.Strict && HasJCSSignatures(target))
            {

                var roundTripped = CBORJSON.ToJSON(CBORValue.Parse(encoded));

                if (!JCS.ToUTF8Bytes(target).AsSpan().SequenceEqual(JCS.ToUTF8Bytes(roundTripped)))
                {
                    var issue = new EVMcborFieldIssue(
                                    "",
                                    "mCBOR conversion altered the lexical JSON representation covered by existing JCS signatures; re-sign with COSE (jcsSignaturePolicy: 'stripSignatures') or normalize inputs before signing"
                                );
                    throw new EVMcborValidationException(issue.Reason, [ issue ]);
                }

            }

            return encoded;

        }

        #endregion

        #region DecodeMcborToEVObject(Bytes, StrictMetrologicalTags = true)

        /// <summary>
        /// Decode Metrological CBOR into its JSON representation, with canonical
        /// Metrological Text strings.
        /// </summary>
        /// <param name="Bytes">Metrological CBOR.</param>
        /// <param name="StrictMetrologicalTags">Whether every schema-selected metrological field must be a tag 44252 (ISO 8601 uptimes excepted).</param>
        /// <exception cref="EVMcborValidationException">When a metrological field is not encoded as tag 44252.</exception>
        public static JToken DecodeMcborToEVObject(Byte[]   Bytes,
                                                   Boolean  StrictMetrologicalTags = true)
        {

            var ast = CBORValue.Parse(Bytes);

            if (StrictMetrologicalTags)
            {

                var issues = new List<EVMcborFieldIssue>();
                ValidateCBORMetrologicalTags(ast, [], issues);

                if (issues.Count > 0)
                    throw new EVMcborValidationException(
                              "Invalid CTR-EV mCBOR encoding: " + String.Join("; ", issues.Select(issue => issue.Reason)),
                              issues
                          );

            }

            return CBORJSON.ToJSON(ast);

        }

        #endregion


        #region (private) HasJCSSignatures              (Value)

        private static Boolean HasJCSSignatures(JToken? Value)
        {

            if (Value is JArray array)
                return array.Any(HasJCSSignatures);

            if (Value is not JObject obj)
                return false;

            if ((obj["signatures"]               is JArray signatures        && signatures.       Count > 0) ||
                (obj["stationCountersignatures"] is JArray countersignatures && countersignatures.Count > 0))
                return true;

            return obj.Properties().Any(property => HasJCSSignatures(property.Value));

        }

        #endregion

        #region (private) StripJCSSignatures            (Value)

        private static JToken StripJCSSignatures(JToken Value)
        {

            if (Value is JArray array)
                return new JArray(array.Select(StripJCSSignatures));

            if (Value is not JObject obj)
                return Value.DeepClone();

            var copy = new JObject();

            foreach (var property in obj.Properties())
                if (property.Name is not "signatures" and not "stationCountersignatures")
                    copy.Add(property.Name, StripJCSSignatures(property.Value));

            return copy;

        }

        #endregion

        #region (private) ValidateJSONMetrologicalFields(Node, Path, Issues)

        private static void ValidateJSONMetrologicalFields(JToken?                  Node,
                                                           List<Object>             Path,
                                                           List<EVMcborFieldIssue>  Issues)
        {

            if (EVJSON.IsNullish(Node))
                return;

            if (Node is JArray array)
            {
                for (var i = 0; i < array.Count; i++)
                {
                    Path.Add(i);
                    ValidateJSONMetrologicalFields(array[i], Path, Issues);
                    Path.RemoveAt(Path.Count - 1);
                }
                return;
            }

            if (Node is JObject obj)
            {
                foreach (var property in obj.Properties())
                {
                    Path.Add(property.Name);
                    ValidateJSONMetrologicalFields(property.Value, Path, Issues);
                    Path.RemoveAt(Path.Count - 1);
                }
                return;
            }

            if (!IsCTREVMetrologicalPath(Path))
                return;

            var pointer = ToJSONPointer(Path);

            if (Node!.Type != JTokenType.String)
            {
                Issues.Add(new EVMcborFieldIssue(
                               pointer,
                               $"Metrological field at \"{pointer}\" must be a Metrological Text string, got {JSTypeOf(Node)}"
                           ));
                return;
            }

            var text = Node.Value<String>()!;

            if (Path[^1] is String lastKey && uptimeDurationFields.Contains(lastKey) && IsValidISO8601Duration(text))
                return;

            if (!TryParseMetrologicalValue(text, out _, out var errorResponse))
                Issues.Add(new EVMcborFieldIssue(
                               pointer,
                               $"Invalid Metrological Text at \"{pointer}\": {errorResponse}"
                           ));

        }

        #endregion

        #region (private) ValidateCBORMetrologicalTags  (Node, Path, Issues)

        private static void ValidateCBORMetrologicalTags(CBORValue                Node,
                                                         List<Object>             Path,
                                                         List<EVMcborFieldIssue>  Issues)
        {

            if (Node.Kind == CBORValueKind.Array)
            {
                var items = Node.AsArray();
                for (var i = 0; i < items.Count; i++)
                {
                    Path.Add(i);
                    ValidateCBORMetrologicalTags(items[i], Path, Issues);
                    Path.RemoveAt(Path.Count - 1);
                }
                return;
            }

            if (Node.Kind == CBORValueKind.Map)
            {
                foreach (var entry in Node.AsMap())
                {
                    if (entry.Key.Kind != CBORValueKind.TextString)
                        continue;
                    Path.Add(entry.Key.AsText());
                    ValidateCBORMetrologicalTags(entry.Value, Path, Issues);
                    Path.RemoveAt(Path.Count - 1);
                }
                return;
            }

            if (!IsCTREVMetrologicalPath(Path))
                return;

            var pointer = ToJSONPointer(Path);

            if (Node.Kind == CBORValueKind.Tagged && Node.Tag == CBORTag.MetrologicalValue)
                return;

            if (Path[^1] is String lastKey &&
                uptimeDurationFields.Contains(lastKey) &&
                Node.Kind == CBORValueKind.TextString &&
                IsValidISO8601Duration(Node.AsText()))
            {
                return;
            }

            if (Node.Kind is CBORValueKind.Null or CBORValueKind.Undefined)
                return;

            Issues.Add(new EVMcborFieldIssue(
                           pointer,
                           Node.Kind == CBORValueKind.TextString
                               ? $"Metrological field at \"{pointer}\" must be encoded with CBOR Tag 44252, not plain text"
                               : $"Metrological field at \"{pointer}\" must be encoded with CBOR Tag 44252, got CBOR {CBORTypeName(Node)}"
                       ));

        }

        #endregion

        #region (private) ToCBOR                        (JSON, Path)

        /// <summary>
        /// JSON to CBOR the way upstream does it: map keys in deterministic
        /// order, JavaScript integers as integers, every other number as a
        /// float, and a string on a metrological path as tag 44252.
        /// </summary>
        private static CBORValue ToCBOR(JToken? JSON, List<Object> Path)
        {

            switch (JSON?.Type)
            {

                case null:
                case JTokenType.Null:
                case JTokenType.Undefined:
                    return CBORValue.Null;

                case JTokenType.Boolean:
                    return CBORValue.FromBoolean(JSON.Value<Boolean>());

                case JTokenType.Integer:
                {
                    var integer = ((JValue) JSON).Value switch {
                                      BigInteger big  => big,
                                      UInt64 unsigned => new BigInteger(unsigned),
                                      var other       => new BigInteger(Convert.ToInt64(other, System.Globalization.CultureInfo.InvariantCulture))
                                  };
                    // JavaScript reads integers beyond 2^53 as the nearest double.
                    return BigInteger.Abs(integer) <= (BigInteger.One << 53)
                               ? CBORValue.FromBigInteger(integer)
                               : NumberToCBOR((Double) integer);
                }

                case JTokenType.Float:
                    return NumberToCBOR(JSON.Value<Double>());

                case JTokenType.String:
                {

                    var text = JSON.Value<String>()!;

                    if (IsCTREVMetrologicalPath(Path) &&
                        !(Path[^1] is String lastKey && uptimeDurationFields.Contains(lastKey) && IsValidISO8601Duration(text)) &&
                        TryParseMetrologicalValue(text, out var value))
                    {
                        return value.ToCBOR();
                    }

                    return CBORValue.FromText(text);

                }

                case JTokenType.Array:
                {
                    var items = new List<CBORValue>();
                    var array = (JArray) JSON;
                    for (var i = 0; i < array.Count; i++)
                    {
                        Path.Add(i);
                        items.Add(ToCBOR(array[i], Path));
                        Path.RemoveAt(Path.Count - 1);
                    }
                    return CBORValue.FromArray(items);
                }

                case JTokenType.Object:
                {
                    var entries = new List<KeyValuePair<CBORValue, CBORValue>>();
                    foreach (var property in ((JObject) JSON).Properties())
                    {
                        Path.Add(property.Name);
                        entries.Add(new (CBORValue.FromText(property.Name), ToCBOR(property.Value, Path)));
                        Path.RemoveAt(Path.Count - 1);
                    }
                    return CBORValue.FromMap(entries);
                }

                default:
                    return CBORValue.FromText(JSON.ToString());

            }

        }

        private static CBORValue NumberToCBOR(Double Value)
        {

            if (!Double.IsFinite(Value))
                throw new EVMcborValidationException($"{Value} is not a JSON number!", []);

            return Math.Floor(Value) == Value && !(Value == 0 && Double.IsNegative(Value))
                       ? CBORValue.FromBigInteger(new BigInteger(Value))
                       : CBORValue.FromDouble(Value);

        }

        #endregion

        #region (private) JSTypeOf / CBORTypeName

        private static String JSTypeOf(JToken Node)

            => Node.Type switch {
                   JTokenType.Integer or JTokenType.Float  => "number",
                   JTokenType.Boolean                      => "boolean",
                   JTokenType.String                       => "string",
                   _                                       => "object"
               };

        private static String CBORTypeName(CBORValue Node)

            => Node.Kind switch {
                   CBORValueKind.UnsignedInteger or CBORValueKind.NegativeInteger                 => "int",
                   CBORValueKind.HalfFloat or CBORValueKind.SingleFloat or CBORValueKind.DoubleFloat => "float",
                   CBORValueKind.Boolean                                                         => "bool",
                   CBORValueKind.ByteString                                                      => "bytes",
                   CBORValueKind.TextString                                                      => "text",
                   CBORValueKind.Tagged                                                          => "tag",
                   CBORValueKind.SimpleValue                                                     => "simple",
                   _                                                                             => Node.Kind.ToString().ToLowerInvariant()
               };

        #endregion

        #endregion


        #region COSE

        #region SignEVObjectCOSE        (Value, EVKey, ...)

        /// <summary>
        /// Encode a CTR-EV object as Metrological CBOR and sign it as a tagged
        /// COSE_Sign1 message.
        /// </summary>
        /// <param name="Value">A CTR-EV object.</param>
        /// <param name="EVKey">The EV's private COSE key, which must name its algorithm.</param>
        /// <param name="JCSSignaturePolicy">What to do with JCS signatures the object carries.</param>
        /// <param name="ExternalAAD">Optional external additional authenticated data.</param>
        /// <param name="DetachPayload">Whether to leave the payload out of the message.</param>
        public static Byte[] SignEVObjectCOSE(JToken                     Value,
                                              COSEKey                    EVKey,
                                              EVMcborJCSSignaturePolicy  JCSSignaturePolicy  = EVMcborJCSSignaturePolicy.Strict,
                                              Byte[]?                    ExternalAAD         = null,
                                              Boolean                    DetachPayload       = false)

            => COSESign1.Sign(
                   EncodeEVObjectToMcbor(Value, JCSSignaturePolicy),
                   EVKey,
                   ExternalAAD,
                   DetachPayload,
                   CanonicalizePayload: false
               ).ToByteArray();

        #endregion

        #region CountersignEVObjectCOSE (COSEBytes, StationKey, ...)

        /// <summary>
        /// Attach an RFC 9338 CounterSignatureV2 (header label 11), covering the
        /// payload, the protected header and the EV's signature, to a COSE_Sign1
        /// CTR-EV message.
        /// </summary>
        /// <param name="COSEBytes">A COSE_Sign1 message.</param>
        /// <param name="StationKey">The station's private COSE key, which must name its algorithm.</param>
        /// <param name="DetachedPayload">The payload, when the message carries a detached one.</param>
        /// <param name="ExternalAAD">Optional external additional authenticated data.</param>
        public static Byte[] CountersignEVObjectCOSE(Byte[]   COSEBytes,
                                                     COSEKey  StationKey,
                                                     Byte[]?  DetachedPayload  = null,
                                                     Byte[]?  ExternalAAD      = null)

            => COSESign1.Parse(COSEBytes).
                   AddCountersignature(
                       StationKey.ToPrivateKey(),
                       StationKey.Algorithm ?? throw new ArgumentException("The station key does not name its algorithm!", nameof(StationKey)),
                       StationKey.KeyIdentifier,
                       ExternalAAD,
                       DetachedPayload
                   ).ToByteArray();

        #endregion

        #region VerifyEVObjectCOSE      (COSEBytes, EVPublicKey, StationPublicKey = null, ...)

        /// <summary>
        /// Verify a COSE_Sign1 CTR-EV object against the EV's key and, when a
        /// station key is given, every station countersignature. Never throws
        /// on untrusted input.
        /// </summary>
        /// <param name="COSEBytes">A COSE_Sign1 message.</param>
        /// <param name="EVPublicKey">The EV's public COSE key.</param>
        /// <param name="StationPublicKey">The station's public COSE key.</param>
        /// <param name="ExternalAAD">Optional external additional authenticated data.</param>
        /// <param name="DetachedPayload">The payload, when the message carries a detached one.</param>
        /// <param name="StrictMetrologicalTags">Whether every metrological field of the payload must be a tag 44252.</param>
        public static EVObjectCOSEVerificationResult VerifyEVObjectCOSE(Byte[]    COSEBytes,
                                                                        COSEKey   EVPublicKey,
                                                                        COSEKey?  StationPublicKey         = null,
                                                                        Byte[]?   ExternalAAD              = null,
                                                                        Byte[]?   DetachedPayload          = null,
                                                                        Boolean   StrictMetrologicalTags   = true)
        {

            COSESign1 parsed;

            try
            {
                parsed = COSESign1.Parse(COSEBytes);
            }
            catch (Exception exception)
            {
                return new EVObjectCOSEVerificationResult(false, false, [], 0, FailureReason: exception.Message);
            }

            String? algorithmName;

            try
            {
                algorithmName = parsed.Algorithm?.Name;
            }
            catch (Exception exception)
            {
                return new EVObjectCOSEVerificationResult(false, false, [], 0, FailureReason: "Malformed COSE header algorithm: " + exception.Message);
            }

            Boolean primaryVerified;
            String? primaryFailureReason = null;

            try
            {
                primaryVerified = parsed.Verify(EVPublicKey, out var errorResponse, ExternalAAD, DetachedPayload);
                if (!primaryVerified)
                    primaryFailureReason = errorResponse;
            }
            catch (Exception exception)
            {
                primaryVerified       = false;
                primaryFailureReason  = "COSE primary signature verification error: " + exception.Message;
            }

            IReadOnlyList<COSESignature> rawCountersignatures;

            try
            {
                rawCountersignatures = parsed.Countersignatures;
            }
            catch (Exception exception)
            {
                return new EVObjectCOSEVerificationResult(false, primaryVerified, [], 0, algorithmName, FailureReason: "Malformed COSE countersignature header: " + exception.Message);
            }

            var countersignatures = new List<EVObjectCOSECountersignatureResult>();

            for (var i = 0; i < rawCountersignatures.Count; i++)
            {

                var countersignature = rawCountersignatures[i];
                String? countersignatureAlgorithm;

                try
                {
                    countersignatureAlgorithm = countersignature.Algorithm?.Name;
                }
                catch (Exception exception)
                {
                    countersignatures.Add(new (i, false, Reason: "Malformed countersignature algorithm header: " + exception.Message));
                    continue;
                }

                if (StationPublicKey is null)
                {
                    countersignatures.Add(new (i, false, countersignatureAlgorithm, "No station public key provided"));
                    continue;
                }

                try
                {

                    if (!StationPublicKey.TryToPublicKey(out var stationKey, out var keyError))
                    {
                        countersignatures.Add(new (i, false, countersignatureAlgorithm, keyError));
                        continue;
                    }

                    var verified = parsed.VerifyCountersignature(countersignature,
                                                                 stationKey,
                                                                 out var errorResponse,
                                                                 ExternalAAD,
                                                                 DetachedPayload,
                                                                 StationPublicKey.Algorithm);

                    countersignatures.Add(new (i, verified, countersignatureAlgorithm, verified ? null : errorResponse));

                }
                catch (Exception exception)
                {
                    countersignatures.Add(new (i, false, countersignatureAlgorithm, "Countersignature verification error: " + exception.Message));
                }

            }

            Boolean? countersignatureVerified = StationPublicKey is not null && rawCountersignatures.Count > 0
                                                    ? countersignatures.Any(entry => entry.Verified)
                                                    : null;

            if (!primaryVerified)
                return new EVObjectCOSEVerificationResult(false, false, countersignatures, rawCountersignatures.Count, algorithmName,
                                                          FailureReason:            primaryFailureReason ?? "Primary COSE signature verification failed",
                                                          CountersignatureVerified: countersignatureVerified);

            var effectivePayload = parsed.Payload ?? DetachedPayload;

            if (effectivePayload is null)
                return new EVObjectCOSEVerificationResult(false, true, countersignatures, rawCountersignatures.Count, algorithmName,
                                                          FailureReason:            "COSE message has a detached payload, but no detachedPayload was provided for decoding",
                                                          CountersignatureVerified: countersignatureVerified);

            try
            {
                return new EVObjectCOSEVerificationResult(true, true, countersignatures, rawCountersignatures.Count, algorithmName,
                                                          Payload:                  DecodeMcborToEVObject(effectivePayload, StrictMetrologicalTags),
                                                          CountersignatureVerified: countersignatureVerified);
            }
            catch (Exception exception)
            {
                return new EVObjectCOSEVerificationResult(false, true, countersignatures, rawCountersignatures.Count, algorithmName,
                                                          FailureReason:            exception.Message,
                                                          CountersignatureVerified: countersignatureVerified);
            }

        }

        #endregion

        #endregion

    }

}
