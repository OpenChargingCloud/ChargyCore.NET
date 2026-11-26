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

namespace cloud.charging.open.chargy.Formats.QIDigital
{

    /// <summary>
    /// The facts every Digital Calibration Certificate states about itself.
    /// </summary>
    public class CoreData(String?                          CountryCode               = null,
                          IEnumerable<String>?             UsedLanguages             = null,
                          IEnumerable<String>?             MandatoryLanguages        = null,
                          String?                          UniqueIdentifier          = null,
                          IEnumerable<DCCIdentification>?  Identifications           = null,
                          String?                          ReceiptDate               = null,
                          String?                          BeginPerformanceDate      = null,
                          String?                          EndPerformanceDate        = null,
                          PerformanceLocation?             PerformanceLocation       = null,
                          String?                          IssueDate                 = null,
                          ReportAmendedSubstituted?        ReportAmendedSubstituted  = null,
                          DCCHash?                         PreviousReport            = null) : IDCCElement
    {

        /// <summary>
        /// The ISO 3166 country code of the certificate.
        /// </summary>
        public String?                           CountryCode                 { get; } = CountryCode;

        /// <summary>
        /// The ISO 639 languages the certificate is written in.
        /// </summary>
        public IReadOnlyList<String>             UsedLanguages               { get; } = UsedLanguages?.     ToArray() ?? [];

        /// <summary>
        /// The languages it must be read in.
        /// </summary>
        public IReadOnlyList<String>             MandatoryLanguages          { get; } = MandatoryLanguages?.ToArray() ?? [];

        /// <summary>
        /// What makes this certificate this certificate.
        /// </summary>
        public String?                           UniqueIdentifier            { get; } = UniqueIdentifier;

        /// <summary>
        /// Further identifications.
        /// </summary>
        public IReadOnlyList<DCCIdentification>  Identifications             { get; } = Identifications?.   ToArray() ?? [];

        /// <summary>
        /// When the item arrived at the laboratory.
        /// </summary>
        public String?                           ReceiptDate                 { get; } = ReceiptDate;

        /// <summary>
        /// When the calibration began.
        /// </summary>
        public String?                           BeginPerformanceDate        { get; } = BeginPerformanceDate;

        /// <summary>
        /// When it ended.
        /// </summary>
        public String?                           EndPerformanceDate          { get; } = EndPerformanceDate;

        /// <summary>
        /// Where it was performed.
        /// </summary>
        public PerformanceLocation?              PerformanceLocation         { get; } = PerformanceLocation;

        /// <summary>
        /// When the certificate was issued.
        /// </summary>
        public String?                           IssueDate                   { get; } = IssueDate;

        /// <summary>
        /// Which certificate this one replaces.
        /// </summary>
        public ReportAmendedSubstituted?         ReportAmendedSubstituted    { get; } = ReportAmendedSubstituted;

        /// <summary>
        /// The previous report.
        /// </summary>
        public DCCHash?                          PreviousReport              { get; } = PreviousReport;

        /// <summary>
        /// Read the core data out of its JSON.
        /// </summary>
        public static CoreData Parse(JObject JSON)

            => new (
                   DCC.Text     (JSON, "countryCodeISO3166_1"),
                   DCC.Texts    (JSON, "usedLangCodeISO639_1"),
                   DCC.Texts    (JSON, "mandatoryLangCodeISO639_1"),
                   DCC.Text     (JSON, "uniqueIdentifier"),
                   DCC.Array    (JSON, "identifications", DCCIdentification.Parse),
                   DCC.Timestamp(JSON, "receiptDate"),
                   DCC.Timestamp(JSON, "beginPerformanceDate"),
                   DCC.Timestamp(JSON, "endPerformanceDate"),
                   DCC.Object   (JSON, "performanceLocation")      is JObject location    ? QIDigital.PerformanceLocation.Parse(location)     : null,
                   DCC.Timestamp(JSON, "issueDate"),
                   DCC.Object   (JSON, "reportAmendedSubstituted") is JObject replacement ? QIDigital.ReportAmendedSubstituted.Parse(replacement) : null,
                   DCC.Object   (JSON, "previousReport")           is JObject previous    ? DCCHash.Parse(previous)                           : null
               );

        /// <summary>
        /// Return a JSON representation of the core data.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            DCC.AddIfSet(json, "countryCodeISO3166_1",       CountryCode);
            DCC.AddIfSet(json, "usedLangCodeISO639_1",       UsedLanguages);
            DCC.AddIfSet(json, "mandatoryLangCodeISO639_1",  MandatoryLanguages);
            DCC.AddIfSet(json, "uniqueIdentifier",           UniqueIdentifier);
            DCC.AddIfSet(json, "identifications",            Identifications);
            DCC.AddIfSet(json, "receiptDate",                ReceiptDate);
            DCC.AddIfSet(json, "beginPerformanceDate",       BeginPerformanceDate);
            DCC.AddIfSet(json, "endPerformanceDate",         EndPerformanceDate);
            DCC.AddIfSet(json, "performanceLocation",        PerformanceLocation);
            DCC.AddIfSet(json, "issueDate",                  IssueDate);
            DCC.AddIfSet(json, "reportAmendedSubstituted",   ReportAmendedSubstituted);
            DCC.AddIfSet(json, "previousReport",             PreviousReport);

            return json;

        }

    }

}
