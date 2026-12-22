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

using cloud.charging.open.chargy.EV;

#endregion

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// The plausibility rules Chargy applies to a charge transparency record on
    /// top of verifying its cryptographic signatures.
    ///
    /// A violation never invalidates a record — the signatures are what decide
    /// that. It only raises a warning, because "technically valid but implausible"
    /// is exactly the case an EV driver needs to be told about.
    /// </summary>
    /// <param name="TotalEnergy">An optional plausibility rule for the total energy of a charging session.</param>
    /// <param name="EnergyBalance">An optional policy for deciding energy balances with calibration certificates.</param>
    public class ValidationRules(EnergyValidationRule? TotalEnergy = null, BalancePolicy? EnergyBalance = null)
    {

        #region Properties

        /// <summary>
        /// An optional plausibility rule for the total energy of a charging session.
        /// </summary>
        public EnergyValidationRule?  TotalEnergy    { get; } = TotalEnergy;

        /// <summary>
        /// An optional policy for deciding the energy balance between station and
        /// electric vehicle with the uncertainties of calibration certificates.
        /// </summary>
        public BalancePolicy?         EnergyBalance  { get; } = EnergyBalance;

        #endregion


        #region (static) Parse    (JSON)

        /// <summary>
        /// Parse the given JSON as validation rules, e.g. the contents of
        /// "validationRules.json". Unparsable rules are ignored rather than
        /// rejected, so that an unknown future rule does not stop a verification.
        /// </summary>
        /// <param name="JSON">A JSON representation of validation rules.</param>
        public static ValidationRules Parse(JObject JSON)
        {

            EnergyValidationRule? totalEnergy = null;

            if (JSON["chargingSession"]?["totalEnergy"] is JObject totalEnergyJSON)
                EnergyValidationRule.TryParse(totalEnergyJSON, out totalEnergy);

            // An unreadable balance policy is an error: ignoring it would silently
            // leave out a decision the caller asked for.
            return new ValidationRules(totalEnergy, (JSON["chargingSession"]?["energyBalance"] as JObject)?.ToObject<BalancePolicy>());

        }

        #endregion

        #region (static) Default

        /// <summary>
        /// The validation rules embedded into this assembly.
        /// </summary>
        public static ValidationRules Default

            => Parse(ChargyResources.GetDefaultValidationRulesJSON());

        #endregion

        #region (static) None

        /// <summary>
        /// No validation rules at all.
        /// </summary>
        public static ValidationRules None

            => new ();

        #endregion


        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of these validation rules.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            var chargingSession = new JObject();

            if (TotalEnergy   is not null)
                chargingSession.Add("totalEnergy",   TotalEnergy.ToJSON());

            if (EnergyBalance is not null)
                chargingSession.Add("energyBalance", EnergyBalance.ToArchiveJSON());

            if (chargingSession.HasValues)
                json.Add("chargingSession", chargingSession);

            return json;

        }

        #endregion


    }

}
