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

using org.GraphDefined.Vanaheimr.Illias;

#endregion

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// An independent body an EV driver can turn to when a charging bill is
    /// disputed, e.g. a conciliation board.
    /// </summary>
    /// <param name="Id">The identification of the mediation service.</param>
    /// <param name="Description">A multi-language description.</param>
    /// <param name="Context">An optional JSON-LD context.</param>
    /// <param name="PublicKeys">Optional public keys of the mediation service.</param>
    public class MediationService(String                   Id,
                                  I18NString               Description,
                                  IEnumerable<String>?     Context     = null,
                                  IEnumerable<PublicKey>?  PublicKeys  = null)
    {

        #region Properties

        /// <summary>
        /// The identification of the mediation service.
        /// </summary>
        public String                    Id             { get; } = Id;

        /// <summary>
        /// A multi-language description.
        /// </summary>
        public I18NString                Description    { get; } = Description;

        /// <summary>
        /// An optional JSON-LD context.
        /// </summary>
        public IReadOnlyList<String>     Context        { get; } = Context?.ToArray() ?? [];

        /// <summary>
        /// Optional public keys of the mediation service.
        /// </summary>
        public IReadOnlyList<PublicKey>  PublicKeys     { get; } = PublicKeys?.ToArray() ?? [];

        #endregion


        #region (static) TryParse(JSON, out MediationService)

        /// <summary>
        /// Try to parse the given JSON as a mediation service.
        /// </summary>
        /// <param name="JSON">A JSON representation of a mediation service.</param>
        /// <param name="MediationService">The parsed mediation service.</param>
        public static Boolean TryParse(JObject JSON, out MediationService? MediationService)
        {

            MediationService = null;

            var id = JSON["@id"]?.Value<String>();

            if (String.IsNullOrWhiteSpace(id))
                return false;

            MediationService = new MediationService(
                                   id,
                                   JSON["description"] is JObject descriptionJSON
                                       ? I18NString.Parse(descriptionJSON) ?? I18NString.Empty
                                       : I18NString.Empty,
                                   PublicKey.ParseContext(JSON["@context"]),
                                   PublicKeyList.Parse(JSON["publicKeys"])
                               );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this mediation service.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(
                           new JProperty("@id", Id)
                       );

            if (Context.Count == 1)
                json.Add(new JProperty("@context",    Context[0]));

            else if (Context.Count > 1)
                json.Add(new JProperty("@context",    new JArray(Context)));

            if (Description.IsNotNullOrEmpty())
                json.Add(new JProperty("description", Description.ToJSON()));

            if (PublicKeys.Count > 0)
                json.Add(new JProperty("publicKeys",  new JArray(PublicKeys.Select(publicKey => publicKey.ToJSON()))));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this mediation service.
        /// </summary>
        public override String ToString()

            => Id;

        #endregion


    }

}
