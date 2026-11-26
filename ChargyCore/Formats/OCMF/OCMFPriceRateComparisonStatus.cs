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
    /// How the rates of a price compare with the signed tariff texts.
    /// </summary>
    public enum OCMFPriceRateComparisonStatus
    {

        /// <summary>
        /// Currency and unconditional rates are the same.
        /// </summary>
        RatesMatch,

        /// <summary>
        /// The currency or a rate differs.
        /// </summary>
        Conflict,

        /// <summary>
        /// A tariff or a price this comparison cannot judge.
        /// </summary>
        Unsupported,

        /// <summary>
        /// No signed tariff text to compare with.
        /// </summary>
        Missing

    }

}
