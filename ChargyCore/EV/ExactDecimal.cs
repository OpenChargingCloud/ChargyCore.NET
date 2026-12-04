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
using System.Text;
using System.Text.RegularExpressions;

#endregion

namespace cloud.charging.open.chargy.EV
{

    /// <summary>
    /// An exact decimal number: an arbitrarily long integer mantissa times a
    /// power of ten.
    ///
    /// System.Decimal holds 28 significant digits and is what the rest of this
    /// library computes with. The CTR-EV verification cannot: upstream subtracts
    /// meter readings in joules without any rounding at all, and renders a
    /// recurring kWh result with exactly 34 significant digits, rounded half to
    /// even. A verdict and a published delta have to be the very same digits
    /// in both implementations, so this type does what decimal.js does there:
    /// addition, subtraction and multiplication are exact, division rounds to
    /// the number of significant digits the caller asks for, and the text form
    /// follows decimal.js' toString() and toFixed().
    /// </summary>
    public readonly partial struct ExactDecimal : IComparable<ExactDecimal>,
                                                  IEquatable<ExactDecimal>
    {

        #region Data

        /// <summary>
        /// The precision decimal.js divides with by default: 20 significant digits.
        /// </summary>
        public const Int32 DefaultPrecision = 20;

        /// <summary>
        /// The precision upstream renders recurring kWh values with: 34 significant digits.
        /// </summary>
        public const Int32 DisplayPrecision = 34;

        [GeneratedRegex(@"^([+-])?(\d*)(?:\.(\d*))?(?:[eE]([+-]?\d+))?$")]
        private static partial Regex NumberPattern();

        #endregion

        #region Properties

        /// <summary>
        /// The integer mantissa, without trailing zeros.
        /// </summary>
        public BigInteger  Mantissa    { get; }

        /// <summary>
        /// The power of ten the mantissa is multiplied with.
        /// </summary>
        public Int32       Exponent    { get; }

        /// <summary>
        /// Whether this number is zero.
        /// </summary>
        public Boolean     IsZero
            => Mantissa.IsZero;

        /// <summary>
        /// Whether this number is below zero.
        /// </summary>
        public Boolean     IsNegative
            => Mantissa.Sign < 0;

        /// <summary>
        /// Whether this number is a whole number.
        /// </summary>
        public Boolean     IsInteger
            => Exponent >= 0;

        /// <summary>
        /// The number of significant digits.
        /// </summary>
        public Int32       SignificantDigits
            => Mantissa.IsZero ? 1 : BigInteger.Abs(Mantissa).ToString(CultureInfo.InvariantCulture).Length;

        /// <summary>
        /// Zero.
        /// </summary>
        public static ExactDecimal Zero { get; } = new (BigInteger.Zero, 0);

        #endregion

        #region Constructor(s)

        /// <summary>
        /// Create a new exact decimal number Mantissa · 10^Exponent.
        /// </summary>
        /// <param name="Mantissa">The integer mantissa.</param>
        /// <param name="Exponent">The power of ten.</param>
        public ExactDecimal(BigInteger  Mantissa,
                            Int32       Exponent = 0)
        {

            if (Mantissa.IsZero)
            {
                this.Mantissa  = BigInteger.Zero;
                this.Exponent  = 0;
                return;
            }

            // The normal form keeps no trailing zeros, so that equal numbers
            // have equal fields and print the way decimal.js prints them.
            while (BigInteger.Remainder(Mantissa, 10).IsZero)
            {
                Mantissa /= 10;
                Exponent++;
            }

            this.Mantissa  = Mantissa;
            this.Exponent  = Exponent;

        }

        #endregion


        #region Conversions

        /// <summary>
        /// The exact value of the given System.Decimal.
        /// </summary>
        /// <param name="Value">A System.Decimal.</param>
        public static ExactDecimal From(Decimal Value)

            => Parse(Value.ToString(CultureInfo.InvariantCulture));

        /// <summary>
        /// The exact value of the given integer.
        /// </summary>
        /// <param name="Value">An integer.</param>
        public static ExactDecimal From(Int64 Value)

            => new (new BigInteger(Value), 0);

        /// <summary>
        /// The exact value of the given finite double, as JavaScript prints it.
        /// </summary>
        /// <param name="Value">A finite double.</param>
        public static ExactDecimal From(Double Value)

            => Parse(Value.ToString("R", CultureInfo.InvariantCulture));

        /// <summary>
        /// An integer converts implicitly.
        /// </summary>
        /// <param name="Value">An integer.</param>
        public static implicit operator ExactDecimal(Int64 Value)
            => From(Value);

        /// <summary>
        /// A System.Decimal converts implicitly.
        /// </summary>
        /// <param name="Value">A System.Decimal.</param>
        public static implicit operator ExactDecimal(Decimal Value)
            => From(Value);

        /// <summary>
        /// This number as a double, which may round.
        /// </summary>
        public Double ToDouble()

            => Double.Parse(ToString(), NumberStyles.Float, CultureInfo.InvariantCulture);

        /// <summary>
        /// This number as a System.Decimal, when it fits.
        /// </summary>
        public Decimal? ToDecimal()

            => Decimal.TryParse(ToFixed(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                   ? value
                   : null;

        #endregion

        #region Parse / TryParse

        /// <summary>
        /// Parse the given decimal text, e.g. "12.50", "-3e-7" or "1E+21".
        /// </summary>
        /// <param name="Text">A decimal number as text.</param>
        /// <exception cref="FormatException">When the text is not a decimal number.</exception>
        public static ExactDecimal Parse(String Text)

            => TryParse(Text, out var value)
                   ? value
                   : throw new FormatException($"'{Text}' is not a decimal number!");

        /// <summary>
        /// Try to parse the given decimal text, e.g. "12.50", "-3e-7" or "1E+21".
        /// </summary>
        /// <param name="Text">A decimal number as text.</param>
        /// <param name="Value">The parsed number.</param>
        public static Boolean TryParse(String? Text, out ExactDecimal Value)
        {

            Value = Zero;

            if (Text is null)
                return false;

            var match = NumberPattern().Match(Text.Trim());

            if (!match.Success)
                return false;

            var integerDigits   = match.Groups[2].Value;
            var fractionDigits  = match.Groups[3].Value;

            if (integerDigits.Length + fractionDigits.Length == 0)
                return false;

            var exponent = 0;

            if (match.Groups[4].Success &&
                !Int32.TryParse(match.Groups[4].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out exponent))
            {
                return false;
            }

            var mantissa = BigInteger.Parse((integerDigits + fractionDigits).Length > 0 ? integerDigits + fractionDigits : "0", CultureInfo.InvariantCulture);

            if (match.Groups[1].Value == "-")
                mantissa = -mantissa;

            try
            {
                Value = new ExactDecimal(mantissa, checked(exponent - fractionDigits.Length));
                return true;
            }
            catch (OverflowException)
            {
                return false;
            }

        }

        #endregion


        #region Arithmetic

        /// <summary>
        /// The exact sum.
        /// </summary>
        /// <param name="Left">A number.</param>
        /// <param name="Right">A number.</param>
        public static ExactDecimal operator + (ExactDecimal Left, ExactDecimal Right)
        {

            var exponent = Math.Min(Left.Exponent, Right.Exponent);

            return new ExactDecimal(Left. Mantissa * BigInteger.Pow(10, Left. Exponent - exponent) +
                                    Right.Mantissa * BigInteger.Pow(10, Right.Exponent - exponent),
                                    exponent);

        }

        /// <summary>
        /// The exact difference.
        /// </summary>
        /// <param name="Left">A number.</param>
        /// <param name="Right">A number.</param>
        public static ExactDecimal operator - (ExactDecimal Left, ExactDecimal Right)

            => Left + (-Right);

        /// <summary>
        /// The negated number.
        /// </summary>
        /// <param name="Value">A number.</param>
        public static ExactDecimal operator - (ExactDecimal Value)

            => new (-Value.Mantissa, Value.Exponent);

        /// <summary>
        /// The exact product.
        /// </summary>
        /// <param name="Left">A number.</param>
        /// <param name="Right">A number.</param>
        public static ExactDecimal operator * (ExactDecimal Left, ExactDecimal Right)

            => new (Left.Mantissa * Right.Mantissa, Left.Exponent + Right.Exponent);

        /// <summary>
        /// The quotient, rounded half up to 20 significant digits, which is what
        /// a default decimal.js Decimal does.
        /// </summary>
        /// <param name="Left">The dividend.</param>
        /// <param name="Right">The divisor.</param>
        public static ExactDecimal operator / (ExactDecimal Left, ExactDecimal Right)

            => Left.Divide(Right, DefaultPrecision, MidpointRounding.AwayFromZero);

        /// <summary>
        /// The absolute value.
        /// </summary>
        public ExactDecimal Abs()

            => new (BigInteger.Abs(Mantissa), Exponent);

        /// <summary>
        /// This number times ten to the given power.
        /// </summary>
        /// <param name="Power">A power of ten.</param>
        public ExactDecimal ScaleByPowerOfTen(Int32 Power)

            => new (Mantissa, Exponent + Power);

        /// <summary>
        /// The larger of two numbers.
        /// </summary>
        /// <param name="Left">A number.</param>
        /// <param name="Right">A number.</param>
        public static ExactDecimal Max(ExactDecimal Left, ExactDecimal Right)

            => Left >= Right ? Left : Right;

        /// <summary>
        /// The quotient, rounded to the given number of significant digits.
        /// </summary>
        /// <param name="Divisor">The divisor, which must not be zero.</param>
        /// <param name="SignificantDigits">How many significant digits the result keeps.</param>
        /// <param name="Rounding">How a tie is rounded: AwayFromZero (decimal.js ROUND_HALF_UP) or ToEven (ROUND_HALF_EVEN).</param>
        /// <exception cref="DivideByZeroException">When the divisor is zero.</exception>
        public ExactDecimal Divide(ExactDecimal       Divisor,
                                   Int32              SignificantDigits,
                                   MidpointRounding   Rounding)
        {

            if (Divisor.IsZero)
                throw new DivideByZeroException();

            if (IsZero)
                return Zero;

            var dividend      = BigInteger.Abs(Mantissa);
            var divisor       = BigInteger.Abs(Divisor.Mantissa);
            var dividendLen   = dividend.ToString(CultureInfo.InvariantCulture).Length;
            var divisorLen    = divisor. ToString(CultureInfo.InvariantCulture).Length;

            // Enough digits for the requested precision plus one to round on.
            var shift         = Math.Max(0, SignificantDigits - (dividendLen - divisorLen) + 2);
            var quotient      = BigInteger.DivRem(dividend * BigInteger.Pow(10, shift), divisor, out var remainder);
            var exponent      = Exponent - Divisor.Exponent - shift;
            var negative      = Mantissa.Sign * Divisor.Mantissa.Sign < 0;

            var rounded       = RoundDigits(quotient, !remainder.IsZero, SignificantDigits, Rounding, out var dropped);

            return new ExactDecimal(negative ? -rounded : rounded, exponent + dropped);

        }

        /// <summary>
        /// This number rounded to the given number of decimal places.
        /// </summary>
        /// <param name="DecimalPlaces">The decimal places to keep.</param>
        /// <param name="Rounding">How a tie is rounded.</param>
        public ExactDecimal ToDecimalPlaces(Int32             DecimalPlaces,
                                            MidpointRounding  Rounding = MidpointRounding.AwayFromZero)
        {

            if (Exponent >= -DecimalPlaces)
                return this;

            var excess     = -DecimalPlaces - Exponent;
            var magnitude  = BigInteger.Abs(Mantissa);
            var keep       = magnitude.ToString(CultureInfo.InvariantCulture).Length - excess;
            BigInteger rounded;

            if (keep <= 0)
            {
                // Every digit is dropped: the result is zero or one unit of the last place.
                var half   = BigInteger.Pow(10, excess) / 2;
                var cmp    = magnitude.CompareTo(half);
                rounded    = cmp > 0 || (cmp == 0 && Rounding == MidpointRounding.AwayFromZero) ? BigInteger.One : BigInteger.Zero;
            }
            else
                rounded = RoundDigits(magnitude, false, keep, Rounding, out _);

            return new ExactDecimal(Mantissa.Sign < 0 ? -rounded : rounded, -DecimalPlaces);

        }

        /// <summary>
        /// This number rounded to the given number of significant digits.
        /// </summary>
        /// <param name="SignificantDigits">How many significant digits to keep.</param>
        /// <param name="Rounding">How a tie is rounded.</param>
        public ExactDecimal ToSignificantDigits(Int32             SignificantDigits,
                                                MidpointRounding  Rounding = MidpointRounding.AwayFromZero)
        {

            if (IsZero)
                return this;

            var rounded = RoundDigits(BigInteger.Abs(Mantissa), false, SignificantDigits, Rounding, out var dropped);

            return new ExactDecimal(Mantissa.Sign < 0 ? -rounded : rounded, Exponent + dropped);

        }

        #region Plus / Minus / Times / DividedBy (decimal.js defaults)

        // A default decimal.js Decimal rounds the result of every operation to
        // 20 significant digits, half up. Upstream computes clock offsets,
        // deviations and drift rates that way, so these do the same; the
        // operators above stay exact for the energy arithmetic.

        /// <summary>
        /// The sum, rounded the way a default decimal.js Decimal rounds it.
        /// </summary>
        /// <param name="Other">Another number.</param>
        public ExactDecimal Plus(ExactDecimal Other)

            => (this + Other).ToSignificantDigits(DefaultPrecision);

        /// <summary>
        /// The difference, rounded the way a default decimal.js Decimal rounds it.
        /// </summary>
        /// <param name="Other">Another number.</param>
        public ExactDecimal Minus(ExactDecimal Other)

            => (this - Other).ToSignificantDigits(DefaultPrecision);

        /// <summary>
        /// The product, rounded the way a default decimal.js Decimal rounds it.
        /// </summary>
        /// <param name="Other">Another number.</param>
        public ExactDecimal Times(ExactDecimal Other)

            => (this * Other).ToSignificantDigits(DefaultPrecision);

        /// <summary>
        /// The quotient, rounded the way a default decimal.js Decimal rounds it.
        /// </summary>
        /// <param name="Other">The divisor, which must not be zero.</param>
        public ExactDecimal DividedBy(ExactDecimal Other)

            => Divide(Other, DefaultPrecision, MidpointRounding.AwayFromZero);

        #endregion

        #region (private, static) RoundDigits(Digits, Sticky, Keep, Rounding, out Dropped)

        /// <summary>
        /// Round a non-negative integer to the given number of digits.
        /// </summary>
        private static BigInteger RoundDigits(BigInteger        Digits,
                                              Boolean           Sticky,
                                              Int32             Keep,
                                              MidpointRounding  Rounding,
                                              out Int32         Dropped)
        {

            var length  = Digits.ToString(CultureInfo.InvariantCulture).Length;
            Dropped     = Math.Max(0, length - Keep);

            if (Dropped == 0)
                return Digits;

            var power   = BigInteger.Pow(10, Dropped);
            var kept    = BigInteger.DivRem(Digits, power, out var rest);
            var half    = power / 2;
            var cmp     = rest.CompareTo(half);

            if (cmp > 0 || (cmp == 0 && Sticky))
                return kept + 1;

            if (cmp == 0)
                return Rounding == MidpointRounding.ToEven
                           ? (kept.IsEven ? kept : kept + 1)
                           : kept + 1;

            return kept;

        }

        #endregion

        #endregion

        #region Text

        /// <summary>
        /// The text decimal.js' toString() writes: plain notation for numbers
        /// between 1e-7 and 1e21, exponential notation otherwise.
        /// </summary>
        public override String ToString()
        {

            if (Mantissa.IsZero)
                return "0";

            var digits   = BigInteger.Abs(Mantissa).ToString(CultureInfo.InvariantCulture);
            var leading  = Exponent + digits.Length - 1;

            if (leading <= -7 || leading >= 21)
            {

                var text = new StringBuilder();

                if (Mantissa.Sign < 0)
                    text.Append('-');

                text.Append(digits[0]);

                if (digits.Length > 1)
                    text.Append('.').Append(digits, 1, digits.Length - 1);

                text.Append('e').
                     Append(leading < 0 ? '-' : '+').
                     Append(Math.Abs(leading).ToString(CultureInfo.InvariantCulture));

                return text.ToString();

            }

            return ToFixed();

        }

        /// <summary>
        /// The text decimal.js' toFixed() writes without arguments: always plain
        /// notation, never an exponent.
        /// </summary>
        public String ToFixed()
        {

            if (Mantissa.IsZero)
                return "0";

            var digits  = BigInteger.Abs(Mantissa).ToString(CultureInfo.InvariantCulture);
            var sign    = Mantissa.Sign < 0 ? "-" : "";

            if (Exponent >= 0)
                return sign + digits + new String('0', Exponent);

            var point = digits.Length + Exponent;

            return point > 0
                       ? sign + digits[..point] + "." + digits[point..]
                       : sign + "0." + new String('0', -point) + digits;

        }

        #endregion

        #region Comparison

        /// <summary>
        /// Compare this number with another one.
        /// </summary>
        /// <param name="Other">Another number.</param>
        public Int32 CompareTo(ExactDecimal Other)
        {

            var exponent = Math.Min(Exponent, Other.Exponent);

            return (Mantissa       * BigInteger.Pow(10, Exponent       - exponent)).
                CompareTo(Other.Mantissa * BigInteger.Pow(10, Other.Exponent - exponent));

        }

        /// <summary>
        /// Whether both numbers are equal.
        /// </summary>
        /// <param name="Other">Another number.</param>
        public Boolean Equals(ExactDecimal Other)

            => Mantissa == Other.Mantissa &&
               Exponent == Other.Exponent;

        /// <summary>
        /// Whether both numbers are equal.
        /// </summary>
        /// <param name="Object">Another object.</param>
        public override Boolean Equals(Object? Object)

            => Object is ExactDecimal other && Equals(other);

        /// <summary>
        /// The hash code of this number.
        /// </summary>
        public override Int32 GetHashCode()

            => HashCode.Combine(Mantissa, Exponent);

        /// <summary>Equality.</summary>
        /// <param name="Left">A number.</param>
        /// <param name="Right">A number.</param>
        public static Boolean operator == (ExactDecimal Left, ExactDecimal Right) =>  Left.Equals(Right);

        /// <summary>Inequality.</summary>
        /// <param name="Left">A number.</param>
        /// <param name="Right">A number.</param>
        public static Boolean operator != (ExactDecimal Left, ExactDecimal Right) => !Left.Equals(Right);

        /// <summary>Less than.</summary>
        /// <param name="Left">A number.</param>
        /// <param name="Right">A number.</param>
        public static Boolean operator <  (ExactDecimal Left, ExactDecimal Right) => Left.CompareTo(Right) <  0;

        /// <summary>Greater than.</summary>
        /// <param name="Left">A number.</param>
        /// <param name="Right">A number.</param>
        public static Boolean operator >  (ExactDecimal Left, ExactDecimal Right) => Left.CompareTo(Right) >  0;

        /// <summary>Less than or equal.</summary>
        /// <param name="Left">A number.</param>
        /// <param name="Right">A number.</param>
        public static Boolean operator <= (ExactDecimal Left, ExactDecimal Right) => Left.CompareTo(Right) <= 0;

        /// <summary>Greater than or equal.</summary>
        /// <param name="Left">A number.</param>
        /// <param name="Right">A number.</param>
        public static Boolean operator >= (ExactDecimal Left, ExactDecimal Right) => Left.CompareTo(Right) >= 0;

        #endregion

    }

}
