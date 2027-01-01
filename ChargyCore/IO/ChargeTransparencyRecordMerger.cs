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

using System.Globalization;
using System.Text.RegularExpressions;

using org.GraphDefined.Vanaheimr.Illias;

using cloud.charging.open.chargy.Formats.OCMF;

#endregion

namespace cloud.charging.open.chargy.IO
{

    /// <summary>
    /// Merges several charge transparency records into one, the way ChargyCore.TS
    /// does since 0.19.1.
    ///
    /// Nothing that one of the records contributed is dropped, not even when it
    /// contradicts another: two contracts, or two public keys claimed for the
    /// same meter, are both kept, because deciding between them is the
    /// verification's job, and it can only do that when it sees both (see
    /// <see cref="Formats.EnergyMeterIndex"/>). The warnings, errors and invalid
    /// data sets of every record are kept for the same reason. The records
    /// themselves are not changed: the merge builds a new record.
    /// </summary>
    public static partial class ChargeTransparencyRecordMerger
    {

        #region Merge(Records)

        /// <summary>
        /// Merge the given charge transparency records into a new one.
        /// </summary>
        /// <param name="Records">The charge transparency records to merge.</param>
        public static ChargeTransparencyRecord Merge(IEnumerable<ChargeTransparencyRecord> Records)
        {

            var records = Records.ToArray();
            var merged  = NewMergeTarget(records);

            foreach (var record in records)
                AppendContents(merged, record);

            return merged;

        }

        #endregion

        #region NewMergeTarget(Records)

        /// <summary>
        /// A new, empty charge transparency record that describes the given
        /// records as a whole.
        ///
        /// The first identification and context win. Of the descriptions, the
        /// first one in each language wins. The time span runs from the earliest
        /// begin to the latest end, compared as instants: "10:00+02:00" is earlier
        /// than "09:00Z", however the strings sort.
        ///
        /// Of what OCMF documents state beside their sessions, such as a tariff
        /// text, only that remains which is the same in every record. It must not
        /// appear to belong to the other sessions.
        /// </summary>
        /// <param name="Records">The charge transparency records to merge.</param>
        public static ChargeTransparencyRecord NewMergeTarget(IEnumerable<ChargeTransparencyRecord> Records)
        {

            var                   id           = "";
            IEnumerable<String>?  context      = null;
            String?               begin        = null;
            String?               end          = null;
            I18NString?           description  = null;

            foreach (var record in Records)
            {

                if (id.Length == 0)
                    id = record.Id;

                if (context is null || !context.Any())
                    context = record.Context;

                if (record.Description is not null)
                    foreach (var text in record.Description)
                        if (description is null || !description.Any(existing => existing.Language == text.Language))
                            description = (description ?? I18NString.Empty).Set(text.Language, text.Text);

                begin = Boundary(begin, record.Begin, Earliest: true);
                end   = Boundary(end,   record.End,   Earliest: false);

            }

            var ocmf = Records.Select(record => (record as OCMFChargeTransparencyRecord)?.OCMF).ToArray();

            if (ocmf.Length > 0 && ocmf.All(info => info is not null))
            {

                var common = OCMFInfo.CommonTo([.. ocmf.OfType<OCMFInfo>() ]);

                if (common.ToJSON().HasValues)
                    return new OCMFChargeTransparencyRecord(
                               id,
                               common,
                               context,
                               begin,
                               end,
                               Description: description
                           );

            }

            return new ChargeTransparencyRecord(
                       id,
                       context,
                       begin,
                       end,
                       description
                   );

        }

        #endregion

        #region AppendContents(Target, Source)

