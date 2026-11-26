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
    /// Whom to ask about the personal data within a charge transparency record.
    /// </summary>
    /// <param name="Contact">The name of the data protection officer.</param>
    /// <param name="EMail">The e-mail address of the data protection officer.</param>
    /// <param name="Web">The web site of the data protection officer.</param>
    /// <param name="PublicKeys">Optional public keys of the data protection officer.</param>
    public class PrivacyContact(String                   Contact,
                                String                   EMail,
                                String                   Web,
                                IEnumerable<PublicKey>?  PublicKeys = null)
    {

        #region Properties

        /// <summary>
        /// The name of the data protection officer.
        /// </summary>
        public String                    Contact       { get; } = Contact;

        /// <summary>
        /// The e-mail address of the data protection officer.
        /// </summary>
        public String                    EMail         { get; } = EMail;

        /// <summary>
        /// The web site of the data protection officer.
        /// </summary>
        public String                    Web           { get; } = Web;

        /// <summary>
        /// Optional public keys of the data protection officer.
        /// </summary>
        public IReadOnlyList<PublicKey>  PublicKeys    { get; } = PublicKeys?.ToArray() ?? [];

        #endregion


        #region (static) TryParse(JSON, out PrivacyContact)

        /// <summary>
        /// Try to parse the given JSON as a privacy contact.
        /// </summary>
        /// <param name="JSON">A JSON representation of a privacy contact.</param>
        /// <param name="PrivacyContact">The parsed privacy contact.</param>
        public static Boolean TryParse(JObject JSON, out PrivacyContact? PrivacyContact)
        {

            PrivacyContact = null;

            var contact = JSON["contact"]?.Value<String>();
            var email   = JSON["email"]?.  Value<String>();
            var web     = JSON["web"]?.    Value<String>();

            if (contact is null || email is null || web is null)
                return false;

            PrivacyContact = new PrivacyContact(
                                 contact,
                                 email,
                                 web,
                                 PublicKeyList.Parse(JSON["publicKeys"])
                             );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this privacy contact.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(
                           new JProperty("contact",  Contact),
                           new JProperty("email",    EMail),
                           new JProperty("web",      Web)
                       );

            if (PublicKeys.Count > 0)
                json.Add(new JProperty("publicKeys",  new JArray(PublicKeys.Select(publicKey => publicKey.ToJSON()))));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this privacy contact.
        /// </summary>
        public override String ToString()

            => $"{Contact} <{EMail}>";

        #endregion


    }

}
