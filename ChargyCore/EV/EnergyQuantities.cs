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

using System.Numerics;

using Newtonsoft.Json.Linq;

#endregion

namespace cloud.charging.open.chargy.EV
{

    /// <summary>Exact result or a stable diagnostic. Missing energy never denotes zero.</summary>
    public sealed record EnergyResult(ExactDecimal? Joules, String? Issue = null);

    /// <summary>Decision on an import limit, with the exact threshold in joules.</summary>
    public sealed record EnergyDecision(String Result, String Reason, ExactDecimal? Threshold);

    /// <summary>
    /// Exact energy arithmetic in joules.
    ///
    /// Station readings come as a number, a unit and a power-of-ten scale; EV
    /// readings come as Metrological Text. Both are brought to exact joules,
    /// subtracted without any rounding, and only the displayed kWh value is
    /// ever rounded.
    /// </summary>
    public static class EnergyQuantities
    {

        #region Data

        /// <summary>
        /// The largest decimal exponent a Metrological CBOR value may have.
        /// </summary>
        public const Int32 MaxDecimalExponent  = 10000;

        /// <summary>
        /// The largest number of mantissa digits a Metrological CBOR value may have.
        /// </summary>
        public const Int32 MaxMantissaDigits   = 1000;

        private const String EDL40SessionContext  = "https://open.charging.cloud/contexts/SessionSignatureFormats/EDL40+json";
        private const String PCDFSessionContext   = "https://open.charging.cloud/contexts/SessionSignatureFormats/PCDF+json";

        #endregion


        #region SubtractQuantities (Last, First)

        /// <summary>
        /// The exact difference Last - First.
        /// </summary>
        /// <param name="Last">The minuend.</param>
        /// <param name="First">The subtrahend.</param>
        public static ExactDecimal SubtractQuantities(ExactDecimal Last, ExactDecimal First)

            => Last - First;

        #endregion

        #region WattHoursToJoules  (WattHours)

        /// <summary>
        /// The exact number of joules of the given watt-hours.
        /// </summary>
        /// <param name="WattHours">Watt-hours.</param>
        public static ExactDecimal WattHoursToJoules(ExactDecimal WattHours)

            => WattHours * 3600;

        #endregion

        #region JoulesToKWh        (Joules)

        /// <summary>
        /// The given joules in kWh: exact whenever the quotient terminates,
        /// otherwise rounded half to even to 34 significant digits.
        /// </summary>
        /// <param name="Joules">Joules.</param>
        public static ExactDecimal JoulesToKWh(ExactDecimal Joules)
        {

            // Removing powers of ten leaves 9 as the only possible recurring divisor.
            if (!BigInteger.Remainder(Joules.Mantissa, 9).IsZero)
                return Joules.Divide(3600000, ExactDecimal.DisplayPrecision, MidpointRounding.ToEven);

            // 3600000 = 2^7 · 3^2 · 5^5: the quotient of a multiple of 9 terminates
            // within the dividend's digits plus seven more.
            return Joules.Divide(3600000, Joules.SignificantDigits + 16, MidpointRounding.ToEven);

        }

        #endregion

        #region StationEnergyJoules(Value, Unit, Scale, Encoded = null)

        /// <summary>
        /// A station reading in exact joules, or null when its unit is not an
        /// energy unit or its numbers are out of bounds.
        /// </summary>
        /// <param name="Value">The reading as a JSON number or decimal string.</param>
        /// <param name="Unit">The unit, e.g. "kWh", "Wh", "mWh", "MJ".</param>
        /// <param name="Scale">The power of ten the reading is scaled with.</param>
        /// <param name="Encoded">The DLMS/COSEM unit code, used when no unit is given (30 = Wh).</param>
        public static ExactDecimal? StationEnergyJoules(JToken?  Value,
                                                        String?  Unit,
                                                        Int64    Scale,
                                                        Double?  Encoded = null)
        {

            return NormalizeEnergy(Value, Unit, Scale, Encoded).Joules;
        }

