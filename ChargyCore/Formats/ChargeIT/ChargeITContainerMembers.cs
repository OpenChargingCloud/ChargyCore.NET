/*
 * Copyright (c) 2018-2027 GraphDefined GmbH <achim.friedland@graphdefined.com>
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

namespace cloud.charging.open.chargy.Formats.ChargeIT
{

    /// <summary>
    /// The optional members of the newer chargeIT container and of the "ocpi-2.1"
    /// container. Both describe the charging station, the meter, the connector and
    /// the costs in the same way, so a wrong type is reported in the same way too.
    /// </summary>
    internal static class ChargeITContainerMembers
    {

        #region CheckChargingStation (JSON, Fail)

        /// <summary>
        /// Check the members of "chargingStationInfo".
        /// </summary>
        /// <param name="JSON">The description of the charging station.</param>
        /// <param name="Fail">Called with the i18n key of every member that has a wrong type.</param>
        internal static void CheckChargingStation(JObject         JSON,
                                                  Action<String>  Fail)
        {

            foreach (var (member, name) in new[] {
                         ("manufacturer",              "manufacturer"),
                         ("type",                      "type"),
                         ("serialNumber",              "serial number"),
                         ("controllerSoftwareVersion", "controller software version"),
                         ("compliance",                "compliance"),
                         ("complianceURL",             "compliance URL"),
                         ("conformity",                "conformity"),
                         ("conformityURL",             "conformity URL"),
                         // An identification such as DE-MTP-20-B-012-M is text, not a URL.
                         ("conformityCertificateId",   "conformity certificate identification"),
                         ("calibration",               "calibration"),
                         ("calibrationURL",            "calibration URL"),
                         ("calibrationCertificateId",  "calibration certificate identification")
                     })
            {
                if (!(member.EndsWith("URL", StringComparison.Ordinal)
                          ? IsOptionalURL   (JSON[member])
                          : IsOptionalString(JSON[member])))
                {
                    Fail($"Invalid charging station {name}!");
                }
            }

        }

        #endregion

        #region CheckEnergyMeter (JSON, Fail)

        /// <summary>
        /// Check the members of "meterInfo".
        /// </summary>
        /// <param name="JSON">The description of the energy meter, if there is one.</param>
        /// <param name="Fail">Called with the i18n key of every member that has a wrong type.</param>
        internal static void CheckEnergyMeter(JObject?        JSON,
                                              Action<String>  Fail)
        {

            foreach (var (member, name) in new[] {
                         ("meterId",           "identification"),
                         ("manufacturer",      "manufacturer"),
                         ("manufacturerURL",   "manufacturer URL"),
                         ("model",             "model"),
                         ("modelURL",          "model URL"),
                         ("firmwareVersion",   "firmware version"),
                         ("hardwareVersion",   "hardware version"),
                         ("publicKey",         "public key"),
                         ("publicKeyFormat",   "public key format"),
                         ("publicKeyEncoding", "public key encoding"),
                         ("signatureFormat",   "signature format"),
                         ("signatureEncoding", "signature encoding")
                     })
            {
                if (!IsOptionalString(JSON?[member]))
                    Fail($"Invalid energy meter {name}!");
            }

        }

        #endregion

        #region CheckConnector (JSON, Fail)

        /// <summary>
        /// Check the members of "connectorInfo".
        /// </summary>
        /// <param name="JSON">The description of the connector, if there is one.</param>
        /// <param name="Fail">Called with the i18n key of every member that has a wrong type.</param>
        internal static void CheckConnector(JObject?        JSON,
                                            Action<String>  Fail)
        {

            foreach (var member in new[] { "type", "losses" })
                if (!IsOptionalString(JSON?[member]))
                    Fail($"Invalid connector {member}!");

        }

        #endregion

        #region CheckCosts (JSON, Fail)

        /// <summary>
        /// Check what a charging session cost.
        /// </summary>
        /// <param name="JSON">The costs, if there are any.</param>
        /// <param name="Fail">Called with the i18n key of every member that is missing or has a wrong type.</param>
        internal static void CheckCosts(JObject?        JSON,
                                        Action<String>  Fail)
        {

            if (JSON is null)
                return;

            if (!IsNumber(JSON["total"]))
                Fail("Missing or invalid total costs within the charging costs!");

            if (!IsString(JSON["currency"]))
                Fail("Missing or invalid currency within the charging costs!");

            foreach (var component in new[] { "reservation", "energy", "time", "idle" })
                if (JSON[component] is JObject item)
                {
                    if (!IsNumber(item["cost"]))  Fail($"Missing or invalid {component} cost within the charging costs!");
                    if (!IsString(item["unit"]))  Fail($"Missing or invalid {component} unit within the charging costs!");
                }

            if (JSON["flat"] is JObject flat && !IsNumber(flat["cost"]))
                Fail("Missing or invalid flat cost within the charging costs!");

        }

        #endregion


        #region Types

        internal static Boolean IsMissing       (JToken? Value)
            => Value is null || Value.Type is JTokenType.Null or JTokenType.Undefined;

        internal static Boolean IsString        (JToken? Value)
            => Value?.Type == JTokenType.String;

        internal static Boolean IsNumber        (JToken? Value)
            => Value?.Type is JTokenType.Integer or JTokenType.Float;

        internal static Boolean IsOptionalString(JToken? Value)
            => IsMissing(Value) || IsString(Value);

        private  static Boolean IsOptionalURL   (JToken? Value)
            => IsMissing(Value) || (IsString(Value) && Value!.Value<String>()!.StartsWith("https://", StringComparison.Ordinal));

        #endregion

    }

}
