/*
 * Copyright (c) 2018-2027 GraphDefined GmbH <achim.friedland@graphdefined.com>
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

namespace cloud.charging.open.chargy.Formats.OCMF
{

    /// <summary>
    /// What the series of an OCMF charging session say about its completeness, for
    /// readings an OCMF document was read into and for those of a record read as JSON
    /// (ChargyCore.TS SessionVerification.ts, e601b37).
    /// </summary>
    internal static class OCMFSeries
    {

        #region (static) IsStopCode(Transaction)

        /// <summary>
        /// OCMF TX has four specific termination reasons in addition to E.
        /// </summary>
        /// <param name="Transaction">An OCMF "TX" value.</param>
        public static Boolean IsStopCode(String? Transaction)

            => Transaction is "E" or "L" or "R" or "A" or "P";

        #endregion

        #region (static) Supplementary(Measurements)

        /// <summary>
        /// Series with a single reading out of a signed document that states the begin
        /// and the end of the transaction for another register. KEBA adds the value of
        /// a further register to each record that way. The document itself must state one
        /// reading of this register only: a second one was removed from the record shown.
        /// The payload is reliable once the reading was verified against its document.
        /// </summary>
        /// <param name="Measurements">All series of a charging session.</param>
        public static IReadOnlySet<Measurement> Supplementary(IReadOnlyList<Measurement> Measurements)
        {

            var whole = new HashSet<String>(StringComparer.Ordinal);

            foreach (var measurement in Measurements)
            {

                var begins = new HashSet<String>(StringComparer.Ordinal);

                foreach (var value in measurement.Values)
                {

                    if (RawOf(value) is not String raw)
                        continue;

                    var transaction = TransactionOf(value);

                    if (transaction == "B")
                        begins.Add(raw);

                    else if (IsStopCode(transaction) && begins.Contains(raw))
                        whole.Add(raw);

                }

            }

            return Measurements.Where(measurement => measurement.Values.Count == 1              &&
                                                     RawOf(measurement.Values[0]) is String raw &&
                                                     whole.Contains(raw)                        &&
                                                     StatedOnce(measurement.Values[0], measurement.OBIS)).
                                ToHashSet<Measurement>(ReferenceEqualityComparer.Instance);

        }

        #endregion

        #region (static) HasPaginationGap(Measurements)

        /// <summary>
        /// OCMF counts every signed document of a transaction without a gap (PG). The
        /// counter belongs to the document, so all series of the session count together.
        /// Some vendors give every document of a transaction the same counter.
        /// </summary>
        /// <param name="Measurements">All series of a charging session.</param>
        public static Boolean HasPaginationGap(IReadOnlyList<Measurement> Measurements)
        {

            var counters = Measurements.SelectMany(measurement => measurement.Values).
                                        Select    (CounterOf).
                                        OfType<UInt64>().
                                        Distinct  ().
                                        Order     ().
                                        ToArray   ();

            return counters.Zip(counters.Skip(1)).Any(pair => pair.Second - pair.First != 1);

        }

        #endregion

        #region (static) ReadingOf(Value)

        /// <summary>
        /// The reading as it was read from its OCMF document, now or when it was verified again.
        /// </summary>
        /// <param name="Value">A reading.</param>
        public static OCMFMeasurementValue? ReadingOf(MeasurementValue Value)

            => Value as OCMFMeasurementValue ?? Value.ReverifiedOCMF;

        #endregion


        #region (private, static) What a reading and its document state

        private static JObject? StoredDocument(MeasurementValue Value)

            => Value.FormatProperties?["ocmfDocument"] as JObject;

        private static String? RawOf(MeasurementValue Value)

            => ReadingOf(Value)?.Document.Raw ?? Text(StoredDocument(Value)?["raw"]);

        private static String? TransactionOf(MeasurementValue Value)

            => ReadingOf(Value) is OCMFMeasurementValue reading
                   ? reading.Transaction
                   : Text(Value.FormatProperties?["transaction"]);

        // Fiscal readings have a counter of their own.
        private static UInt64? CounterOf(MeasurementValue Value)
        {

            if (ReadingOf(Value) is OCMFMeasurementValue reading)
                return reading.TransactionType != OCMFTransactionType.Fiscal
                           ? reading.Pagination
                           : null;

            return Text(Value.FormatProperties?["transactionType"]) != "fiscal"      &&
                   Value.FormatProperties?["pagination"] is JValue { Type: JTokenType.Integer } counter &&
                   UInt64.TryParse(counter.ToString(System.Globalization.CultureInfo.InvariantCulture), out var pagination)
                       ? pagination
                       : null;

        }

        private static Boolean StatedOnce(MeasurementValue Value, String? OBIS)
        {

            var payload = ReadingOf(Value)?.Document.Payload ?? StoredDocument(Value)?["payload"] as JObject;

            if (payload?["RD"] is not JArray readings)
                return false;

            // An omitted register is the one of the reading before.
            String? register = null;

            return readings.OfType<JObject>().
                            Count (reading => (register = Text(reading["RI"]) ?? register) == OBIS) == 1;

        }

        private static String? Text(JToken? JSON)

            => JSON is JValue { Type: JTokenType.String } value
                   ? value.Value<String>()
                   : null;

        #endregion

    }

}
