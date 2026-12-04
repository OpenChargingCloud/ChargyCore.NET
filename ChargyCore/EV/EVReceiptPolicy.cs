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

namespace cloud.charging.open.chargy.EV
{

    /// <summary>
    /// What a CTR-EV receipt has to satisfy for its signature to be authorized.
    /// </summary>
    /// <param name="Receipt">The kind of receipt.</param>
    /// <param name="Issuer">The party expected to sign it: "electricVehicle", "chargingStation" or "unknown".</param>
    /// <param name="Context">The signature context the receipt has to be bound to, if the session is known.</param>
    /// <param name="MeterId">The EV energy meter an EV measurement belongs to.</param>
    /// <param name="MeterKeyIds">The key ids the EV energy meter names, if it names any.</param>
    /// <param name="ReferencesValid">Whether the receipt's entity references resolve uniquely.</param>
    public sealed class EVReceiptPolicy(EVReceipt               Receipt,
                                        String                  Issuer,
                                        JObject?                Context          = null,
                                        String?                 MeterId          = null,
                                        IEnumerable<String>?    MeterKeyIds      = null,
                                        Boolean?                ReferencesValid  = null)
    {

        #region Properties

        /// <summary>
        /// The kind of receipt.
        /// </summary>
        public EVReceipt               Receipt            { get; } = Receipt;

        /// <summary>
        /// The party expected to sign it: "electricVehicle", "chargingStation" or "unknown".
        /// </summary>
        public String                  Issuer             { get; } = Issuer;

        /// <summary>
        /// The signature context the receipt has to be bound to, if the session is known.
        /// </summary>
        public JObject?                Context            { get; } = Context;

        /// <summary>
        /// The EV energy meter an EV measurement belongs to.
        /// </summary>
        public String?                 MeterId            { get; } = MeterId;

        /// <summary>
        /// The key ids the EV energy meter names, if it names any.
        /// </summary>
        public IReadOnlyList<String>?  MeterKeyIds        { get; } = MeterKeyIds?.ToArray();

        /// <summary>
        /// Whether the receipt's entity references resolve uniquely.
        /// </summary>
        public Boolean?                ReferencesValid    { get; } = ReferencesValid;

        #endregion

    }

}
