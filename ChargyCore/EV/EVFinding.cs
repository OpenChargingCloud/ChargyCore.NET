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

namespace cloud.charging.open.chargy.EV
{

    /// <summary>
    /// One thing the CTR-EV verification found, e.g. "EV_CHAIN_BROKEN".
    /// </summary>
    /// <param name="Code">The machine-readable code, e.g. "EV_CHAIN_BROKEN".</param>
    /// <param name="Severity">How serious it is.</param>
    /// <param name="Details">A human-readable explanation.</param>
    public sealed class EVFinding(String             Code,
                                  EVFindingSeverity  Severity,
                                  String             Details)
    {

        #region Properties

        /// <summary>
        /// The machine-readable code, e.g. "EV_CHAIN_BROKEN".
        /// </summary>
        public String             Code        { get; } = Code;

        /// <summary>
        /// How serious it is.
        /// </summary>
        public EVFindingSeverity  Severity    { get; } = Severity;

        /// <summary>
        /// A human-readable explanation.
        /// </summary>
        public String             Details     { get; } = Details;

        #endregion

        #region (static) Error / Warning / Info

        /// <summary>
        /// An error.
        /// </summary>
        /// <param name="Code">The machine-readable code.</param>
        /// <param name="Details">A human-readable explanation.</param>
        public static EVFinding Error  (String Code, String Details) => new (Code, EVFindingSeverity.Error,         Details);

        /// <summary>
        /// A warning.
        /// </summary>
        /// <param name="Code">The machine-readable code.</param>
        /// <param name="Details">A human-readable explanation.</param>
        public static EVFinding Warning(String Code, String Details) => new (Code, EVFindingSeverity.Warning,       Details);

        /// <summary>
        /// An informational finding.
        /// </summary>
        /// <param name="Code">The machine-readable code.</param>
        /// <param name="Details">A human-readable explanation.</param>
        public static EVFinding Info   (String Code, String Details) => new (Code, EVFindingSeverity.Informational, Details);

        #endregion

        #region (internal, static) AddNew(Findings, More)

        /// <summary>
        /// Add findings unless the same code with the same details is known.
        /// </summary>
        internal static void AddNew(List<EVFinding> Findings, IEnumerable<EVFinding> More)
        {
            foreach (var finding in More)
                if (!Findings.Any(known => known.Code == finding.Code && known.Details == finding.Details))
                    Findings.Add(finding);
        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// The JSON representation upstream uses: { code, severity, details }.
        /// </summary>
        public JObject ToJSON()

            => new (
                   new JProperty("code",      Code),
                   new JProperty("severity",  Severity.AsText()),
                   new JProperty("details",   Details)
               );

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this finding.
        /// </summary>
        public override String ToString()

            => $"{Code} ({Severity.AsText()}): {Details}";

        #endregion

    }

}
