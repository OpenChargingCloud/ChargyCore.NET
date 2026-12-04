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
    /// The energy balance of a charging session, per direction.
    /// </summary>
    /// <param name="Status">The verdict.</param>
    /// <param name="Charge">The balance of the charge direction.</param>
    /// <param name="Discharge">The balance of the discharge direction.</param>
    /// <param name="AuxiliaryEnergy">The total EV auxiliary energy, e.g. "0.4 kWh".</param>
    public sealed class EVReconciliationVerificationResult(EVVerificationStatus                     Status,
                                                           EVDirectionReconciliationVerification?  Charge           = null,
                                                           EVDirectionReconciliationVerification?  Discharge        = null,
                                                           String?                                 AuxiliaryEnergy  = null)
    {

        #region Properties

        /// <summary>
        /// The verdict.
        /// </summary>
        public EVVerificationStatus                    Status             { get; } = Status;

        /// <summary>
        /// The balance of the charge direction.
        /// </summary>
        public EVDirectionReconciliationVerification?  Charge             { get; } = Charge;

        /// <summary>
        /// The balance of the discharge direction.
        /// </summary>
        public EVDirectionReconciliationVerification?  Discharge          { get; } = Discharge;

        /// <summary>
        /// The total EV auxiliary energy, e.g. "0.4 kWh".
        /// </summary>
        public String?                                 AuxiliaryEnergy    { get; } = AuxiliaryEnergy;

        /// <summary>
        /// What was found about the balance as a whole (always empty upstream).
        /// </summary>
        public IReadOnlyList<EVFinding>                Findings           { get; } = [];

        #endregion

        #region ToJSON()

        /// <summary>
        /// The JSON representation upstream uses.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(new JProperty("status", Status.AsText()));

            if (Charge          is not null) json.Add("charge",          Charge.   ToJSON());
            if (Discharge       is not null) json.Add("discharge",       Discharge.ToJSON());
            if (AuxiliaryEnergy is not null) json.Add("auxiliaryEnergy", AuxiliaryEnergy);

            json.Add("findings", new JArray(Findings.Select(finding => finding.ToJSON())));

            return json;

        }

        #endregion

    }

}
