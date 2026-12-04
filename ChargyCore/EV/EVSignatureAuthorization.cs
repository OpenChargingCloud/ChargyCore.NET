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

namespace cloud.charging.open.chargy.EV
{

    /// <summary>
    /// Extension methods for the authorization of a CTR-EV signature.
    /// </summary>
    public static class EVSignatureAuthorizationExtensions
    {

        /// <summary>
        /// The text upstream uses: "authorized", "unproven" or "rejected".
        /// </summary>
        /// <param name="Authorization">An authorization.</param>
        public static String AsText(this EVSignatureAuthorization Authorization)

            => Authorization switch {
                   EVSignatureAuthorization.Authorized  => "authorized",
                   EVSignatureAuthorization.Unproven    => "unproven",
                   _                                    => "rejected"
               };

    }

    /// <summary>
    /// Whether a mathematically valid CTR-EV signature was also made with
    /// the authority the receipt needs.
    /// </summary>
    public enum EVSignatureAuthorization
    {

        /// <summary>
        /// A unique trusted key of the expected issuer, permitted for this receipt.
        /// </summary>
        Authorized,

        /// <summary>
        /// Valid, but the signing authority could not be proven.
        /// </summary>
        Unproven,

        /// <summary>
        /// Invalid, or contradicted by the trusted keys, the session or the receipt.
        /// </summary>
        Rejected

    }

}
