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
    /// The signatures a QI-Digital certificate carries.
    ///
    /// All three certificate kinds sign themselves the same way, so reading and
    /// writing that list lives in one place rather than three.
    /// </summary>
    public static class QIDigitalSignatures
    {

        #region Parse(JSON)

        /// <summary>
        /// The signatures a certificate carries.
        /// </summary>
        /// <param name="JSON">A JSON representation of a certificate.</param>
        public static IEnumerable<SignatureRS> Parse(JObject JSON)
        {

            var signatures = new List<SignatureRS>();

            if (JSON["signatures"] is JArray array)
                foreach (var element in array.OfType<JObject>())
                    if (Signature.TryParse(element, out var signature) &&
                        signature is SignatureRS signatureRS)
                    {
                        signatures.Add(signatureRS);
                    }

            return signatures;

        }

        #endregion

        #region AddTo(JSON, Signatures)

        /// <summary>
        /// Add the signatures to a certificate's JSON.
        /// </summary>
        /// <param name="JSON">The JSON of a certificate.</param>
        /// <param name="Signatures">The signatures it carries.</param>
        public static void AddTo(JObject                     JSON,
                                 IEnumerable<SignatureRS>    Signatures)
        {

            var signatures = Signatures.ToArray();

            if (signatures.Length > 0)
                JSON.Add(new JProperty("signatures", new JArray(signatures.Select(signature => signature.ToJSON()))));

        }

        #endregion

    }

}
