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

using Newtonsoft.Json.Linq;

#endregion

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// A plausibility rule for the total energy of a charging session, e.g.
    /// "warn when more than 500 kWh were charged in a single session".
    /// </summary>
    /// <param name="Operator">How the measured energy is compared against the threshold.</param>
    /// <param name="Threshold">The threshold.</param>
    /// <param name="Unit">The unit of the threshold, e.g. "kWh".</param>
    /// <param name="Level">How severe a violation of this rule is.</param>
    public class EnergyValidationRule(ValidationRuleOperator  Operator,
                                      Decimal                 Threshold,
                                      String                  Unit,
                                      SeverityLevel           Level)
    {

        #region Properties

        /// <summary>
        /// How the measured energy is compared against the threshold.
        /// </summary>
        public ValidationRuleOperator  Operator    { get; } = Operator;

        /// <summary>
        /// The threshold.
        /// </summary>
        public Decimal                 Threshold   { get; } = Threshold;

        /// <summary>
        /// The unit of the threshold, e.g. "kWh".
        /// </summary>
        public String                  Unit        { get; } = Unit;

        /// <summary>
        /// How severe a violation of this rule is.
        /// </summary>
        public SeverityLevel           Level       { get; } = Level;

        /// <summary>
        /// The threshold converted to kWh, or null when <see cref="Unit"/> is not
        /// an energy unit this rule engine understands.
        /// </summary>
        public Decimal?                ThresholdInKWh    { get; } = EnergyInKWh(Threshold, Unit);

        #endregion


        #region IsViolatedBy(TotalEnergyKWh)

        /// <summary>
        /// Whether the given amount of energy violates this rule.
        ///
        /// A rule with an unrecognised unit never fires, mirroring ChargyCore.TS:
        /// a plausibility rule nobody can evaluate must not turn into a warning
        /// on every single charging session.
        /// </summary>
        /// <param name="TotalEnergyKWh">The total energy of a charging session, in kWh.</param>
        public Boolean IsViolatedBy(Decimal TotalEnergyKWh)

            => ThresholdInKWh.HasValue &&
               Operator.Matches(TotalEnergyKWh, ThresholdInKWh.Value);

        #endregion

        #region (static) EnergyInKWh(Value, Unit)

        /// <summary>
        /// The given amount of energy in kWh, or null when the unit is unknown.
        /// </summary>
        /// <param name="Value">An amount of energy.</param>
        /// <param name="Unit">Its unit: "Wh", "kWh", "MWh" or "mWh".</param>
        public static Decimal? EnergyInKWh(Decimal Value, String? Unit)

            => ExponentToKWh(Unit) is Int32 exponent
                   ? ScaleByPowerOfTen(Value, exponent)
                   : null;

        #endregion

        #region (static) ExponentToKWh(Unit)

        /// <summary>
        /// The power of ten that turns an amount in the given unit into kWh, or
        /// null when the unit is not one of energy.
        ///
        /// The unit names are matched case-insensitively, as ChargyCore.TS does,
        /// with the one exception where case is the whole meaning: "mWh" is a
        /// milliwatt hour and "MWh" a megawatt hour, nine orders of magnitude
        /// apart. Any other spelling of the two is read as the megawatt hour,
        /// which is the unit a charge transparency record plausibly means.
        /// </summary>
        /// <param name="Unit">An energy unit.</param>
        public static Int32? ExponentToKWh(String? Unit)
        {

            var symbol = Unit?.Trim();

            return symbol?.ToLowerInvariant() switch {
                       "wh"   => -3,
                       "kwh"  =>  0,
                       "mwh"  => symbol == "mWh" ? -6 : 3,
                       _      => null
                   };

        }

        #endregion

        #region (static) ScaleByPowerOfTen(Value, Exponent)

        /// <summary>
        /// The given value times ten to the power of the given exponent.
        ///
        /// System.Decimal holds 28 digits, where ChargyCore.TS calculates with
        /// arbitrary precision. A result too large for a decimal is pinned to the
        /// largest one of its sign, which keeps every comparison against a
        /// realistic threshold correct; a result too small to represent becomes 0.
        /// </summary>
        /// <param name="Value">A value.</param>
        /// <param name="Exponent">A power of ten.</param>
        public static Decimal ScaleByPowerOfTen(Decimal Value, Int32 Exponent)
        {

            var result = Value;

            try
            {

                for (var i = 0; i < Exponent && result != 0; i++)
                    result *= 10;

                for (var i = 0; i > Exponent && result != 0; i--)
                    result /= 10;

            }
            catch (OverflowException)
            {
                return Value < 0 ? Decimal.MinValue : Decimal.MaxValue;
            }

            return result;

        }

        #endregion

        #region TryParse    (JSON, out EnergyValidationRule)

        /// <summary>
        /// Try to parse the given JSON as an energy validation rule, e.g.
        /// { "rule": [ "&gt;", "500", "kWh" ], "level": "low" }.
        /// </summary>
        /// <param name="JSON">A JSON representation of an energy validation rule.</param>
        /// <param name="EnergyValidationRule">The parsed energy validation rule.</param>
        public static Boolean TryParse(JObject JSON, out EnergyValidationRule? EnergyValidationRule)
        {

            EnergyValidationRule = null;

            if (JSON["rule"] is not JArray rule || rule.Count < 3)
                return false;

            if (!ValidationRuleOperatorExtensions.TryParse(rule[0].Value<String>() ?? "", out var ruleOperator))
                return false;

            if (!Decimal.TryParse(rule[1].Value<String>(),
                                  NumberStyles.Number,
                                  CultureInfo.InvariantCulture,
                                  out var threshold))
                return false;

            var unit = rule[2].Value<String>();

            if (String.IsNullOrWhiteSpace(unit))
                return false;

            EnergyValidationRule = new EnergyValidationRule(
                                       ruleOperator,
                                       threshold,
                                       unit,
                                       SeverityLevelExtensions.Parse(JSON["level"]?.Value<String>() ?? "low")
                                   );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this energy validation rule.
        /// </summary>
        public JObject ToJSON()

            => new (
                   new JProperty("rule",   new JArray(
                                               Operator.AsText(),
                                               Threshold.ToString(CultureInfo.InvariantCulture),
                                               Unit
                                           )),
                   new JProperty("level",  Level.AsText())
               );

        #endregion

    }

}
