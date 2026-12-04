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

            ExactDecimal raw;

            switch (Value?.Type)
            {

                case JTokenType.Integer:
                    if (!ExactDecimal.TryParse(Value.ToString(Newtonsoft.Json.Formatting.None), out raw))
                        return null;
                    break;

                case JTokenType.Float:
                    var number = Value.Value<Double>();
                    if (!Double.IsFinite(number))
                        return null;
                    raw = ExactDecimal.From(number);
                    break;

                case JTokenType.String:
                    if (!ExactDecimal.TryParse(Value.Value<String>(), out raw))
                        return null;
                    break;

                default:
                    return null;

            }

            return StationEnergyJoules(raw, Unit, Scale, Encoded);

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

            if (Math.Abs(Scale) > MaxDecimalExponent)
                return null;

            var symbol = Unit?.Trim();

            ExactDecimal factor;

            switch (symbol?.ToLowerInvariant())
            {

                case "wh":   factor = 3600;              break;
                case "kwh":  factor = 3600000;           break;
                case "j":    factor = 1;                 break;
                case "kj":   factor = 1000;              break;

                case "mwh":
                    if      (symbol == "mWh") factor = ExactDecimal.Parse("3.6");
                    else if (symbol == "MWh") factor = 3600000000;
                    else return null;
                    break;

                case "mj":
                    if      (symbol == "mJ")  factor = ExactDecimal.Parse("0.001");
                    else if (symbol == "MJ")  factor = 1000000;
                    else return null;
                    break;

                case null:
                case "":
                    if (Encoded != 30)
                        return null;
                    factor = 3600;
                    break;

                default:
                    return null;

            }

            // decimal.js' exponent is the position of the leading digit.
            var leadingExponent = Value.IsZero ? 0 : Value.Exponent + Value.SignificantDigits - 1;

            if (Math.Abs(leadingExponent) > MaxDecimalExponent || Value.SignificantDigits > MaxMantissaDigits)
                return null;

            return Value.ScaleByPowerOfTen((Int32) Scale) * factor;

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

            var phenomenon  = ImportedEnergyPhenomenon(Measurement);
            var unit        = EVJSON.IsNullish(phenomenon?["unit"])        ? Measurement["unit"]        : phenomenon!["unit"];
            var encoded     = EVJSON.IsNullish(phenomenon?["unitEncoded"]) ? Measurement["unitEncoded"] : phenomenon!["unitEncoded"];
            var context     = EVJSON.Str(Session["@context"]);
            var legacy      = context is EDL40SessionContext or PCDFSessionContext;
            var already     = Measurement["alreadyScaled"];

            JToken? scale;

            if (EVJSON.IsNullish(already) ? legacy : EVJSON.IsTruthy(already))
                scale = 0;

            else if (phenomenon is not null)
                scale = !EVJSON.IsNullish(Sample["RCR_SF"])
                            ? Sample["RCR_SF"]
                            : !EVJSON.IsNullish(phenomenon["scale"])
                                  ? phenomenon["scale"]
                                  : 0;

            else
                scale = Measurement["scale"];

            if (!EVJSON.IsNumber(scale) || (unit is not null && unit.Type != JTokenType.String))
                return null;

            var safeScale = EVJSON.SafeInteger(scale);

            if (!safeScale.HasValue)
                return null;

            return StationEnergyJoules(Sample["value"],
                                       EVJSON.Str(unit),
                                       safeScale.Value,
                                       EVJSON.IsNumber(encoded) ? encoded!.Value<Double>() : null);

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

            var values = EVJSON.Arr(Measurement["values"]);

            if (values is null || values.Count < 2 || values[0] is not JObject first || values[^1] is not JObject last)
                return null;

            var start = StationReadingJoules(Session, Measurement, first);
            var end   = StationReadingJoules(Session, Measurement, last);

            return start.HasValue && end.HasValue
                       ? SubtractQuantities(end.Value, start.Value)
                       : null;

        }

        #endregion

    }

}