        /// <summary>
        /// A station reading in exact joules, or null when its unit is not an
        /// energy unit or its numbers are out of bounds.
        /// </summary>
        /// <param name="Value">The reading.</param>
        /// <param name="Unit">The unit, e.g. "kWh", "Wh", "mWh", "MJ".</param>
        /// <param name="Scale">The power of ten the reading is scaled with.</param>
        /// <param name="Encoded">The DLMS/COSEM unit code, used when no unit is given (30 = Wh).</param>
        public static ExactDecimal? StationEnergyJoules(ExactDecimal  Value,
                                                        String?       Unit,
                                                        Int64         Scale,
                                                        Double?       Encoded = null)
        {

            return Normalize(Value, Unit, Scale, Encoded).Joules;
        }

        private static EnergyResult Failure(String issue) => new(null, issue);

        /// <summary>
        /// The energy unit a text names, e.g. "Wh" for "WATT_HOUR", or null when it names none.
        /// </summary>
        /// <param name="Unit">A unit, e.g. "kWh".</param>
        internal static String? EnergyUnitOf(String Unit) => Resolve(Unit, null).Symbol;

        private static (String? Symbol, String? Issue) Resolve(String? unit, Double? encoded)
        {
            var family = encoded switch { 30 => "Wh", 22 or 25 => "J", _ => null };
            if (encoded.HasValue && family is null)
                return (null, "ENERGY_UNIT_UNKNOWN");

            var text = unit?.Trim();
            if (String.IsNullOrEmpty(text))
                return (family, family is null ? "ENERGY_UNIT_MISSING" : null);

            var symbol = text.ToLowerInvariant() switch {
                "wh" or "watt_hour" => "Wh",
                "kwh" or "kilowatt_hour" => "kWh",
                "j" or "joule" => "J",
                "kj" or "kilojoule" => "kJ",
                "megawatt_hour" => "MWh",
                "milliwatt_hour" => "mWh",
                "megajoule" => "MJ",
                "millijoule" => "mJ",
                "mwh" or "mj" when text is "MWh" or "mWh" or "MJ" or "mJ" => text,
                _ => null
            };
            if (symbol is null)
                return (null, text.ToLowerInvariant() is "mwh" or "mj" ? "ENERGY_UNIT_AMBIGUOUS" : "ENERGY_UNIT_UNKNOWN");
            if (family is not null && !symbol.EndsWith(family, StringComparison.Ordinal))
                return (null, "ENERGY_UNIT_CONFLICT");
            return (symbol, null);
        }

        private static EnergyResult Bounded(ExactDecimal value)
        {
            var digits = value.SignificantDigits;
            if (digits > MaxMantissaDigits || (Int64) digits + value.Exponent > MaxMantissaDigits ||
                value.Exponent < -MaxDecimalExponent)
                return Failure("ENERGY_OUT_OF_RANGE");
            return new(value);
        }

        private static EnergyResult Normalize(ExactDecimal value, String? unit, Int64 scale, Double? encoded)
        {
            var (symbol, issue) = Resolve(unit, encoded);
            if (issue is not null)
                return Failure(issue);
            if (scale is < -MaxDecimalExponent or > MaxDecimalExponent)
                return Failure("ENERGY_INVALID_SCALE");
            if (Math.Abs((Int64) value.Exponent + value.SignificantDigits - 1) > MaxDecimalExponent ||
                value.SignificantDigits > MaxMantissaDigits)
                return Failure("ENERGY_OUT_OF_RANGE");

            ExactDecimal factor = symbol switch {
                "Wh" => 3600, "kWh" => 3600000, "MWh" => 3600000000L, "mWh" => new ExactDecimal(36, -1),
                "J" => 1, "kJ" => 1000, "MJ" => 1000000, "mJ" => new ExactDecimal(1, -3),
                _ => throw new InvalidOperationException()
            };
            return Bounded(value.ScaleByPowerOfTen((Int32) scale) * factor);
        }

        /// <summary>Resolve the unit family and decimal scale without altering signed input.</summary>
        public static EnergyResult NormalizeEnergy(JToken? value, String? unit, Int64 scale, Double? encoded = null)
        {
            if (Resolve(unit, encoded).Issue is String issue)
                return Failure(issue);
            if (value is not JValue scalar || value.Type is not (JTokenType.Integer or JTokenType.Float or JTokenType.String))
                return Failure("ENERGY_INVALID_VALUE");
            if (scalar.Value is Double number && (!Double.IsFinite(number) || Math.Abs(number) > 9007199254740991))
                return Failure("ENERGY_INVALID_VALUE");
            var text = value.Type == JTokenType.String ? value.Value<String>() : value.ToString(Newtonsoft.Json.Formatting.None);
            return ExactDecimal.TryParse(text, out var raw) ? Normalize(raw, unit, scale, encoded) : Failure("ENERGY_INVALID_VALUE");
        }

