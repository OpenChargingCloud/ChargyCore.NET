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
    /// The verification of one EV measurement series.
    /// </summary>
    /// <param name="EnergyMeterId">The EV energy meter, as written.</param>
    /// <param name="Name">The name of the series, as written, e.g. "EV_ENERGY_CHARGED".</param>
    /// <param name="MeasuringPoint">Where the EV measures, as written, e.g. "inlet" or "bms".</param>
    /// <param name="Direction">The energy direction, as written, e.g. "charge".</param>
    /// <param name="IndependentOfEVSE">The independence claim, as written.</param>
    /// <param name="MeterResolved">Whether the EV energy meter was found uniquely.</param>
    /// <param name="Status">The verdict.</param>
    /// <param name="SampleCount">How many values the series has.</param>
    /// <param name="ValueResults">The verification of every value.</param>
    /// <param name="Findings">What was found about the series as a whole.</param>
    /// <param name="Calibrated">The calibration claim of the resolved meter.</param>
    /// <param name="Delta">The difference between the last and the first reading, e.g. "24.9 kWh".</param>
    /// <param name="DeltaJoules">That difference in exact joules, for energy series.</param>
    /// <param name="ChainValid">Whether the hash chain holds, when the series asks for one.</param>
    /// <param name="MonotonicValid">Whether a cumulative counter is non-negative and never decreased.</param>
    public sealed class EVMeasurementSeriesVerificationResult(JToken?                                            EnergyMeterId,
                                                              JToken?                                            Name,
                                                              JToken?                                            MeasuringPoint,
                                                              JToken?                                            Direction,
                                                              JToken?                                            IndependentOfEVSE,
                                                              Boolean                                            MeterResolved,
                                                              EVVerificationStatus                               Status,
                                                              Int32                                              SampleCount,
                                                              IEnumerable<EVMeasurementValueVerificationResult>  ValueResults,
                                                              IEnumerable<EVFinding>                             Findings,
                                                              JToken?                                            Calibrated       = null,
                                                              String?                                            Delta            = null,
                                                              String?                                            DeltaJoules      = null,
                                                              Boolean?                                           ChainValid       = null,
                                                              Boolean?                                           MonotonicValid   = null)
    {

        internal String? DccHash { get; init; }
        internal String? DccUrl  { get; init; }

        #region Properties

        /// <summary>
        /// The EV energy meter, as written.
        /// </summary>
        public JToken?                                             EnergyMeterId        { get; } = EnergyMeterId;

        /// <summary>
        /// The name of the series, as written, e.g. "EV_ENERGY_CHARGED".
        /// </summary>
        public JToken?                                             Name                 { get; } = Name;

        /// <summary>
        /// Where the EV measures, as written, e.g. "inlet" or "bms".
        /// </summary>
        public JToken?                                             MeasuringPoint       { get; } = MeasuringPoint;

        /// <summary>
        /// The energy direction, as written, e.g. "charge".
        /// </summary>
        public JToken?                                             Direction            { get; } = Direction;

        /// <summary>
        /// The independence claim, as written.
        /// </summary>
        public JToken?                                             IndependentOfEVSE    { get; } = IndependentOfEVSE;

        /// <summary>
        /// Whether the EV energy meter was found uniquely.
        /// </summary>
        public Boolean                                             MeterResolved        { get; } = MeterResolved;

        /// <summary>
        /// The calibration claim of the resolved meter.
        /// </summary>
        public JToken?                                             Calibrated           { get; } = Calibrated;

        /// <summary>
        /// The verdict.
        /// </summary>
        public EVVerificationStatus                                Status               { get; } = Status;

        /// <summary>
        /// How many values the series has.
        /// </summary>
        public Int32                                               SampleCount          { get; } = SampleCount;

        /// <summary>
        /// That difference in exact joules, for energy series.
        /// </summary>
        public String?                                             DeltaJoules          { get; } = DeltaJoules;

        /// <summary>
        /// The difference between the last and the first reading, e.g. "24.9 kWh".
        /// </summary>
        public String?                                             Delta                { get; } = Delta;

        /// <summary>
        /// Whether the hash chain holds, when the series asks for one.
        /// </summary>
        public Boolean?                                            ChainValid           { get; } = ChainValid;

        /// <summary>
        /// Whether a cumulative counter is non-negative and never decreased.
        /// </summary>
        public Boolean?                                            MonotonicValid       { get; } = MonotonicValid;

        /// <summary>
        /// The verification of every value.
        /// </summary>
        public IReadOnlyList<EVMeasurementValueVerificationResult> ValueResults         { get; } = [ .. ValueResults ];

        /// <summary>
        /// What was found about the series as a whole.
        /// </summary>
        public IReadOnlyList<EVFinding>                            Findings             { get; } = [ .. Findings ];

        #endregion

        #region ToJSON()

        /// <summary>
        /// The JSON representation upstream uses.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            EVJSON.AddDefined(json, "energyMeterId",      EnergyMeterId);
            EVJSON.AddDefined(json, "name",               Name);
            EVJSON.AddDefined(json, "measuringPoint",     MeasuringPoint);
            EVJSON.AddDefined(json, "direction",          Direction);
            EVJSON.AddDefined(json, "independentOfEVSE",  IndependentOfEVSE);

            json.Add("meterResolved", MeterResolved);

            EVJSON.AddDefined(json, "calibrated",         Calibrated);

            json.Add("status",       Status.AsText());
            json.Add("sampleCount",  SampleCount);

            if (DeltaJoules is not null)    json.Add("deltaJoules",    DeltaJoules);
            if (Delta       is not null)    json.Add("delta",          Delta);
            if (ChainValid.HasValue)        json.Add("chainValid",     ChainValid.Value);
            if (MonotonicValid.HasValue)    json.Add("monotonicValid", MonotonicValid.Value);

            json.Add("valueResults", new JArray(ValueResults.Select(result  => result. ToJSON())));
            json.Add("findings",     new JArray(Findings.    Select(finding => finding.ToJSON())));

            return json;

        }

        #endregion

    }

}
