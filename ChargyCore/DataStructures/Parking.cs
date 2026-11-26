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

#endregion

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// A stretch of time during which the vehicle occupied the parking space,
    /// including whether it stayed beyond the end of charging.
    /// </summary>
    /// <param name="Id">The identification of the parking period.</param>
    /// <param name="Begin">The start of the parking period.</param>
    /// <param name="Context">An optional JSON-LD context.</param>
    /// <param name="End">An optional end of the parking period.</param>
    /// <param name="Overstay">Whether the vehicle stayed beyond the end of charging.</param>
    public class Parking(String                Id,
                         String                Begin,
                         IEnumerable<String>?  Context   = null,
                         String?               End       = null,
                         Boolean?              Overstay  = null)
    {

        #region Properties

        /// <summary>
        /// The identification of the parking period.
        /// </summary>
        public String                 Id               { get; } = Id;

        /// <summary>
        /// The start of the parking period.
        /// </summary>
        public String                 Begin            { get; } = Begin;

        /// <summary>
        /// An optional JSON-LD context.
        /// </summary>
        public IReadOnlyList<String>  JSONLDContext    { get; } = Context?.ToArray() ?? [];

        /// <summary>
        /// An optional end of the parking period.
        /// </summary>
        public String?                End              { get; } = End;

        /// <summary>
        /// Whether the vehicle stayed beyond the end of charging.
        /// </summary>
        public Boolean?               Overstay         { get; } = Overstay;

        #endregion


        #region (static) TryParse(JSON, out Parking)

        /// <summary>
        /// Try to parse the given JSON as a parking period.
        /// </summary>
        /// <param name="JSON">A JSON representation of a parking period.</param>
        /// <param name="Parking">The parsed parking period.</param>
        public static Boolean TryParse(JObject JSON, out Parking? Parking)
        {

            Parking = null;

            var id    = JSON["@id"]?.  Value<String>();
            var begin = JSON["begin"]?.Value<String>();

            if (String.IsNullOrWhiteSpace(id) || begin is null)
                return false;

            Parking = new Parking(
                          id,
                          begin,
                          PublicKey.ParseContext(JSON["@context"]),
                          JSON["end"]?.     Value<String>(),
                          JSON["overstay"]?.Value<Boolean>()
                      );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this parking period.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(
                           new JProperty("@id", Id)
                       );

            if (JSONLDContext.Count == 1)
                json.Add(new JProperty("@context",  JSONLDContext[0]));

            else if (JSONLDContext.Count > 1)
                json.Add(new JProperty("@context",  new JArray(JSONLDContext)));

            json.Add(new JProperty("begin",         Begin));

            if (End is not null)
                json.Add(new JProperty("end",       End));

            if (Overstay.HasValue)
                json.Add(new JProperty("overstay",  Overstay.Value));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this parking period.
        /// </summary>
        public override String ToString()

            => $"{Begin}{(End is not null ? $" - {End}" : "")}{(Overstay == true ? " (overstay)" : "")}";

        #endregion


    }

}