        /// <summary>Evaluate the exclusion rule directly in joules before display rounding.</summary>
        public static EnergyDecision AssessImportLimit(ExactDecimal delta, String? op, ExactDecimal? threshold)
        {
            if (delta < 0)
                return new("implausible", "ENERGY_NEGATIVE_IMPORT", null);
            if (threshold is not { } limit || op is not (">" or ">=" or "<" or "<=" or "=" or "=="))
                return new("not-evaluated", "ENERGY_RULE_UNAVAILABLE", threshold);
            var matched = op switch {
                ">" => delta > limit, ">=" => delta >= limit, "<" => delta < limit, "<=" => delta <= limit,
                _ => delta == limit
            };
            return matched ? new("implausible", "ENERGY_RULE_MATCHED", limit)
                           : new("plausible", "ENERGY_RULE_NOT_MATCHED", limit);
        }

        /// <summary>Recognize active import and export registers, preferring OBIS to legacy names.</summary>
        public static String? StationEnergyDirection(JObject measurement)
        {
            if (ChargyLib.ObisEnergyDirection(EVJSON.Str(measurement["obis"])) is { } direction)
                return direction;
            return EVJSON.Str(measurement["name"]) switch {
                "ENERGY_TOTAL" or "ENERGY_CHARGED" => "charge",
                "ENERGY_DISCHARGED" or "BPT_ENERGY_DISCHARGED" => "discharge",
                _ => ImportedEnergyPhenomenon(measurement) is null ? null : "charge"
            };
        }

        #endregion

        #region ImportedEnergyPhenomenon(Measurement)

        /// <summary>
        /// The phenomenon of a station measurement that carries imported
        /// active energy, if any.
        /// </summary>
        /// <param name="Measurement">A station measurement.</param>
        public static JObject? ImportedEnergyPhenomenon(JObject Measurement)

            => EVJSON.Objects(Measurement["phenomena"]).
                   FirstOrDefault(item => EVJSON.Str(item["value"]) == "value" ||
                                          EVJSON.Str(item["name"])  == "Real Energy Imported");

        #endregion

        #region StationReadingJoules    (Session, Measurement, Sample)

        /// <summary>
        /// A station reading in exact joules, taking the measurement's unit,
        /// scale, phenomenon and format into account.
        /// </summary>
        /// <param name="Session">The charging session.</param>
        /// <param name="Measurement">The station measurement.</param>
        /// <param name="Sample">One of its values.</param>
        public static ExactDecimal? StationReadingJoules(JObject  Session,
                                                         JObject  Measurement,
                                                         JObject  Sample)
        {

            return StationReadingEnergy(Session, Measurement, Sample).Joules;
        }

        /// <summary>
        /// A per-reading chargeIT descriptor ("emhUnit") is never an alternative source
        /// for the signed DLMS code and scale: it must equal those of the displayed
        /// measurement. Missing values compare like JavaScript's undefined.
        /// </summary>
        /// <param name="EmhUnit">The per-reading descriptor, if any.</param>
        /// <param name="UnitEncoded">The measurement's unit code, if any.</param>
        /// <param name="Scale">The measurement's scale, if any.</param>
        public static Boolean EmhUnitMatchesMeasurement(JToken? EmhUnit, JToken? UnitEncoded, JToken? Scale)
        {
            if (EmhUnit is null)
                return true;
            static Boolean Same(JToken? a, JToken? b)
                => (a is null || b is null) ? a is null && b is null : EVJSON.StrictEquals(a, b);
            return EmhUnit is JObject unit && Same(unit["unitEncoded"], UnitEncoded) && Same(unit["scale"], Scale);
        }

