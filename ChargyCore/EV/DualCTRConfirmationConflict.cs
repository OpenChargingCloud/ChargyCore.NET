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
    /// A confirmation the station and the vehicle charge transparency record
    /// disagree about, or that one of them carries more than once.
    /// </summary>
    /// <param name="ConfirmationId">The "@id" of the confirmation, as written.</param>
    /// <param name="Station">Every copy the station record carries.</param>
    /// <param name="Vehicle">Every copy the vehicle record carries.</param>
    public sealed class DualCTRConfirmationConflict(JToken?               ConfirmationId,
                                                    IEnumerable<JObject>  Station,
                                                    IEnumerable<JObject>  Vehicle)
    {

        #region Properties

        /// <summary>
        /// The "@id" of the confirmation, as written.
        /// </summary>
        public JToken?                 ConfirmationId    { get; } = ConfirmationId;

        /// <summary>
        /// Every copy the station record carries.
        /// </summary>
        public IReadOnlyList<JObject>  Station           { get; } = [ .. Station.Select(confirmation => (JObject) confirmation.DeepClone()) ];

        /// <summary>
        /// Every copy the vehicle record carries.
        /// </summary>
        public IReadOnlyList<JObject>  Vehicle           { get; } = [ .. Vehicle.Select(confirmation => (JObject) confirmation.DeepClone()) ];

        #endregion

        #region ToJSON()

        /// <summary>
        /// The JSON representation upstream uses.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            EVJSON.AddDefined(json, "confirmationId", ConfirmationId);
            json.Add("station", new JArray(Station.Select(confirmation => confirmation.DeepClone())));
            json.Add("vehicle", new JArray(Vehicle.Select(confirmation => confirmation.DeepClone())));

            return json;

        }

        #endregion

    }

}
