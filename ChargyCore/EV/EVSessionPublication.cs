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
    /// Publishing the CTR-EV verification of a charging session inline,
    /// the way upstream publishes it on the session JSON.
    /// </summary>
    public static class EVSessionPublication
    {

        #region Publish(Session, Result)

        /// <summary>
        /// Place the verification of every clock comparison series on that
        /// series ("verificationResult"), the verification of every EV
        /// measurement series on that series ("evVerificationResult"), and the
        /// verification of the session on the session ("evVerificationResult").
        /// </summary>
        /// <param name="Session">The charging session, as JSON; it is modified.</param>
        /// <param name="Result">The CTR-EV verification of that session.</param>
        public static void Publish(JObject                      Session,
                                   EVSessionVerificationResult  Result)
        {

            var clockSeries = EVJSON.Objects(Session["clockComparisons"]).ToArray();

            for (var index = 0; index < clockSeries.Length && index < Result.ClockComparisonResults.Count; index++)
                clockSeries[index]["verificationResult"] = Result.ClockComparisonResults[index].ToJSON();

            var evSeries    = EVJSON.Objects(Session["evMeasurements"]).ToArray();

            for (var index = 0; index < evSeries.Length && index < Result.EVMeasurementResults.Count; index++)
                evSeries[index]["evVerificationResult"] = Result.EVMeasurementResults[index].ToJSON();

            Session["evVerificationResult"] = Result.ToJSON();

        }

        #endregion

        #region PublishProcessed(Session, Result)

        /// <summary>
        /// Publish the CTR-EV verification of a processed charging session:
        /// the fresh results inline, no "evVerificationResult" without one, and
        /// none of the stored results this verifier publishes no fresh result
        /// for (EV measurement series and value results, clock comparison
        /// sample results, EV confirmation results).
        /// </summary>
        /// <param name="Session">The charging session, as JSON; it is modified.</param>
        /// <param name="Result">The CTR-EV verification of that session; null without CTR-EV evidence.</param>
        public static void PublishProcessed(JObject                       Session,
                                            EVSessionVerificationResult?  Result)
        {

            if (Result is not null)
                Publish(Session, Result);

            else
                Session.Remove("evVerificationResult");

            foreach (var series in EVJSON.Objects(Session["evMeasurements"]))
            {
                series.Remove("verificationResult");
                foreach (var value in EVJSON.Objects(series["values"]))
                    value.Remove("result");
            }

            foreach (var series in EVJSON.Objects(Session["clockComparisons"]))
                foreach (var sample in EVJSON.Objects(series["values"]))
                    sample.Remove("result");

            foreach (var confirmation in EVJSON.Objects(Session["evConfirmations"]))
                confirmation.Remove("verificationResult");

        }

        #endregion

    }

}