        /// <summary>Resolve format-specific descriptors, including EMH and BSM per-reading scales.</summary>
        public static EnergyResult StationReadingEnergy(JObject session, JObject measurement, JObject sample)
        {
            var context = EVJSON.Str(session["@context"]);
            var emh = context == "https://open.charging.cloud/contexts/SessionSignatureFormats/EMHCrypt01+json";
            var already = measurement["alreadyScaled"];
            if (already is not null && (already.Type != JTokenType.Boolean || (emh && already.Value<Boolean>())))
                return Failure("ENERGY_INVALID_SCALE");

            JObject descriptor = measurement;
            if (emh)
            {
                if (!EmhUnitMatchesMeasurement(sample["emhUnit"], measurement["unitEncoded"], measurement["scale"]))
                    return Failure("ENERGY_UNIT_CONFLICT");
                // Keep the reading's unit text for conflict diagnostics. Code and
                // scale are those signed by EMHCrypt01 (ChargyCore.TS cd39980).
                descriptor = new JObject {
                    ["unit"]         = EVJSON.IsNullish((sample["emhUnit"] as JObject)?["unit"])
                                           ? measurement["unit"]?.DeepClone()
                                           : sample["emhUnit"]!["unit"]!.DeepClone(),
                    ["unitEncoded"]  = measurement["unitEncoded"]?.DeepClone(),
                    ["scale"]        = measurement["scale"]?.DeepClone()
                };
                foreach (var missing in descriptor.Properties().Where(property => property.Value.Type == JTokenType.Null &&
                                                                                  measurement[property.Name] is null).ToArray())
                    missing.Remove();
            }
            var phenomenon = emh ? null : ImportedEnergyPhenomenon(measurement);
            var unit = EVJSON.IsNullish(phenomenon?["unit"]) ? descriptor["unit"] : phenomenon!["unit"];
            var encoded = EVJSON.IsNullish(phenomenon?["unitEncoded"]) ? descriptor["unitEncoded"] : phenomenon!["unitEncoded"];
            if ((unit is not null && unit.Type != JTokenType.String) || (encoded is not null && !EVJSON.IsNumber(encoded)))
                return Failure("ENERGY_UNIT_UNKNOWN");
            var (symbol, issue) = Resolve(EVJSON.Str(unit), encoded is null ? null : EVJSON.Number(encoded));
            if (issue is not null)
                return Failure(issue);
            if (emh && encoded is not null && symbol is not ("Wh" or "J"))
                return Failure("ENERGY_UNIT_CONFLICT");

            JToken? scale = descriptor["scale"];
            if (already?.Value<Boolean>() ?? (context is EDL40SessionContext or PCDFSessionContext))
                scale = 0;
            else if (phenomenon is not null)
                scale = !EVJSON.IsNullish(sample["RCR_SF"]) ? sample["RCR_SF"] :
                        !EVJSON.IsNullish(phenomenon["scale"]) ? phenomenon["scale"] : 0;
            return EVJSON.SafeInteger(scale) is Int64 exponent
                ? NormalizeEnergy(sample["value"], symbol, exponent)
                : Failure("ENERGY_INVALID_SCALE");
        }

        #endregion

        #region StationDeltaJoules      (Session, Measurement)

        /// <summary>
        /// The exact energy between the first and the last reading of a
        /// station measurement, in joules.
        /// </summary>
        /// <param name="Session">The charging session.</param>
        /// <param name="Measurement">The station measurement.</param>
        public static ExactDecimal? StationDeltaJoules(JObject Session, JObject Measurement)
        {

            return StationDeltaEnergy(Session, Measurement).Joules;
        }

        /// <summary>Validate all readings, including intermediate descriptors, before subtraction.</summary>
        public static EnergyResult StationDeltaEnergy(JObject session, JObject measurement)
        {
            if (measurement["values"] is not JArray { Count: >= 2 } values)
                return Failure("ENERGY_INSUFFICIENT_READINGS");
            ExactDecimal start = 0, end = 0;
            for (var i = 0; i < values.Count; i++)
            {
                if (values[i] is not JObject sample)
                    return Failure("ENERGY_INVALID_VALUE");
                var reading = StationReadingEnergy(session, measurement, sample);
                if (reading.Joules is not { } joules)
                    return reading;
                if (i == 0)
                    start = joules;
                end = joules;
            }
            return Bounded(end - start);
        }

        #endregion

    }

}
