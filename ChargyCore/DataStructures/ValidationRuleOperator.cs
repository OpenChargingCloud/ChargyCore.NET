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

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// How a measured value is compared against the threshold of a validation rule.
    /// </summary>
    public enum ValidationRuleOperator
    {

        /// <summary>
        /// Greater than the threshold.
        /// </summary>
        GreaterThan,

        /// <summary>
        /// Greater than or equal to the threshold.
        /// </summary>
        GreaterThanOrEqual,

        /// <summary>
        /// Less than the threshold.
        /// </summary>
        LessThan,

        /// <summary>
        /// Less than or equal to the threshold.
        /// </summary>
        LessThanOrEqual,

        /// <summary>
        /// Equal to the threshold.
        /// </summary>
        Equal

    }


    /// <summary>
    /// Extension methods for validation rule operators.
    /// </summary>
    public static class ValidationRuleOperatorExtensions
    {

        #region TryParse(Text, out ValidationRuleOperator)

        /// <summary>
        /// Try to parse the given text as a validation rule operator.
        /// </summary>
        /// <param name="Text">A text representation of a validation rule operator.</param>
        /// <param name="ValidationRuleOperator">The parsed validation rule operator.</param>
        public static Boolean TryParse(String Text, out ValidationRuleOperator ValidationRuleOperator)
        {

            switch (Text.Trim())
            {

                case ">":
                    ValidationRuleOperator = ValidationRuleOperator.GreaterThan;
                    return true;

                case ">=":
                    ValidationRuleOperator = ValidationRuleOperator.GreaterThanOrEqual;
                    return true;

                case "<":
                    ValidationRuleOperator = ValidationRuleOperator.LessThan;
                    return true;

                case "<=":
                    ValidationRuleOperator = ValidationRuleOperator.LessThanOrEqual;
                    return true;

                // ChargyCore.TS accepts both spellings.
                case "=":
                case "==":
                    ValidationRuleOperator = ValidationRuleOperator.Equal;
                    return true;

                default:
                    ValidationRuleOperator = ValidationRuleOperator.GreaterThan;
                    return false;

            }

        }

        #endregion

        #region AsText  (this ValidationRuleOperator)

        /// <summary>
        /// The wire representation of the given validation rule operator.
        /// </summary>
        /// <param name="ValidationRuleOperator">A validation rule operator.</param>
        public static String AsText(this ValidationRuleOperator ValidationRuleOperator)

            => ValidationRuleOperator switch {
                   ValidationRuleOperator.GreaterThanOrEqual  => ">=",
                   ValidationRuleOperator.LessThan            => "<",
                   ValidationRuleOperator.LessThanOrEqual     => "<=",
                   ValidationRuleOperator.Equal               => "=",
                   _                                          => ">"
               };

        #endregion

        #region Matches (this ValidationRuleOperator, Value, Threshold)

        /// <summary>
        /// Whether the given value satisfies this operator against the threshold.
        /// </summary>
        /// <param name="ValidationRuleOperator">A validation rule operator.</param>
        /// <param name="Value">The measured value.</param>
        /// <param name="Threshold">The threshold of the validation rule.</param>
        public static Boolean Matches(this ValidationRuleOperator  ValidationRuleOperator,
                                      Decimal                      Value,
                                      Decimal                      Threshold)

            => ValidationRuleOperator switch {
                   ValidationRuleOperator.GreaterThan         => Value >  Threshold,
                   ValidationRuleOperator.GreaterThanOrEqual  => Value >= Threshold,
                   ValidationRuleOperator.LessThan            => Value <  Threshold,
                   ValidationRuleOperator.LessThanOrEqual     => Value <= Threshold,
                   _                                          => Value == Threshold
               };

        #endregion

    }

}
