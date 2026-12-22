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
    /// The energy balance of one direction of a charging session: what the
    /// station measured against what the EV measured, minus auxiliary loads
    /// and losses, against the stated uncertainties.
    /// </summary>
    /// <param name="Direction">"charge" or "discharge".</param>
    public sealed class EVDirectionReconciliationVerification(String Direction)
    {

        internal List<BalanceTerm> Contributions { get; } = [];
        internal JObject Provenance { get; set; } = new();

        internal JObject Metrology(BalancePolicy policy)
        {
            var json = (JObject)Provenance.DeepClone();
            var terms = Contributions.Select(t => t.Id == "alignment"
                ? t with { Uncertainty = policy.AlignmentUncertainty } : t).ToArray();
            json["budget"] = MeasurementUncertainty.Json(MeasurementUncertainty.CalculateEnergyBalance(terms,policy));
            return json;
        }

        #region Properties

        /// <summary>
        /// "charge" or "discharge".
        /// </summary>
        public String                Direction            { get; } = Direction;

        /// <summary>
        /// The verdict.
        /// </summary>
        public EVVerificationStatus  Status               { get; internal set; } = EVVerificationStatus.Unsigned;

        /// <summary>
        /// Whether the EV measurement is independent of the charging station.
        /// </summary>
        public Boolean               IndependentOfEVSE    { get; internal set; }

        /// <summary>
        /// Whether the EV energy meter is calibrated.
        /// </summary>
        public Boolean               Calibrated           { get; internal set; }

        /// <summary>
        /// "withinTolerance", "deviation" or "unknown".
        /// </summary>
        public String                Verdict              { get; internal set; } = "unknown";

        /// <summary>
        /// The verdict the record declares.
        /// </summary>
        public JToken?               DeclaredVerdict      { get; internal set; }

        /// <summary>
        /// The residual the record declares.
        /// </summary>
        public JToken?               DeclaredResidual     { get; internal set; }

        /// <summary>
        /// The station energy, e.g. "25 kWh".
        /// </summary>
        public String?               StationEnergy        { get; internal set; }

        /// <summary>
        /// The EV energy, e.g. "24.9 kWh".
        /// </summary>
        public String?               EVEnergy             { get; internal set; }

        /// <summary>
        /// The begin of the common interval both sides observed.
        /// </summary>
        public String?               IntervalBegin        { get; internal set; }

        /// <summary>
        /// The end of the common interval both sides observed.
        /// </summary>
        public String?               IntervalEnd          { get; internal set; }

        /// <summary>
        /// Station energy minus EV energy over the common interval.
        /// </summary>
        public String?               Difference           { get; internal set; }

        /// <summary>
        /// The EV auxiliary energy over the common interval.
        /// </summary>
        public String?               EVAuxiliaryEnergy    { get; internal set; }

        /// <summary>
        /// What is left after auxiliary loads and losses.
        /// </summary>
        public String?               Residual             { get; internal set; }

        /// <summary>
        /// The sum of every stated uncertainty.
        /// </summary>
        public String?               UncertaintyBound     { get; internal set; }

        /// <summary>
        /// The energy balance with the uncertainties of calibration certificates.
        /// </summary>
        public DCCEnergyBalance?     DCCBalance           { get; internal set; }

        /// <summary>
        /// What was found.
        /// </summary>
        public List<EVFinding>       Findings             { get; } = [];

        #endregion

        #region ToJSON()

        /// <summary>
        /// The JSON representation upstream uses.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(
                           new JProperty("direction",          Direction),
                           new JProperty("status",             Status.AsText()),
                           new JProperty("independentOfEVSE",  IndependentOfEVSE),
                           new JProperty("calibrated",         Calibrated),
                           new JProperty("verdict",            Verdict),
                           new JProperty("findings",           new JArray(Findings.Select(finding => finding.ToJSON())))
                       );

            EVJSON.AddDefined(json, "declaredVerdict",   DeclaredVerdict);
            EVJSON.AddDefined(json, "declaredResidual",  DeclaredResidual);

            if (StationEnergy is not null) json.Add("stationEnergy", StationEnergy);
            if (EVEnergy      is not null) json.Add("evEnergy",      EVEnergy);

            if (IntervalBegin is not null && IntervalEnd is not null)
                json.Add("interval", new JObject(
                                         new JProperty("begin", IntervalBegin),
                                         new JProperty("end",   IntervalEnd)
                                     ));

            if (Difference        is not null) json.Add("difference",        Difference);
            if (EVAuxiliaryEnergy is not null) json.Add("evAuxiliaryEnergy", EVAuxiliaryEnergy);
            if (Residual          is not null) json.Add("residual",          Residual);
            if (UncertaintyBound  is not null) json.Add("uncertaintyBound",  UncertaintyBound);
            if (DCCBalance        is not null) json.Add("dccBalance",        DCCBalance.ToJSON());

            return json;

        }

        #endregion

    }

}
