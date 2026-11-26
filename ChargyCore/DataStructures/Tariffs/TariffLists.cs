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
    /// Helpers for the repeating list shapes of the tariff data structures.
    /// </summary>
    internal static class TariffLists
    {

        #region ParseTaxes     (JSON)

        internal static List<Taxes> ParseTaxes(JToken? JSON)
        {

            var taxes = new List<Taxes>();

            if (JSON is JArray array)
                foreach (var taxJSON in array.OfType<JObject>())
                    if (chargy.Taxes.TryParse(taxJSON, out var tax))
                        taxes.Add(tax!);

            return taxes;

        }

        #endregion

        #region ParseElements  (JSON)

        internal static List<ChargingTariffElement> ParseElements(JToken? JSON)
        {

            var elements = new List<ChargingTariffElement>();

            if (JSON is JArray array)
                foreach (var elementJSON in array.OfType<JObject>())
                    if (ChargingTariffElement.TryParse(elementJSON, out var element))
                        elements.Add(element!);

            return elements;

        }

        #endregion

        #region ParseSignatures(JSON)

        internal static List<SignatureRS> ParseSignatures(JToken? JSON)
        {

            var signatures = new List<SignatureRS>();

            if (JSON is JArray array)
                foreach (var signatureJSON in array.OfType<JObject>())
                    if (SignatureRS.TryParse(signatureJSON, out var signature))
                        signatures.Add(signature!);

            return signatures;

        }

        #endregion

    }

}
