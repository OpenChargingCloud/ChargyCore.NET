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

using System.Xml.Linq;

#endregion

namespace cloud.charging.open.chargy.IO
{

    /// <summary>
    /// A charge transparency data format written as XML.
    /// </summary>
    public interface IXMLChargeTransparencyFormat : IChargeTransparencyFormat
    {

        /// <summary>
        /// Try to read a charge transparency record from an XML document.
        /// </summary>
        /// <param name="Document">An XML document.</param>
        /// <returns>
        /// A <see cref="ChargeTransparencyRecord"/>, or a
        /// <see cref="SessionCryptoResult"/> saying why it is not one.
        /// </returns>
        Object TryParseXML(XDocument Document);

    }

}
