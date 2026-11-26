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

namespace cloud.charging.open.chargy.Formats.OCMF
{

    /// <summary>
    /// Why a tariff text could not be read as a Bonn tariff.
    /// </summary>
    /// <param name="TariffText">The tariff text that could not be read.</param>
    /// <param name="Message">What is wrong with it.</param>
    public class OCMFBonnTariffParseException(String  TariffText,
                                              String  Message) : Exception(Message)
    {

        /// <summary>
        /// The tariff text that could not be read.
        /// </summary>
        public String TariffText { get; } = TariffText;

    }

}
