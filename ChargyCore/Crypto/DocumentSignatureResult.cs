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

namespace cloud.charging.open.chargy.Crypto
{

    /// <summary>
    /// The outcome of one entry of a "signatures" array.
    /// </summary>
    /// <param name="Index">The position within the "signatures" array.</param>
    /// <param name="KeyId">The key id the signature names, when it names one.</param>
    /// <param name="Algorithm">The algorithm the signature names, when it names one.</param>
    /// <param name="Status">How the signature came out.</param>
    /// <param name="Details">A technical detail for developers; never localized, never shown as it is.</param>
    /// <param name="ExcludedProperties">The properties left out of the signed canonical form, once that was worked out.</param>
    public sealed class DocumentSignatureResult(Int32                    Index,
                                                String?                  KeyId,
                                                String?                  Algorithm,
                                                DocumentSignatureStatus  Status,
                                                String?                  Details              = null,
                                                IEnumerable<String>?     ExcludedProperties   = null)
    {

        #region Properties

        /// <summary>
        /// The position within the "signatures" array.
        /// </summary>
        public Int32                    Index        { get; } = Index;

        /// <summary>
        /// The key id the signature names, when it names one.
        /// </summary>
        public String?                  KeyId        { get; } = KeyId;

        /// <summary>
        /// The algorithm the signature names, when it names one.
        /// </summary>
        public String?                  Algorithm    { get; } = Algorithm;

        /// <summary>
        /// How the signature came out.
        /// </summary>
        public DocumentSignatureStatus  Status       { get; } = Status;

        /// <summary>
        /// A technical detail for developers.
        /// </summary>
        public String?                  Details      { get; } = Details;

        /// <summary>
        /// The properties left out of the signed canonical form, "signatures"
        /// always among them, or null when the entry was refused before that was
        /// worked out.
        ///
        /// A document says itself which of its properties a signature does not
        /// cover, so this is what tells a reader how much of it a valid signature
        /// actually vouches for - and a CTR-EV policy decides from them whether
        /// a signature covers what it has to.
        /// </summary>
        public IReadOnlyList<String>?   ExcludedProperties    { get; } = ExcludedProperties?.ToArray();

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this result, with the property names
        /// and status texts of ChargyCore.TS.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(
                           new JProperty("index", Index)
                       );

            if (KeyId              is not null)
                json.Add("keyId",               KeyId);

            if (Algorithm          is not null)
                json.Add("algorithm",           Algorithm);

            if (ExcludedProperties is not null)
                json.Add("excludedProperties",  new JArray(ExcludedProperties));

            json.Add("status", Status.AsText());

            if (Details            is not null)
                json.Add("details",             Details);

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this result.
        /// </summary>
        public override String ToString()

            => $"#{Index} {Algorithm ?? "?"}: {Status}{(Details is not null ? $" ({Details})" : "")}";

        #endregion

    }

}
