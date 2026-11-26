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

using org.GraphDefined.Vanaheimr.Illias;

#endregion

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// An Electric Vehicle Supply Equipment: the part of a charging station that
    /// can charge one vehicle at a time, and the unit an EV driver's bill refers to.
    /// </summary>
    /// <param name="Id">The identification of the EVSE.</param>
    /// <param name="Context">An optional JSON-LD context.</param>
    /// <param name="Description">An optional multi-language description.</param>
    /// <param name="ChargingPoolId">An optional identification of the charging pool.</param>
    /// <param name="ChargingStationId">An optional identification of the charging station.</param>
    /// <param name="EnergyMeters">The energy meters of this EVSE.</param>
    /// <param name="Connectors">The connectors of this EVSE.</param>
    /// <param name="ChargingTariffs">Optional charging tariffs.</param>
    /// <param name="PublicKeys">Optional public keys of the EVSE.</param>
    public class EVSE(String                        Id,
                      IEnumerable<String>?          Context            = null,
                      I18NString?                   Description        = null,
                      String?                       ChargingPoolId     = null,
                      String?                       ChargingStationId  = null,
                      IEnumerable<EnergyMeter>?     EnergyMeters       = null,
                      IEnumerable<Connector>?       Connectors         = null,
                      IEnumerable<ChargingTariff>?  ChargingTariffs    = null,
                      IEnumerable<PublicKey>?       PublicKeys         = null)
    {

        #region Properties

        /// <summary>
        /// The identification of the EVSE.
        /// </summary>
        public String                          Id                   { get; }               = Id;

        /// <summary>
        /// An optional JSON-LD context.
        /// </summary>
        public IReadOnlyList<String>           JSONLDContext        { get; }               = Context?.        ToArray() ?? [];

        /// <summary>
        /// An optional multi-language description.
        /// </summary>
        public I18NString?                     Description          { get; }               = Description;

        /// <summary>
        /// The energy meters of this EVSE.
        /// </summary>
        public IReadOnlyList<EnergyMeter>      EnergyMeters         { get; }               = EnergyMeters?.   ToArray() ?? [];

        /// <summary>
        /// The connectors of this EVSE.
        /// </summary>
        public IReadOnlyList<Connector>        Connectors           { get; }               = Connectors?.     ToArray() ?? [];

        /// <summary>
        /// Optional charging tariffs.
        /// </summary>
        public IReadOnlyList<ChargingTariff>   ChargingTariffs      { get; }               = ChargingTariffs?.ToArray() ?? [];

        /// <summary>
        /// Optional public keys of the EVSE.
        /// </summary>
        public IReadOnlyList<PublicKey>        PublicKeys           { get; }               = PublicKeys?.     ToArray() ?? [];

        /// <summary>
        /// An optional identification of the charging pool.
        /// </summary>
        public String?                         ChargingPoolId       { get; internal set; } = ChargingPoolId;

        /// <summary>
        /// An optional identification of the charging station.
        /// </summary>
        public String?                         ChargingStationId    { get; internal set; } = ChargingStationId;

        /// <summary>
        /// The charging station this EVSE belongs to.
        /// Resolved while a charge transparency record is being assembled, and
        /// never serialized — see <see cref="ToJSON"/>.
        /// </summary>
        public ChargingStation?                ChargingStation      { get; internal set; }

        #endregion


        #region (static) TryParse(JSON, out EVSE)

        /// <summary>
        /// Try to parse the given JSON as an EVSE.
        /// </summary>
        /// <param name="JSON">A JSON representation of an EVSE.</param>
        /// <param name="EVSE">The parsed EVSE.</param>
        public static Boolean TryParse(JObject JSON, out EVSE? EVSE)
        {

            EVSE = null;

            var id = JSON["@id"]?.Value<String>();

            if (String.IsNullOrWhiteSpace(id))
                return false;

            var energyMeters = new List<EnergyMeter>();
            var connectors   = new List<Connector>();

            if (JSON["energyMeters"] is JArray energyMeterArray)
                foreach (var energyMeterJSON in energyMeterArray.OfType<JObject>())
                    if (EnergyMeter.TryParse(energyMeterJSON, out var energyMeter))
                        energyMeters.Add(energyMeter!);

            if (JSON["connectors"]   is JArray connectorArray)
                foreach (var connectorJSON in connectorArray.OfType<JObject>())
                    if (Connector.  TryParse(connectorJSON,   out var connector))
                        connectors.  Add(connector!);

            EVSE = new EVSE(
                       id,
                       PublicKey.ParseContext(JSON["@context"]),
                       JSON["description"] is JObject descriptionJSON
                           ? I18NString.Parse(descriptionJSON)
                           : null,
                       JSON["chargingPoolId"]?.   Value<String>(),
                       JSON["chargingStationId"]?.Value<String>(),
                       energyMeters,
                       connectors,
                       EntityLists.ParseChargingTariffs(JSON["chargingTariffs"]),
                       PublicKeyList.Parse(JSON["publicKeys"])
                   );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this EVSE.
        ///
        /// Note: The resolved <see cref="ChargingStation"/> reference is
        /// deliberately not serialized, only its identification: the station
        /// contains this EVSE, so writing the reference out would not terminate.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(
                           new JProperty("@id", Id)
                       );

            if (JSONLDContext.Count == 1)
                json.Add(new JProperty("@context",           JSONLDContext[0]));

            else if (JSONLDContext.Count > 1)
                json.Add(new JProperty("@context",           new JArray(JSONLDContext)));

            if (Description.IsNotNullOrEmpty())
                json.Add(new JProperty("description",        Description.ToJSON()));

            if (ChargingPoolId    is not null)
                json.Add(new JProperty("chargingPoolId",     ChargingPoolId));

            if (ChargingStationId is not null)
                json.Add(new JProperty("chargingStationId",  ChargingStationId));

            if (EnergyMeters.   Count > 0)
                json.Add(new JProperty("energyMeters",       new JArray(EnergyMeters.   Select(meter     => meter.    ToJSON()))));

            if (Connectors.     Count > 0)
                json.Add(new JProperty("connectors",         new JArray(Connectors.     Select(connector => connector.ToJSON()))));

            if (ChargingTariffs.Count > 0)
                json.Add(new JProperty("chargingTariffs",    new JArray(ChargingTariffs.Select(tariff    => tariff.   ToJSON()))));

            if (PublicKeys.     Count > 0)
                json.Add(new JProperty("publicKeys",         new JArray(PublicKeys.     Select(publicKey => publicKey.ToJSON()))));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this EVSE.
        /// </summary>
        public override String ToString()

            => Id;

        #endregion


    }

}
