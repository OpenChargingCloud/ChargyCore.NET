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
    /// What an EV driver is charged for occupying a parking space, e.g. after the
    /// battery is full.
    /// </summary>
    /// <param name="Id">The identification of the tariff.</param>
    /// <param name="Context">An optional JSON-LD context.</param>
    /// <param name="CountryCode">An optional country code of the operator.</param>
    /// <param name="PartyId">An optional party identification of the operator.</param>
    /// <param name="Description">An optional multi-language description.</param>
    /// <param name="TariffAltText">Optional alternative tariff texts.</param>
    /// <param name="TariffAltURL">An optional URL with the full tariff.</param>
    /// <param name="Currency">An optional currency.</param>
    /// <param name="Taxes">Optional taxes.</param>
    /// <param name="Elements">The tariff elements.</param>
    /// <param name="NotBefore">An optional start of the validity period.</param>
    /// <param name="NotAfter">An optional end of the validity period.</param>
    /// <param name="Created">An optional creation timestamp.</param>
    /// <param name="LastUpdated">An optional last update timestamp.</param>
    /// <param name="Signatures">Optional signatures over this tariff.</param>
    public class ParkingTariff(String                              Id,
                               IEnumerable<String>?                Context        = null,
                               String?                             CountryCode    = null,
                               String?                             PartyId        = null,
                               I18NString?                         Description    = null,
                               IEnumerable<DisplayText>?           TariffAltText  = null,
                               String?                             TariffAltURL   = null,
                               String?                             Currency       = null,
                               IEnumerable<Taxes>?                 Taxes          = null,
                               IEnumerable<ChargingTariffElement>? Elements       = null,
                               String?                             NotBefore      = null,
                               String?                             NotAfter       = null,
                               String?                             Created        = null,
                               String?                             LastUpdated    = null,
                               IEnumerable<SignatureRS>?           Signatures     = null)
    {

        #region Properties

        /// <summary>
        /// The identification of the tariff.
        /// </summary>
        public String                                  Id               { get; } = Id;

        /// <summary>
        /// An optional JSON-LD context.
        /// </summary>
        public IReadOnlyList<String>                   JSONLDContext    { get; } = Context?.      ToArray() ?? [];

        /// <summary>
        /// An optional country code of the operator.
        /// </summary>
        public String?                                 CountryCode      { get; } = CountryCode;

        /// <summary>
        /// An optional party identification of the operator.
        /// </summary>
        public String?                                 PartyId          { get; } = PartyId;

        /// <summary>
        /// An optional multi-language description.
        /// </summary>
        public I18NString?                             Description      { get; } = Description;

        /// <summary>
        /// Optional alternative tariff texts.
        /// </summary>
        public IReadOnlyList<DisplayText>              TariffAltText    { get; } = TariffAltText?.ToArray() ?? [];

        /// <summary>
        /// An optional URL with the full tariff.
        /// </summary>
        public String?                                 TariffAltURL     { get; } = TariffAltURL;

        /// <summary>
        /// An optional currency.
        /// </summary>
        public String?                                 Currency         { get; } = Currency;

        /// <summary>
        /// Optional taxes.
        /// </summary>
        public IReadOnlyList<Taxes>                    Taxes            { get; } = Taxes?.        ToArray() ?? [];

        /// <summary>
        /// The tariff elements.
        /// </summary>
        public IReadOnlyList<ChargingTariffElement>    Elements         { get; } = Elements?.     ToArray() ?? [];

        /// <summary>
        /// An optional start of the validity period.
        /// </summary>
        public String?                                 NotBefore        { get; } = NotBefore;

        /// <summary>
        /// An optional end of the validity period.
        /// </summary>
        public String?                                 NotAfter         { get; } = NotAfter;

        /// <summary>
        /// An optional creation timestamp.
        /// </summary>
        public String?                                 Created          { get; } = Created;

        /// <summary>
        /// An optional last update timestamp.
        /// </summary>
        public String?                                 LastUpdated      { get; } = LastUpdated;

        /// <summary>
        /// Optional signatures over this tariff.
        /// </summary>
        public IReadOnlyList<SignatureRS>              Signatures       { get; } = Signatures?.   ToArray() ?? [];

        #endregion


        #region (static) TryParse(JSON, out ParkingTariff)

        /// <summary>
        /// Try to parse the given JSON as a parking tariff.
        /// </summary>
        /// <param name="JSON">A JSON representation of a parking tariff.</param>
        /// <param name="ParkingTariff">The parsed parking tariff.</param>
        public static Boolean TryParse(JObject JSON, out ParkingTariff? ParkingTariff)
        {

            ParkingTariff = null;

            var id = JSON["@id"]?.Value<String>();

            if (String.IsNullOrWhiteSpace(id))
                return false;

            var tariffAltText = new List<DisplayText>();

            if (JSON["tariff_alt_text"] is JArray textArray)
                foreach (var textJSON in textArray.OfType<JObject>())
                    if (DisplayText.TryParse(textJSON, out var displayText))
                        tariffAltText.Add(displayText!);

            ParkingTariff = new ParkingTariff(
                                id,
                                PublicKey.ParseContext(JSON["@context"]),
                                JSON["country_code"]?.  Value<String>(),
                                JSON["party_id"]?.      Value<String>(),
                                JSON["description"] is JObject descriptionJSON
                                    ? I18NString.Parse(descriptionJSON)
                                    : null,
                                tariffAltText,
                                JSON["tariff_alt_url"]?.Value<String>(),
                                JSON["currency"]?.      Value<String>(),
                                TariffLists.ParseTaxes     (JSON["taxes"]),
                                TariffLists.ParseElements  (JSON["elements"]),
                                JSON["not_before"]?.    Value<String>(),
                                JSON["not_after"]?.     Value<String>(),
                                JSON["created"]?.       Value<String>(),
                                JSON["last_updated"]?.  Value<String>(),
                                TariffLists.ParseSignatures(JSON["signatures"])
                            );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this parking tariff.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(
                           new JProperty("@id", Id)
                       );

            if (JSONLDContext.Count == 1)
                json.Add(new JProperty("@context",         JSONLDContext[0]));

            else if (JSONLDContext.Count > 1)
                json.Add(new JProperty("@context",         new JArray(JSONLDContext)));

            if (CountryCode  is not null)
                json.Add(new JProperty("country_code",     CountryCode));

            if (PartyId      is not null)
                json.Add(new JProperty("party_id",         PartyId));

            if (Description.IsNotNullOrEmpty())
                json.Add(new JProperty("description",      Description.ToJSON()));

            if (TariffAltText.Count > 0)
                json.Add(new JProperty("tariff_alt_text",  new JArray(TariffAltText.Select(text      => text.     ToJSON()))));

            if (TariffAltURL is not null)
                json.Add(new JProperty("tariff_alt_url",   TariffAltURL));

            if (Currency     is not null)
                json.Add(new JProperty("currency",         Currency));

            if (Taxes.     Count > 0)
                json.Add(new JProperty("taxes",            new JArray(Taxes.     Select(tax       => tax.      ToJSON()))));

            if (Elements.  Count > 0)
                json.Add(new JProperty("elements",         new JArray(Elements.  Select(element   => element.  ToJSON()))));

            if (NotBefore    is not null)
                json.Add(new JProperty("not_before",       NotBefore));

            if (NotAfter     is not null)
                json.Add(new JProperty("not_after",        NotAfter));

            if (Created      is not null)
                json.Add(new JProperty("created",          Created));

            if (LastUpdated  is not null)
                json.Add(new JProperty("last_updated",     LastUpdated));

            if (Signatures.Count > 0)
                json.Add(new JProperty("signatures",       new JArray(Signatures.Select(signature => signature.ToJSON()))));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this parking tariff.
        /// </summary>
        public override String ToString()

            => $"{Id}: {Elements.Count} element(s)";

        #endregion


    }

}
