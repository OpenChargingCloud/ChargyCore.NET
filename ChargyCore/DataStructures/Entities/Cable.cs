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

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// The charging cable of a connector, including the resistance used to
    /// compensate for the energy lost in it.
    ///
    /// The loss compensation matters for the bill: some charging stations meter
    /// before the cable and then subtract the calculated loss, and an EV driver
    /// has to be able to see that this happened.
    /// </summary>
    /// <param name="Length">An optional cable length.</param>
    /// <param name="Resistance">An optional cable resistance.</param>
    /// <param name="ResistanceUnit">An optional unit of the resistance.</param>
    /// <param name="LossCompensation">An optional description of the loss compensation.</param>
    /// <param name="LossCompensationId">An optional identification of the loss compensation.</param>
    public class Cable(Decimal?  Length              = null,
                       Decimal?  Resistance          = null,
                       String?   ResistanceUnit      = null,
                       String?   LossCompensation    = null,
                       String?   LossCompensationId  = null)
    {

        #region Properties

        /// <summary>
        /// An optional cable length.
        /// </summary>
        public Decimal?  Length                { get; } = Length;

        /// <summary>
        /// An optional cable resistance.
        /// </summary>
        public Decimal?  Resistance            { get; } = Resistance;

        /// <summary>
        /// An optional unit of the resistance.
        /// </summary>
        public String?   ResistanceUnit        { get; } = ResistanceUnit;

        /// <summary>
        /// An optional description of the loss compensation.
        /// </summary>
        public String?   LossCompensation      { get; } = LossCompensation;

        /// <summary>
        /// An optional identification of the loss compensation.
        /// </summary>
        public String?   LossCompensationId    { get; } = LossCompensationId;

        #endregion


        #region (static) TryParse(JSON, out Cable)

        /// <summary>
        /// Try to parse the given JSON as a charging cable.
        /// </summary>
        /// <param name="JSON">A JSON representation of a charging cable.</param>
        /// <param name="Cable">The parsed charging cable.</param>
        public static Boolean TryParse(JObject JSON, out Cable? Cable)
        {

            Cable = new Cable(
                        JSON["length"]?.            AsDecimal(),
                        JSON["resistance"]?.        AsDecimal(),
                        JSON["resistanceUnit"]?.    Value<String>(),
                        JSON["lossCompensation"]?.  Value<String>(),
                        JSON["lossCompensationId"]?.Value<String>()
                    );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this charging cable.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            if (Length.    HasValue)
                json.Add(new JProperty("length",              Length.    Value));

            if (LossCompensation   is not null)
                json.Add(new JProperty("lossCompensation",    LossCompensation));

            if (LossCompensationId is not null)
                json.Add(new JProperty("lossCompensationId",  LossCompensationId));

            if (Resistance.HasValue)
                json.Add(new JProperty("resistance",          Resistance.Value));

            if (ResistanceUnit     is not null)
                json.Add(new JProperty("resistanceUnit",      ResistanceUnit));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this charging cable.
        /// </summary>
        public override String ToString()

            => $"{Length?.ToString() ?? "?"} m, {Resistance?.ToString() ?? "?"} {ResistanceUnit ?? ""}".Trim();

        #endregion


    }

}
