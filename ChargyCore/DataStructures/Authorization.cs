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

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// How a charging session was authorized: who started it, and through which
    /// e-mobility provider.
    /// </summary>
    /// <param name="Id">The identification of the authorization, e.g. an RFID token.</param>
    /// <param name="Context">An optional JSON-LD context.</param>
    /// <param name="Type">An optional authorization type, e.g. "RFID".</param>
    /// <param name="Timestamp">An optional timestamp of the authorization.</param>
    /// <param name="ChargingStationOperator">An optional charging station operator.</param>
    /// <param name="RoamingNetwork">An optional roaming network.</param>
    /// <param name="EMobilityProvider">An optional e-mobility provider.</param>
    /// <param name="IdentificationStatus">Whether the meter considered the driver's identification to be present and complete.</param>
    /// <param name="IdentificationLevel">How the identification was assured, e.g. verified by a trusted party.</param>
    /// <param name="IdentificationFlags">
    /// How the driver identified themselves, e.g. "RFID_PLAIN" or "OCPP_AUTH".
    ///
    /// Empty rather than absent when the meter reported none, because that is what
    /// the OCMF specification asks for — "no flags" is a statement, "no field" is
    /// a meter that did not answer, and both arrive here as an empty list only
    /// because the specification says so.
    /// </param>
    /// <param name="IdentificationStatusText">
    /// The meter's own word for the identification state, where it wrote one
    /// instead of a yes or a no — OCMF 0.1 wrote "VERIFIED" where 1.x writes a
    /// boolean.
    /// </param>
    public class Authorization(String                Id,
                               IEnumerable<String>?  Context                  = null,
                               String?               Type                     = null,
                               String?               Timestamp                = null,
                               String?               ChargingStationOperator  = null,
                               String?               RoamingNetwork           = null,
                               String?               EMobilityProvider        = null,
                               Boolean?              IdentificationStatus     = null,
                               String?               IdentificationLevel      = null,
                               IEnumerable<String>?  IdentificationFlags      = null,
                               String?               IdentificationStatusText = null)
    {

        #region Properties

        /// <summary>
        /// The identification of the authorization, e.g. an RFID token.
        /// </summary>
        public String                 Id                         { get; } = Id;

        /// <summary>
        /// An optional JSON-LD context.
        /// </summary>
        public IReadOnlyList<String>  JSONLDContext              { get; } = Context?.ToArray() ?? [];

        /// <summary>
        /// An optional authorization type, e.g. "RFID".
        /// </summary>
        public String?                Type                       { get; } = Type;

        /// <summary>
        /// An optional timestamp of the authorization.
        /// </summary>
        public String?                Timestamp                  { get; } = Timestamp;

        /// <summary>
        /// An optional charging station operator.
        /// </summary>
        public String?                ChargingStationOperator    { get; } = ChargingStationOperator;

        /// <summary>
        /// An optional roaming network.
        /// </summary>
        public String?                RoamingNetwork             { get; } = RoamingNetwork;

        /// <summary>
        /// An optional e-mobility provider.
        /// </summary>
        public String?                EMobilityProvider          { get; } = EMobilityProvider;

        /// <summary>
        /// Whether the meter considered the driver's identification to be present and complete.
        /// </summary>
        public Boolean?               IdentificationStatus       { get; } = IdentificationStatus;

        /// <summary>
        /// The meter's own word for that state, where it wrote one instead of a
        /// yes or a no.
        ///
        /// OCMF 1.x settled on a boolean, but the 0.1 reference data of the SAFE
        /// transparency software wrote "VERIFIED". Reducing that to true would
        /// claim the meter said something simpler than it did, and dropping it
        /// would lose the only thing it said at all.
        /// </summary>
        public String?                IdentificationStatusText   { get; } = IdentificationStatusText;

        /// <summary>
        /// How the identification was assured.
        /// </summary>
        public String?                IdentificationLevel        { get; } = IdentificationLevel;

        /// <summary>
        /// How the driver identified themselves.
        /// </summary>
        public IReadOnlyList<String>  IdentificationFlags        { get; } = IdentificationFlags?.ToArray() ?? [];

        #endregion


        #region (static) TryParse(JSON, out Authorization)

        /// <summary>
        /// Try to parse the given JSON as an authorization.
        /// </summary>
        /// <param name="JSON">A JSON representation of an authorization.</param>
        /// <param name="Authorization">The parsed authorization.</param>
        public static Boolean TryParse(JObject JSON, out Authorization? Authorization)
        {

            Authorization = null;

            var id = JSON["@id"]?.Value<String>();

            if (String.IsNullOrWhiteSpace(id))
                return false;

            Authorization = new Authorization(
                                id,
                                PublicKey.ParseContext(JSON["@context"]),
                                JSON["type"]?.                   Value<String>(),
                                JSON["timestamp"]?.              Value<String>(),
                                JSON["chargingStationOperator"]?.Value<String>(),
                                JSON["roamingNetwork"]?.         Value<String>(),
                                JSON["eMobilityProvider"]?.      Value<String>(),
                                JSON["identificationStatus"]?.Type == JTokenType.Boolean
                                    ? JSON["identificationStatus"]!.Value<Boolean>()
                                    : null,
                                JSON["identificationLevel"]?.    Value<String>(),
                                JSON["identificationFlags"] is JArray flags
                                    ? flags.Select(flag => flag.Value<String>()).
                                            Where (flag => flag is not null).
                                            Cast<String>()
                                    : null,
                                JSON["identificationStatusText"]?.Value<String>()
                            );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this authorization.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(
                           new JProperty("@id", Id)
                       );

            if (JSONLDContext.Count == 1)
                json.Add(new JProperty("@context",                JSONLDContext[0]));

            else if (JSONLDContext.Count > 1)
                json.Add(new JProperty("@context",                new JArray(JSONLDContext)));

            if (Type                    is not null)
                json.Add(new JProperty("type",                    Type));

            if (Timestamp               is not null)
                json.Add(new JProperty("timestamp",               Timestamp));

            if (ChargingStationOperator is not null)
                json.Add(new JProperty("chargingStationOperator", ChargingStationOperator));

            if (RoamingNetwork          is not null)
                json.Add(new JProperty("roamingNetwork",          RoamingNetwork));

            if (EMobilityProvider       is not null)
                json.Add(new JProperty("eMobilityProvider",       EMobilityProvider));

            if (IdentificationStatus.HasValue)
                json.Add(new JProperty("identificationStatus",    IdentificationStatus.Value));

            if (IdentificationStatusText is not null)
                json.Add(new JProperty("identificationStatusText", IdentificationStatusText));

            if (IdentificationLevel     is not null)
                json.Add(new JProperty("identificationLevel",     IdentificationLevel));

            if (IdentificationFlags.Count > 0)
                json.Add(new JProperty("identificationFlags",     new JArray(IdentificationFlags)));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this authorization.
        /// </summary>
        public override String ToString()

            => Id;

        #endregion


    }

}
