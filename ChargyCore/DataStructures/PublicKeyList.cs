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

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// Helpers for the public key lists that nearly every entity of a charge
    /// transparency record carries.
    /// </summary>
    internal static class PublicKeyList
    {

        #region Parse(JSON)

        /// <summary>
        /// The public keys of the given JSON array, silently skipping malformed
        /// entries: a single unreadable key must not discard an entire charging
        /// station operator.
        /// </summary>
        /// <param name="JSON">A JSON array of public keys.</param>
        internal static List<PublicKey> Parse(JToken? JSON)
        {

            var publicKeys = new List<PublicKey>();

            if (JSON is JArray publicKeyArray)
                foreach (var publicKeyJSON in publicKeyArray.OfType<JObject>())
                    if (PublicKey.TryParse(publicKeyJSON, out var publicKey))
                        publicKeys.Add(publicKey!);

            return publicKeys;

        }

        #endregion

    }

}
