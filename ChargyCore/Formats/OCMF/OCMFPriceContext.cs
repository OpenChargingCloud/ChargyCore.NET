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
    /// The start of a charging session as its original OCMF documents say it:
    /// the one start document, when it was signed, and the tariff texts.
    ///
    /// Finding it is not checking it: <see cref="Signatures"/> says so, and the
    /// caller verifies the start document separately, with
    /// <see cref="OCMFSessionPriceContext.VerifyOCMFPriceStart"/>.
    /// </summary>
    /// <param name="EVSEId">The EVSE the session was charged at.</param>
    /// <param name="MeterSerialNumber">The meter it was measured on.</param>
    /// <param name="ChargingStarted">When the meter signed the start reading.</param>
    /// <param name="StartDocumentSHA256">The SHA-256 of the complete original start document, lowercase hexadecimal.</param>
    /// <param name="TariffTexts">The tariff texts of the start document.</param>
    /// <param name="AllTariffTexts">The tariff texts of every document — compared only once every original signature and association passed.</param>
    public sealed record OCMFPriceContext(String                 EVSEId,
                                          String                 MeterSerialNumber,
                                          DateTimeOffset         ChargingStarted,
                                          String                 StartDocumentSHA256,
                                          IReadOnlyList<String>  TariffTexts,
                                          IReadOnlyList<String>  AllTariffTexts)
    {

        /// <summary>
        /// Discovering the context is not verifying a signature: "not-checked",
        /// always. The original readings are validated separately.
        /// </summary>
        public String Signatures
            => "not-checked";

    }

}
