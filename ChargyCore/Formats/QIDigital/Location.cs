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

namespace cloud.charging.open.chargy.Formats.QIDigital
{

    /// <summary>
    /// Where something is.
    /// </summary>
    public class Location(String?                City                 = null,
                          String?                CountryCode          = null,
                          String?                PostCode             = null,
                          String?                PostOfficeBox        = null,
                          String?                State                = null,
                          String?                Street               = null,
                          String?                StreetNo             = null,
                          RichContent?           Further              = null,
                          PositionCoordinates?   PositionCoordinates  = null) : IDCCElement
    {

        /// <summary>
        /// The city.
        /// </summary>
        public String?               City                   { get; } = City;

        /// <summary>
        /// The ISO 3166 country code.
        /// </summary>
        public String?               CountryCode            { get; } = CountryCode;

        /// <summary>
        /// The postal code.
        /// </summary>
        public String?               PostCode               { get; } = PostCode;

        /// <summary>
        /// The post office box.
        /// </summary>
        public String?               PostOfficeBox          { get; } = PostOfficeBox;

        /// <summary>
        /// The state.
        /// </summary>
        public String?               State                  { get; } = State;

        /// <summary>
        /// The street.
        /// </summary>
        public String?               Street                 { get; } = Street;

        /// <summary>
        /// The house number.
        /// </summary>
        public String?               StreetNo               { get; } = StreetNo;

        /// <summary>
        /// Anything else worth saying about the place.
        /// </summary>
        public RichContent?          Further                { get; } = Further;

        /// <summary>
        /// Where the place is, exactly.
        /// </summary>
        public PositionCoordinates?  PositionCoordinates    { get; } = PositionCoordinates;

        /// <summary>
        /// Read a location out of its JSON.
        /// </summary>
        public static Location Parse(JObject JSON)

            => new (
                   DCC.Text  (JSON, "city"),
                   DCC.Text  (JSON, "countryCode"),
                   DCC.Text  (JSON, "postCode"),
                   DCC.Text  (JSON, "postOfficeBox"),
                   DCC.Text  (JSON, "state"),
                   DCC.Text  (JSON, "street"),
                   DCC.Text  (JSON, "streetNo"),
                   DCC.Object(JSON, "further")             is JObject further     ? RichContent.Parse(further)                 : null,
                   DCC.Object(JSON, "positionCoordinates") is JObject coordinates ? QIDigital.PositionCoordinates.Parse(coordinates) : null
               );

        /// <summary>
        /// Return a JSON representation of this location.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            DCC.AddIfSet(json, "city",                 City);
            DCC.AddIfSet(json, "countryCode",          CountryCode);
            DCC.AddIfSet(json, "postCode",             PostCode);
            DCC.AddIfSet(json, "postOfficeBox",        PostOfficeBox);
            DCC.AddIfSet(json, "state",                State);
            DCC.AddIfSet(json, "street",               Street);
            DCC.AddIfSet(json, "streetNo",             StreetNo);
            DCC.AddIfSet(json, "further",              Further);
            DCC.AddIfSet(json, "positionCoordinates",  PositionCoordinates);

            return json;

        }

    }

}