        /// <summary>
        /// Append everything the source record holds to the target record.
        /// </summary>
        /// <param name="Target">The merged record.</param>
        /// <param name="Source">One of the records merged into it.</param>
        public static void AppendContents(ChargeTransparencyRecord  Target,
                                          ChargeTransparencyRecord  Source)
        {

            Target.Originals = [.. Target.Originals, .. Source.Originals];
            foreach (var contract                in Source.Contracts)                 Target.AddContract               (contract);
            foreach (var chargingStationOperator in Source.ChargingStationOperators)  Target.AddChargingStationOperator(chargingStationOperator);
            foreach (var chargingPool            in Source.ChargingPools)             Target.AddChargingPool           (chargingPool);
            foreach (var chargingStation         in Source.ChargingStations)          Target.AddChargingStation        (chargingStation);
            foreach (var chargingTariff          in Source.ChargingTariffs)           Target.AddChargingTariff         (chargingTariff);
            foreach (var publicKey               in Source.PublicKeys)                Target.AddPublicKey              (publicKey);
            foreach (var chargingSession         in Source.ChargingSessions)          Target.AddChargingSession        (chargingSession);
            foreach (var eMobilityProvider       in Source.EMobilityProviders)        Target.AddEMobilityProvider      (eMobilityProvider);
            // Forgetting these here is how upstream lost a party in every
            // merge until a02c7a0.
            foreach (var gridOperator            in Source.GridOperators)             Target.AddGridOperator           (gridOperator);
            foreach (var mediationService        in Source.MediationServices)         Target.AddMediationService       (mediationService);
            foreach (var warning                 in Source.Warnings)                  Target.AddWarning                (warning);
            foreach (var error                   in Source.Errors)                    Target.AddError                  (error);
            foreach (var invalidDataSet          in Source.InvalidDataSets)           Target.AddInvalidDataSet         (invalidDataSet);

        }

        #endregion

        #region InstantForMerge(Timestamp)

        /// <summary>
        /// The instant a timestamp of a charge transparency record names, or null
        /// when it does not parse.
        ///
        /// A decimal comma is read as a decimal point, and a timestamp without
        /// any offset is read as UTC — on every machine, so that two verifiers
        /// in different time zones merge the same records into the same span.
        /// </summary>
        /// <param name="Timestamp">A timestamp.</param>
        public static DateTimeOffset? InstantForMerge(String Timestamp)
        {

            var trimmed    = Timestamp.Trim();
            var comma      = trimmed.IndexOf(',');
            var iso        = comma >= 0
                                 ? trimmed[..comma] + "." + trimmed[(comma + 1)..]
                                 : trimmed;

            if (BareTimestampRegex().IsMatch(iso))
                iso += "Z";

            return DateTimeOffset.TryParse(iso,
                                           CultureInfo.InvariantCulture,
                                           DateTimeStyles.AssumeUniversal | DateTimeStyles.AllowWhiteSpaces,
                                           out var instant)
                       ? instant
                       : null;

        }

        #endregion


        #region (private, static) Boundary(Current, Incoming, Earliest)

        /// <summary>
        /// Of the current and the incoming boundary of a time span, the one that
        /// is earlier (for a begin) or later (for an end).
        ///
        /// An incoming timestamp that does not parse never replaces anything; a
        /// current one that does not parse is replaced by any that does.
        /// </summary>
        private static String? Boundary(String?  Current,
                                        String?  Incoming,
                                        Boolean  Earliest)
        {

            if (String.IsNullOrEmpty(Incoming))
                return Current;

            if (String.IsNullOrEmpty(Current))
                return Incoming;

            var next      = InstantForMerge(Incoming);
            var previous  = InstantForMerge(Current);

            if (next.HasValue &&
               (!previous.HasValue || (Earliest ? next.Value < previous.Value
                                                : next.Value > previous.Value)))
            {
                return Incoming;
            }

            return Current;

        }

        #endregion

        #region (private, static) Regular expressions

        /// <summary>
        /// A date and time of day without any offset, e.g. "2026-01-31T10:00:00.5".
        /// </summary>
        [GeneratedRegex("^[0-9]{4}-[0-9]{2}-[0-9]{2}[Tt][0-9:.]+$")]
        private static partial Regex BareTimestampRegex();

        #endregion

    }

}
