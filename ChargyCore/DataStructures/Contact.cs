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
    /// How to reach a charging station operator or a manufacturer.
    /// </summary>
    /// <param name="EMail">An optional e-mail address.</param>
    /// <param name="Web">An optional web site.</param>
    /// <param name="LogoURL">An optional URL of a logo.</param>
    /// <param name="Address">An optional postal address.</param>
    /// <param name="PublicKeys">Optional public keys of this contact.</param>
    public class Contact(String?                  EMail       = null,
                         String?                  Web         = null,
                         String?                  LogoURL     = null,
                         Address?                 Address     = null,
                         IEnumerable<PublicKey>?  PublicKeys  = null)
    {

        #region Properties

        /// <summary>
        /// An optional e-mail address.
        /// </summary>
        public String?                   EMail         { get; } = EMail;

        /// <summary>
        /// An optional web site.
        /// </summary>
        public String?                   Web           { get; } = Web;

        /// <summary>
        /// An optional URL of a logo.
        /// </summary>
        public String?                   LogoURL       { get; } = LogoURL;

        /// <summary>
        /// An optional postal address.
        /// </summary>
        public Address?                  Address       { get; } = Address;

        /// <summary>
        /// Optional public keys of this contact.
        /// </summary>
        public IReadOnlyList<PublicKey>  PublicKeys    { get; } = PublicKeys?.ToArray() ?? [];

        #endregion


        #region (static) TryParse(JSON, out Contact)

        /// <summary>
        /// Try to parse the given JSON as a contact.
        /// </summary>
        /// <param name="JSON">A JSON representation of a contact.</param>
        /// <param name="Contact">The parsed contact.</param>
        public static Boolean TryParse(JObject JSON, out Contact? Contact)
        {

            Address? address = null;

            if (JSON["address"] is JObject addressJSON)
                chargy.Address.TryParse(addressJSON, out address);

            Contact = new Contact(
                          JSON["email"]?.  Value<String>(),
                          JSON["web"]?.    Value<String>(),
                          JSON["logoUrl"]?.Value<String>(),
                          address,
                          PublicKeyList.Parse(JSON["publicKeys"])
                      );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this contact.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            if (EMail   is not null)
                json.Add(new JProperty("email",       EMail));

            if (Web     is not null)
                json.Add(new JProperty("web",         Web));

            if (LogoURL is not null)
                json.Add(new JProperty("logoUrl",     LogoURL));

            if (Address is not null)
                json.Add(new JProperty("address",     Address.ToJSON()));

            if (PublicKeys.Count > 0)
                json.Add(new JProperty("publicKeys",  new JArray(PublicKeys.Select(publicKey => publicKey.ToJSON()))));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this contact.
        /// </summary>
        public override String ToString()

            => EMail ?? Web ?? "<no contact>";

        #endregion


    }

}
