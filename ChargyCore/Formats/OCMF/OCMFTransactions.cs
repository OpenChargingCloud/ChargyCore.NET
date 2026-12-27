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

namespace cloud.charging.open.chargy.Formats.OCMF
{

    /// <summary>
    /// Splits the OCMF documents of one gateway, meter and user into charging
    /// transactions (ChargyCore.TS OCMFTransactions.ts, e601b37).
    ///
    /// The signed pagination counter (PG) gives the order, since it rises with every
    /// document while a clock may be unset. A transaction starts with its begin
    /// reading (TX "B"), or with a document after the end of the previous one, whose
    /// begin is then missing. A signed document is never divided. The documents of a
    /// transaction keep their given order, and transactions follow their first document.
    /// </summary>
    internal static class OCMFTransactions
    {

        #region Data

        // JavaScript's Number.MAX_SAFE_INTEGER: both implementations have to order alike.
        private const UInt64 MaxCounter = 9007199254740991;

        /// <summary>
        /// The text of a timestamp that is not one still tells two readings apart.
        /// </summary>
        private readonly record struct Instant(Int64? Milliseconds, String? Text);

        private sealed record DocumentFacts(Int32     Index,
                                            UInt64    PG,
                                            Int64     First,
                                            Boolean   Marked,
                                            Instant?  Begin,
                                            Instant?  Stop);

        private sealed class Transaction
        {

            public List<Int32>      Documents    { get; } = [];
            public HashSet<UInt64>  Counters     { get; } = [];
            public Instant?         Begin        { get; set; }
            public Instant?         Stop         { get; set; }

            /// <summary>
            /// One document states both the begin and the end.
            /// </summary>
            public Boolean          Whole        { get; set; }

        }

        #endregion


        #region Split(Documents)

        /// <summary>
        /// The documents of each charging transaction.
        /// </summary>
        /// <param name="Documents">OCMF documents that name the same gateway, meter and user.</param>
        public static List<List<OCMFDocument>> Split(IReadOnlyList<OCMFDocument> Documents)
        {

            var facts   = new List<DocumentFacts>();
            var fiscal  = new List<Int32>();

            for (var index = 0; index < Documents.Count; index++)
            {

                var payload = Documents[index].Payload;

                if (CounterOf(payload, 't') is UInt64 pg && payload["RD"] is JArray readings)
                    facts.Add(FactsOf(readings, index, pg));

                else if (CounterOf(payload, 'f').HasValue)
                    fiscal.Add(index);

                // Without a readable counter there is no order. The session parser names the fault.
                else
                    return [ [.. Documents] ];

            }

            var transactions = new List<Transaction>();

            foreach (var document in facts.OrderBy(document => document.PG).
                                           ThenBy (document => document.First).
                                           ThenBy (document => document.Index))
            {

                var transaction = transactions.LastOrDefault();

                if (transaction is null || !BelongsTo(transaction, document))
                {
                    transaction = new Transaction();
                    transactions.Add(transaction);
                }

                transaction.Documents.Add(document.Index);
                transaction.Counters. Add(document.PG);
                transaction.Begin ??= document.Begin;
                transaction.Stop    = document.Stop ?? transaction.Stop;
                transaction.Whole  |= document.Begin.HasValue && document.Stop.HasValue;

            }

            // Fiscal readings refer to no transaction. Next to several they stay on their own.
            if (transactions.Count < 2)
                return [ [.. Documents] ];

            var groups = transactions.Select(transaction => transaction.Documents.Order().ToList()).ToList();

            if (fiscal.Count > 0)
                groups.Add(fiscal);

            return [.. groups.OrderBy(group => group[0]).
                              Select (group => group.Select(index => Documents[index]).ToList()) ];

        }

        #endregion


        #region (private, static) BelongsTo(Transaction, Document)

        /// <summary>
        /// Whether the next document continues the given transaction.
        /// </summary>
        private static Boolean BelongsTo(Transaction    Transaction,
                                         DocumentFacts  Document)
        {

            if (!Document.Marked)
                return true;

            // Some vendors use the counter as the number of the transaction.
            if (Transaction.Counters.Contains(Document.PG))
                return Document.Begin is null || Transaction.Begin is null || Document.Begin == Transaction.Begin;

            // The start reading may be signed again together with the end. Two documents
            // which state a whole transaction each are two transactions, even when a
            // clock that was never set gives both the same instants.
            if (Document.Begin is not null)
                return Transaction.Begin == Document.Begin &&
                      (Transaction.Stop is null || (!Transaction.Whole && Transaction.Stop == Document.Stop));

            return Transaction.Stop is null || Transaction.Stop == Document.Stop;

        }

        #endregion

        #region (private, static) FactsOf  (Readings, Index, PG)

        /// <summary>
        /// What the readings of one document say about its place in a transaction.
        /// </summary>
        private static DocumentFacts FactsOf(JArray  Readings,
                                             Int32   Index,
                                             UInt64  PG)
        {

            Int64?    first   = null;
            Instant?  begin   = null;
            Instant?  stop    = null;
            JToken?   tm      = null;
            JToken?   tx      = null;
            var       marked  = false;

            foreach (var reading in Readings.OfType<JObject>())
            {

                // A field equal to the one of the previous reading may be omitted.
                tm = reading["TM"] ?? tm;
                tx = reading["TX"] ?? tx;

                var at = InstantOf(tm);
                first ??= at?.Milliseconds;

                if (tx is null)
                    continue;

                marked = true;

                var transaction = tx.Type == JTokenType.String ? tx.Value<String>() : null;

                if (transaction == "B")
                    begin ??= at;

                else if (OCMFSeries.IsStopCode(transaction))
                    stop = at;

            }

            return new DocumentFacts(Index, PG, first ?? 0, marked, begin, stop);

        }

        #endregion

        #region (private, static) CounterOf(Payload, Context)

        /// <summary>
        /// The pagination counter of a document, when it counts in the given context.
        /// </summary>
        private static UInt64? CounterOf(JObject Payload, Char Context)

            => Payload["PG"] is JValue { Type: JTokenType.String } paging &&
               paging.Value<String>() is { Length: > 1 } text             &&
               Char.ToLowerInvariant(text[0]) == Context                  &&
               UInt64.TryParse(text.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var counter) &&
               counter <= MaxCounter
                   ? counter
                   : null;

        #endregion

        #region (private, static) InstantOf(Timestamp)

        /// <summary>
        /// The instant of an OCMF timestamp, e.g. "2019-06-26T08:57:44,337+0000 U".
        /// </summary>
        private static Instant? InstantOf(JToken? Timestamp)
        {

            if (Timestamp?.Type != JTokenType.String)
                return null;

            var text = Timestamp.Value<String>()!.Split(' ')[0];

            return DateTimeOffset.TryParse(OCMFFormat.ToISO8601(text), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time)
                       ? new Instant(time.ToUnixTimeMilliseconds(), null)
                       : new Instant(null, text);

        }

        #endregion

    }

}
