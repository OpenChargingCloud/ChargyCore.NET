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
    /// Which parts of a charging session actually influence its price.
    ///
    /// This is what lets a GUI tell an EV driver "the parking time was recorded
    /// but not billed" instead of leaving them to guess.
    /// </summary>
    /// <param name="Time">How relevant the charging time is.</param>
    /// <param name="Energy">How relevant the charged energy is.</param>
    /// <param name="Parking">How relevant the parking time is.</param>
    /// <param name="SessionFee">How relevant a session fee is.</param>
    public class ChargingProductRelevance(InformationRelevance?  Time        = null,
                                          InformationRelevance?  Energy      = null,
                                          InformationRelevance?  Parking     = null,
                                          InformationRelevance?  SessionFee  = null)
    {

        #region Properties

        /// <summary>
        /// How relevant the charging time is.
        /// </summary>
        public InformationRelevance?  Time          { get; } = Time;

        /// <summary>
        /// How relevant the charged energy is.
        /// </summary>
        public InformationRelevance?  Energy        { get; } = Energy;

        /// <summary>
        /// How relevant the parking time is.
        /// </summary>
        public InformationRelevance?  Parking       { get; } = Parking;

        /// <summary>
        /// How relevant a session fee is.
        /// </summary>
        public InformationRelevance?  SessionFee    { get; } = SessionFee;

        #endregion


        #region (static) TryParse(JSON, out ChargingProductRelevance)

        /// <summary>
        /// Try to parse the given JSON as a charging product relevance.
        /// </summary>
        /// <param name="JSON">A JSON representation of a charging product relevance.</param>
        /// <param name="ChargingProductRelevance">The parsed charging product relevance.</param>
        public static Boolean TryParse(JObject JSON, out ChargingProductRelevance? ChargingProductRelevance)
        {

            static InformationRelevance? Parse(JToken? JSON)
                => JSON?.Value<String>() is String text
                       ? InformationRelevanceExtensions.TryParse(text)
                       : null;

            ChargingProductRelevance = new ChargingProductRelevance(
                                           Parse(JSON["time"]),
                                           Parse(JSON["energy"]),
                                           Parse(JSON["parking"]),
                                           Parse(JSON["sessionFee"])
                                       );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this charging product relevance.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            if (Time.      HasValue)
                json.Add(new JProperty("time",        Time.      Value.AsText()));

            if (Energy.    HasValue)
                json.Add(new JProperty("energy",      Energy.    Value.AsText()));

            if (Parking.   HasValue)
                json.Add(new JProperty("parking",     Parking.   Value.AsText()));

            if (SessionFee.HasValue)
                json.Add(new JProperty("sessionFee",  SessionFee.Value.AsText()));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this charging product relevance.
        /// </summary>
        public override String ToString()

            => String.Join(
                   ", ",
                   new[] {
                       Time.      HasValue ? $"time: {Time.            Value.AsText()}"       : null,
                       Energy.    HasValue ? $"energy: {Energy.        Value.AsText()}"       : null,
                       Parking.   HasValue ? $"parking: {Parking.      Value.AsText()}"       : null,
                       SessionFee.HasValue ? $"sessionFee: {SessionFee.Value.AsText()}"       : null
                   }.
                   Where(part => part is not null)
               );

        #endregion


    }

}
