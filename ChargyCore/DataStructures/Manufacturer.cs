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

using org.GraphDefined.Vanaheimr.Aegir;
using org.GraphDefined.Vanaheimr.Illias;

#endregion

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// Who built a charging station or an energy meter.
    ///
    /// Under the German Calibration Law the manufacturer is part of the evidence:
    /// an EV driver has to be able to tell whose device produced a reading, and
    /// whom to contact about it.
    /// </summary>
    /// <param name="Name">The name of the manufacturer.</param>
    /// <param name="URL">
    /// An optional web address of the manufacturer.
    ///
    /// Distinct from a contact's web address, which is where to write to about a
    /// particular device: this is who the manufacturer is. Some formats carry
    /// only one of the two, and which one they carry is what they mean.
    /// </param>
    /// <param name="Description">An optional multi-language description.</param>
    /// <param name="Contact">An optional contact.</param>
    /// <param name="Support">An optional support.</param>
    /// <param name="PrivacyContact">An optional privacy contact.</param>
    /// <param name="GeoLocation">An optional geographical location.</param>
    /// <param name="PublicKeys">Optional public keys of the manufacturer.</param>
    /// <param name="Context">An optional JSON-LD context.</param>
    public class Manufacturer(String?                  Name            = null,
                              String?                  URL             = null,
                              I18NString?              Description     = null,
                              Contact?                 Contact         = null,
                              Support?                 Support         = null,
                              PrivacyContact?          PrivacyContact  = null,
                              GeoCoordinate?           GeoLocation     = null,
                              IEnumerable<PublicKey>?  PublicKeys      = null,
                              IEnumerable<String>?     Context         = null)
    {

        #region Properties

        /// <summary>
        /// The name of the manufacturer.
        /// </summary>
        public String?                   Name              { get; } = Name;

        /// <summary>
        /// An optional web address of the manufacturer.
        /// </summary>
        public String?                   URL               { get; } = URL;

        /// <summary>
        /// An optional multi-language description.
        /// </summary>
        public I18NString?               Description       { get; } = Description;

        /// <summary>
        /// An optional contact.
        /// </summary>
        public Contact?                  Contact           { get; } = Contact;

        /// <summary>
        /// An optional support.
        /// </summary>
        public Support?                  Support           { get; } = Support;

        /// <summary>
        /// An optional privacy contact.
        /// </summary>
        public PrivacyContact?           PrivacyContact    { get; } = PrivacyContact;

        /// <summary>
        /// An optional geographical location.
        /// </summary>
        public GeoCoordinate?            GeoLocation       { get; } = GeoLocation;

        /// <summary>
        /// Optional public keys of the manufacturer.
        /// </summary>
        public IReadOnlyList<PublicKey>  PublicKeys        { get; } = PublicKeys?.ToArray() ?? [];

        /// <summary>
        /// An optional JSON-LD context.
        /// </summary>
        public IReadOnlyList<String>     JSONLDContext     { get; } = Context?.   ToArray() ?? [];

        #endregion


        #region (static) TryParse(JSON, out Manufacturer)

        /// <summary>
        /// Try to parse the given JSON as a manufacturer.
        /// </summary>
        /// <param name="JSON">A JSON representation of a manufacturer.</param>
        /// <param name="Manufacturer">The parsed manufacturer.</param>
        public static Boolean TryParse(JObject JSON, out Manufacturer? Manufacturer)
        {

            Contact?        contact        = null;
            Support?        support        = null;
            PrivacyContact? privacyContact = null;

            if (JSON["contact"]        is JObject contactJSON)
                chargy.Contact.       TryParse(contactJSON,        out contact);

            if (JSON["support"]        is JObject supportJSON)
                chargy.Support.       TryParse(supportJSON,        out support);

            if (JSON["privacyContact"] is JObject privacyContactJSON)
                chargy.PrivacyContact.TryParse(privacyContactJSON, out privacyContact);

            Manufacturer = new Manufacturer(
                               JSON["name"]?.Value<String>(),
                               JSON["url"]?. Value<String>(),
                               JSON["description"] is JObject descriptionJSON
                                   ? I18NString.Parse(descriptionJSON)
                                   : null,
                               contact,
                               support,
                               privacyContact,
                               JSON["geoLocation"] is JObject geoLocationJSON
                                   ? GeoCoordinate.TryParse(geoLocationJSON)
                                   : null,
                               PublicKeyList.Parse(JSON["publicKeys"]),
                               PublicKey.ParseContext(JSON["@context"])
                           );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this manufacturer.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            if (JSONLDContext.Count == 1)
                json.Add(new JProperty("@context",        JSONLDContext[0]));

            else if (JSONLDContext.Count > 1)
                json.Add(new JProperty("@context",        new JArray(JSONLDContext)));

            if (Name           is not null)
                json.Add(new JProperty("name",            Name));

            if (URL            is not null)
                json.Add(new JProperty("url",             URL));

            if (Description.IsNotNullOrEmpty())
                json.Add(new JProperty("description",     Description.ToJSON()));

            if (Contact        is not null)
                json.Add(new JProperty("contact",         Contact.ToJSON()));

            if (Support        is not null)
                json.Add(new JProperty("support",         Support.ToJSON()));

            if (PrivacyContact is not null)
                json.Add(new JProperty("privacyContact",  PrivacyContact.ToJSON()));

            if (GeoLocation.HasValue)
                json.Add(new JProperty("geoLocation",     GeoLocation.Value.ToJSON()));

            if (PublicKeys.Count > 0)
                json.Add(new JProperty("publicKeys",      new JArray(PublicKeys.Select(publicKey => publicKey.ToJSON()))));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this manufacturer.
        /// </summary>
        public override String ToString()

            => Name ?? "<unknown manufacturer>";

        #endregion


    }

}
