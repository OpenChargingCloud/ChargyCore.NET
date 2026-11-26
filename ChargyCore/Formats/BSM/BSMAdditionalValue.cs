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

using Newtonsoft.Json.Linq;

using org.GraphDefined.Vanaheimr.Illias;

#endregion

namespace cloud.charging.open.chargy.Formats.BSM
{

    /// <summary>
    /// One entry of the "additionalValues" list of a BSM snapshot: a quantity the
    /// meter signed, flattened out of its nested JSON.
    /// </summary>
    public class BSMAdditionalValue
    {

        /// <summary>
        /// The OBIS code of the quantity, when it has one.
        /// </summary>
        public String?   OBIS                { get; init; }

        /// <summary>
        /// The short name the meter gives it, e.g. "RCR" or "Meta1".
        /// </summary>
        public String?   Name                { get; init; }

        /// <summary>
        /// The power of ten the value is scaled by, when it is a whole number that fits.
        /// </summary>
        public Int32?    Scale               { get; init; }

        /// <summary>
        /// The scale exactly as the JSON states it, which may be anything or nothing.
        /// </summary>
        public JToken?   ScaleJSON           { get; init; }

        /// <summary>
        /// The unit of the value, e.g. "WATT_HOUR".
        /// </summary>
        public String?   Unit                { get; init; }

        /// <summary>
        /// The unit as a DLMS/COSEM code, when it is a whole number that fits.
        /// </summary>
        public Int32?    UnitEncoded         { get; init; }

        /// <summary>
        /// The unit code exactly as the JSON states it, which may be anything or nothing.
        /// </summary>
        public JToken?   UnitEncodedJSON     { get; init; }

        /// <summary>
        /// The value itself, which is a number for most quantities and a string for the metadata.
        /// </summary>
        public JToken?   Value               { get; init; }

        /// <summary>
        /// How the value is encoded, e.g. "UnsignedInteger32".
        /// </summary>
        public String?   ValueType           { get; init; }

        /// <summary>
        /// An optional display scaling, e.g. "kilo".
        /// </summary>
        public String?   DisplayPrefix       { get; init; }

        /// <summary>
        /// An optional number of decimal places to display.
        /// </summary>
        public Int32?    DisplayPrecision    { get; init; }


        #region NumericValue

        /// <summary>
        /// The value as a number, or zero when it is not one.
        /// </summary>
        public Int64 NumericValue

            => Value?.Type == JTokenType.Integer ||
               Value?.Type == JTokenType.Float
                   ? (Int64) Value.AsDecimal()
                   : 0;

        #endregion

        #region DecimalValue

        /// <summary>
        /// The value as an exact number, or null when it is not one.
        /// </summary>
        public Decimal? DecimalValue

            => Value?.Type == JTokenType.Integer ||
               Value?.Type == JTokenType.Float
                   ? Value.AsDecimal()
                   : null;

        #endregion

        #region TextValue

        /// <summary>
        /// The value as text, or null when it is not text.
        /// </summary>
        public String? TextValue

            => Value?.Type == JTokenType.String
                   ? Value.Value<String>()
                   : null;

        #endregion

        #region (static) Parse(JSON)

        /// <summary>
        /// Read one entry of the "additionalValues" list.
        /// </summary>
        /// <param name="JSON">One entry of the list.</param>
        public static BSMAdditionalValue Parse(JObject JSON)
        {

            var measurand       = BSMFormat.Object(JSON, "measurand");
            var measuredValue   = BSMFormat.Object(JSON, "measuredValue");
            var displayedFormat = BSMFormat.Object(JSON, "displayedFormat");

            return new BSMAdditionalValue {
                       OBIS              = BSMFormat.Text  (measurand,       "id"),
                       Name              = BSMFormat.Text  (measurand,       "name"),
                       Scale             = BSMFormat.Int32Of(measuredValue?["scale"]),
                       ScaleJSON         = measuredValue?["scale"],
                       Unit              = BSMFormat.Text  (measuredValue,   "unit"),
                       UnitEncoded       = BSMFormat.Int32Of(measuredValue?["unitEncoded"]),
                       UnitEncodedJSON   = measuredValue?["unitEncoded"],
                       Value             = measuredValue?["value"],
                       ValueType         = BSMFormat.Text  (measuredValue,   "valueType"),
                       DisplayPrefix     = BSMFormat.Text  (displayedFormat, "prefix"),
                       DisplayPrecision  = (Int32?) BSMFormat.Number(displayedFormat, "precision")
                   };

        }

        #endregion

    }

}
