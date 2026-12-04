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
    /// The verification of a clock comparison series between the EV clock and
    /// a peer clock (station controller or energy meter).
    /// </summary>
    /// <param name="SeriesId">The "@id" of the series.</param>
    /// <param name="PeerRole">"stationController" or "energyMeter".</param>
    /// <param name="PeerClockId">The id of the peer clock.</param>
    /// <param name="EVClockId">The id of the EV clock.</param>
    /// <param name="Status">The verdict.</param>
    /// <param name="SampleCount">How many samples the series has.</param>
    /// <param name="ClockStepsDetected">The clock steps found.</param>
    /// <param name="ValueResults">The verification of every sample.</param>
    /// <param name="Findings">What was found about the series as a whole.</param>
    /// <param name="InitialOffset">The first valid offset.</param>
    /// <param name="FinalOffset">The last valid offset.</param>
    /// <param name="ObservedDrift">How far the offset drifted over the series.</param>
    /// <param name="DriftRate">The drift rate, e.g. "1.25 ppm".</param>
    /// <param name="ChainValid">Whether the hash chain holds, when the series asks for one.</param>
    public sealed class ClockComparisonSeriesVerificationResult(JToken?                                              SeriesId,
                                                                JToken?                                              PeerRole,
                                                                JToken?                                              PeerClockId,
                                                                JToken?                                              EVClockId,
                                                                EVVerificationStatus                                 Status,
                                                                Int32                                                SampleCount,
                                                                IEnumerable<ClockStepDetection>                      ClockStepsDetected,
                                                                IEnumerable<ClockComparisonValueVerificationResult>  ValueResults,
                                                                IEnumerable<EVFinding>                               Findings,
                                                                String?                                              InitialOffset   = null,
                                                                String?                                              FinalOffset     = null,
                                                                String?                                              ObservedDrift   = null,
                                                                String?                                              DriftRate       = null,
                                                                Boolean?                                             ChainValid      = null)
    {

        #region Properties

        /// <summary>
        /// The "@id" of the series, as it was written.
        /// </summary>
        public JToken?                                               SeriesId              { get; } = SeriesId;

        /// <summary>
        /// "stationController" or "energyMeter", as it was written.
        /// </summary>
        public JToken?                                               PeerRole              { get; } = PeerRole;

        /// <summary>
        /// The id of the peer clock, as it was written.
        /// </summary>
        public JToken?                                               PeerClockId           { get; } = PeerClockId;

        /// <summary>
        /// The id of the EV clock, as it was written.
        /// </summary>
        public JToken?                                               EVClockId             { get; } = EVClockId;

        /// <summary>
        /// The verdict.
        /// </summary>
        public EVVerificationStatus                                  Status                { get; } = Status;

        /// <summary>
        /// How many samples the series has.
        /// </summary>
        public Int32                                                 SampleCount           { get; } = SampleCount;

        /// <summary>
        /// The first valid offset.
        /// </summary>
        public String?                                               InitialOffset         { get; } = InitialOffset;

        /// <summary>
        /// The last valid offset.
        /// </summary>
        public String?                                               FinalOffset           { get; } = FinalOffset;

        /// <summary>
        /// How far the offset drifted over the series.
        /// </summary>
        public String?                                               ObservedDrift         { get; } = ObservedDrift;

        /// <summary>
        /// The drift rate, e.g. "1.25 ppm".
        /// </summary>
        public String?                                               DriftRate             { get; } = DriftRate;

        /// <summary>
        /// The clock steps found.
        /// </summary>
        public IReadOnlyList<ClockStepDetection>                     ClockStepsDetected    { get; } = [ .. ClockStepsDetected ];

        /// <summary>
        /// Whether the hash chain holds, when the series asks for one.
        /// </summary>
        public Boolean?                                              ChainValid            { get; } = ChainValid;

        /// <summary>
        /// The verification of every sample.
        /// </summary>
        public IReadOnlyList<ClockComparisonValueVerificationResult> ValueResults          { get; } = [ .. ValueResults ];

        /// <summary>
        /// What was found about the series as a whole.
        /// </summary>
        public IReadOnlyList<EVFinding>                              Findings              { get; } = [ .. Findings ];

        #endregion

        #region ToJSON()

        /// <summary>
        /// The JSON representation upstream uses.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            EVJSON.AddDefined(json, "seriesId",     SeriesId);
            EVJSON.AddDefined(json, "peerRole",     PeerRole);
            EVJSON.AddDefined(json, "peerClockId",  PeerClockId);
            EVJSON.AddDefined(json, "evClockId",    EVClockId);

            json.Add("status",       Status.AsText());
            json.Add("sampleCount",  SampleCount);

            if (InitialOffset is not null) json.Add("initialOffset", InitialOffset);
            if (FinalOffset   is not null) json.Add("finalOffset",   FinalOffset);
            if (ObservedDrift is not null) json.Add("observedDrift", ObservedDrift);
            if (DriftRate     is not null) json.Add("driftRate",     DriftRate);

            json.Add("clockStepsDetected", new JArray(ClockStepsDetected.Select(step => step.ToJSON())));

            if (ChainValid.HasValue)
                json.Add("chainValid", ChainValid.Value);

            json.Add("valueResults", new JArray(ValueResults.Select(result  => result. ToJSON())));
            json.Add("findings",     new JArray(Findings.    Select(finding => finding.ToJSON())));

            return json;

        }

        #endregion

    }

}
