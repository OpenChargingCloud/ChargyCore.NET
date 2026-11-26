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
    /// When a tariff element applies, e.g. "only on weekdays between 8 and 18
    /// o'clock, and only above 10 kWh".
    /// </summary>
    /// <param name="StartTime">An optional start time of day.</param>
    /// <param name="EndTime">An optional end time of day.</param>
    /// <param name="StartDate">An optional start date.</param>
    /// <param name="EndDate">An optional end date.</param>
    /// <param name="MinkWh">An optional minimum amount of energy.</param>
    /// <param name="MaxkWh">An optional maximum amount of energy.</param>
    /// <param name="MinPower">An optional minimum charging power.</param>
    /// <param name="MaxPower">An optional maximum charging power.</param>
    /// <param name="MinDuration">An optional minimum duration in seconds.</param>
    /// <param name="MaxDuration">An optional maximum duration in seconds.</param>
    /// <param name="DayOfWeek">Optional days of the week this element applies on.</param>
    public class TariffRestriction(String?                   StartTime    = null,
                                   String?                   EndTime      = null,
                                   String?                   StartDate    = null,
                                   String?                   EndDate      = null,
                                   Decimal?                  MinkWh       = null,
                                   Decimal?                  MaxkWh       = null,
                                   Decimal?                  MinPower     = null,
                                   Decimal?                  MaxPower     = null,
                                   Int64?                    MinDuration  = null,
                                   Int64?                    MaxDuration  = null,
                                   IEnumerable<DayOfWeek>?   DayOfWeek    = null)
    {

        #region Properties

        /// <summary>
        /// An optional start time of day.
        /// </summary>
        public String?                    StartTime      { get; } = StartTime;

        /// <summary>
        /// An optional end time of day.
        /// </summary>
        public String?                    EndTime        { get; } = EndTime;

        /// <summary>
        /// An optional start date.
        /// </summary>
        public String?                    StartDate      { get; } = StartDate;

        /// <summary>
        /// An optional end date.
        /// </summary>
        public String?                    EndDate        { get; } = EndDate;

        /// <summary>
        /// An optional minimum amount of energy.
        /// </summary>
        public Decimal?                   MinkWh         { get; } = MinkWh;

        /// <summary>
        /// An optional maximum amount of energy.
        /// </summary>
        public Decimal?                   MaxkWh         { get; } = MaxkWh;

        /// <summary>
        /// An optional minimum charging power.
        /// </summary>
        public Decimal?                   MinPower       { get; } = MinPower;

        /// <summary>
        /// An optional maximum charging power.
        /// </summary>
        public Decimal?                   MaxPower       { get; } = MaxPower;

        /// <summary>
        /// An optional minimum duration in seconds.
        /// </summary>
        public Int64?                     MinDuration    { get; } = MinDuration;

        /// <summary>
        /// An optional maximum duration in seconds.
        /// </summary>
        public Int64?                     MaxDuration    { get; } = MaxDuration;

        /// <summary>
        /// Optional days of the week this element applies on.
        /// </summary>
        public IReadOnlyList<DayOfWeek>   DayOfWeek      { get; } = DayOfWeek?.ToArray() ?? [];

        #endregion


        #region (static) TryParse(JSON, out TariffRestriction)

        /// <summary>
        /// Try to parse the given JSON as a tariff restriction.
        /// </summary>
        /// <param name="JSON">A JSON representation of a tariff restriction.</param>
        /// <param name="TariffRestriction">The parsed tariff restriction.</param>
        public static Boolean TryParse(JObject JSON, out TariffRestriction? TariffRestriction)
        {

            var daysOfWeek = new List<DayOfWeek>();

            if (JSON["day_of_week"] is JArray dayArray)
                foreach (var day in dayArray)
                {

                    if (day.Type == JTokenType.Integer &&
                        Enum.IsDefined((DayOfWeek) day.Value<Int32>()))
                    {
                        daysOfWeek.Add((DayOfWeek) day.Value<Int32>());
                    }

                    else if (day.Type == JTokenType.String &&
                             Enum.TryParse<DayOfWeek>(day.Value<String>(), true, out var parsedDay))
                    {
                        daysOfWeek.Add(parsedDay);
                    }

                }

            TariffRestriction = new TariffRestriction(
                                    JSON["start_time"]?.  Value<String>(),
                                    JSON["end_time"]?.    Value<String>(),
                                    JSON["start_date"]?.  Value<String>(),
                                    JSON["end_date"]?.    Value<String>(),
                                    JSON["min_kwh"]?.     AsDecimal(),
                                    JSON["max_kwh"]?.     AsDecimal(),
                                    JSON["min_power"]?.   AsDecimal(),
                                    JSON["max_power"]?.   AsDecimal(),
                                    JSON["min_duration"]?.Value<Int64>(),
                                    JSON["max_duration"]?.Value<Int64>(),
                                    daysOfWeek
                                );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this tariff restriction.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            if (StartTime is not null)
                json.Add(new JProperty("start_time",    StartTime));

            if (EndTime   is not null)
                json.Add(new JProperty("end_time",      EndTime));

            if (StartDate is not null)
                json.Add(new JProperty("start_date",    StartDate));

            if (EndDate   is not null)
                json.Add(new JProperty("end_date",      EndDate));

            if (MinkWh.     HasValue)
                json.Add(new JProperty("min_kwh",       MinkWh.     Value));

            if (MaxkWh.     HasValue)
                json.Add(new JProperty("max_kwh",       MaxkWh.     Value));

            if (MinPower.   HasValue)
                json.Add(new JProperty("min_power",     MinPower.   Value));

            if (MaxPower.   HasValue)
                json.Add(new JProperty("max_power",     MaxPower.   Value));

            if (MinDuration.HasValue)
                json.Add(new JProperty("min_duration",  MinDuration.Value));

            if (MaxDuration.HasValue)
                json.Add(new JProperty("max_duration",  MaxDuration.Value));

            if (DayOfWeek.Count > 0)
                json.Add(new JProperty("day_of_week",   new JArray(DayOfWeek.Select(day => (Int32) day))));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this tariff restriction.
        /// </summary>
        public override String ToString()

            => String.Join(
                   ", ",
                   new[] {
                       StartTime is not null || EndTime is not null ? $"{StartTime ?? ""}-{EndTime ?? ""}" : null,
                       DayOfWeek.Count > 0                          ? String.Join("/", DayOfWeek)          : null
                   }.
                   Where(part => part is not null)
               );

        #endregion


    }

}
