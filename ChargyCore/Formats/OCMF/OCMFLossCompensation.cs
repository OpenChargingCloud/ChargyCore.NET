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

namespace cloud.charging.open.chargy.Formats.OCMF
{

    /// <summary>
    /// What a meter states about the charging cable it compensates for.
    ///
    /// A cable has a resistance, and the energy lost in it is measured by nobody:
    /// the meter sits at the wall, the car is at the other end. A meter that
    /// compensates for that loss has to say so, and say by how much, because the
    /// number it then reports is no longer only what it measured.
    /// </summary>
    /// <param name="Resistance">The resistance the meter compensates for, OCMF "LR".</param>
    /// <param name="Unit">The unit of the resistance, OCMF "LU".</param>
    /// <param name="Name">An optional name of the compensation, OCMF "LN".</param>
    /// <param name="Identification">An optional identification of the compensation, OCMF "LI".</param>
    public class OCMFLossCompensation(Decimal   Resistance,
                                      String    Unit,
                                      String?   Name            = null,
                                      Decimal?  Identification  = null)
    {

        #region Properties

        /// <summary>
        /// The resistance the meter compensates for, OCMF "LR".
        /// </summary>
        public Decimal   Resistance        { get; } = Resistance;

        /// <summary>
        /// The unit of the resistance, OCMF "LU".
        /// </summary>
        public String    Unit              { get; } = Unit;

        /// <summary>
        /// An optional name of the compensation, OCMF "LN".
        /// </summary>
        public String?   Name              { get; } = Name;

        /// <summary>
        /// An optional identification of the compensation, OCMF "LI".
        /// </summary>
        public Decimal?  Identification    { get; } = Identification;

        #endregion


        #region (static) TryParse(JSON, out LossCompensation)

        /// <summary>
        /// Try to read the loss compensation of an OCMF payload.
        ///
        /// Both the resistance and its unit have to be there. A resistance without
        /// a unit is not a resistance, and a compensation that cannot be stated is
        /// one an EV driver cannot check.
        /// </summary>
        /// <param name="JSON">The value of an OCMF "LC" field.</param>
        /// <param name="LossCompensation">The parsed loss compensation.</param>
        public static Boolean TryParse(JObject? JSON, out OCMFLossCompensation? LossCompensation)
        {

            LossCompensation = null;

            if (JSON is null)
                return false;

            var resistance = JSON["LR"];
            var unit       = JSON["LU"];

            if (resistance is null ||
                resistance.Type is not (JTokenType.Integer or JTokenType.Float) ||
                unit       is null ||
                unit.      Type is not JTokenType.String ||
                unit.Value<String>() is not String unitName ||
                unitName.Length == 0)
            {
                return false;
            }

            LossCompensation = new OCMFLossCompensation(
                                   resistance.AsDecimal(),
                                   unitName,
                                   JSON["LN"]?.Type == JTokenType.String
                                       ? JSON["LN"]!.Value<String>()
                                       : null,
                                   JSON["LI"]?.Type is JTokenType.Integer or JTokenType.Float
                                       ? JSON["LI"]!.AsDecimal()
                                       : null
                               );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this loss compensation, in the field
        /// names the meter signed it under.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            if (Name           is not null)
                json.Add(new JProperty("LN",  Name));

            if (Identification.HasValue)
                json.Add(new JProperty("LI",  Identification.Value));

            json.Add(new JProperty("LR",      Resistance));
            json.Add(new JProperty("LU",      Unit));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this loss compensation.
        /// </summary>
        public override String ToString()

            => $"{Resistance} {Unit}{(Name is not null ? $" ({Name})" : "")}";

        #endregion


    }

}
