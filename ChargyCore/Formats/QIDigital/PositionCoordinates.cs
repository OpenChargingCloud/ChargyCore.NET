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
    /// A position in a named coordinate system.
    /// </summary>
    public class PositionCoordinates(String                PositionCoordinateSystem,
                                     RealQuantity          Coordinate1,
                                     RealQuantity          Coordinate2,
                                     RealQuantity?         Coordinate3  = null,
                                     String?               Reference    = null,
                                     RichContent?          Declaration  = null,
                                     String?               Id           = null,
                                     IEnumerable<String>?  RefIds       = null,
                                     String?               RefType      = null)

        : ADCCElement(Id, RefIds, RefType)

    {

        /// <summary>
        /// Which coordinate system the numbers are in.
        /// </summary>
        public String         PositionCoordinateSystem    { get; } = PositionCoordinateSystem;

        /// <summary>
        /// The first coordinate.
        /// </summary>
        public RealQuantity   Coordinate1                 { get; } = Coordinate1;

        /// <summary>
        /// The second coordinate.
        /// </summary>
        public RealQuantity   Coordinate2                 { get; } = Coordinate2;

        /// <summary>
        /// An optional third coordinate.
        /// </summary>
        public RealQuantity?  Coordinate3                 { get; } = Coordinate3;

        /// <summary>
        /// An optional reference.
        /// </summary>
        public String?        Reference                   { get; } = Reference;

        /// <summary>
        /// An optional declaration.
        /// </summary>
        public RichContent?   Declaration                 { get; } = Declaration;

        /// <summary>
        /// Read a position out of its JSON.
        /// </summary>
        public static PositionCoordinates Parse(JObject JSON)

            => new (
                   DCC.Text  (JSON, "positionCoordinateSystem") ?? "",
                   DCC.Object(JSON, "positionCoordinate1") is JObject first  ? RealQuantity.Parse(first)  : new RealQuantity(0),
                   DCC.Object(JSON, "positionCoordinate2") is JObject second ? RealQuantity.Parse(second) : new RealQuantity(0),
                   DCC.Object(JSON, "positionCoordinate3") is JObject third  ? RealQuantity.Parse(third)  : null,
                   DCC.Text  (JSON, "reference"),
                   DCC.Object(JSON, "declaration") is JObject declaration ? RichContent.Parse(declaration) : null,
                   DCC.Text  (JSON, "id"),
                   DCC.Texts (JSON, "refId"),
                   DCC.Text  (JSON, "refType")
               );

        /// <summary>
        /// Return a JSON representation of this position.
        /// </summary>
        public override JObject ToJSON()
        {

            var json = new JObject(
                           new JProperty("positionCoordinateSystem", PositionCoordinateSystem),
                           new JProperty("positionCoordinate1",      Coordinate1.ToJSON()),
                           new JProperty("positionCoordinate2",      Coordinate2.ToJSON())
                       );

            DCC.AddIfSet(json, "positionCoordinate3",  Coordinate3);
            DCC.AddIfSet(json, "reference",            Reference);
            DCC.AddIfSet(json, "declaration",          Declaration);

            return WithIdentification(json);

        }

    }

}
