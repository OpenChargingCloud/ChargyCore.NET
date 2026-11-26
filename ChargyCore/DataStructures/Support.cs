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
    /// Where an EV driver can get help with a charging session, including the
    /// mediation services that settle a dispute about a charging bill.
    /// </summary>
    /// <param name="EMail">The e-mail address of the support.</param>
    /// <param name="Hotline">An optional telephone number.</param>
    /// <param name="Web">An optional web site.</param>
    /// <param name="MediationServices">Optional mediation services.</param>
    /// <param name="PublicKeys">Optional public keys of the support.</param>
    public class Support(String                            EMail,
                         String?                           Hotline            = null,
                         String?                           Web                = null,
                         IEnumerable<MediationService>?    MediationServices  = null,
                         IEnumerable<PublicKey>?           PublicKeys         = null)
    {

        #region Properties

        /// <summary>
        /// The e-mail address of the support.
        /// </summary>
        public String                            EMail                { get; } = EMail;

        /// <summary>
        /// An optional telephone number.
        /// </summary>
        public String?                           Hotline              { get; } = Hotline;

        /// <summary>
        /// An optional web site.
        /// </summary>
        public String?                           Web                  { get; } = Web;

        /// <summary>
        /// Optional mediation services.
        /// </summary>
        public IReadOnlyList<MediationService>   MediationServices    { get; } = MediationServices?.ToArray() ?? [];

        /// <summary>
        /// Optional public keys of the support.
        /// </summary>
        public IReadOnlyList<PublicKey>          PublicKeys           { get; } = PublicKeys?.       ToArray() ?? [];

        #endregion


        #region (static) TryParse(JSON, out Support)

        /// <summary>
        /// Try to parse the given JSON as support information.
        /// </summary>
        /// <param name="JSON">A JSON representation of support information.</param>
        /// <param name="Support">The parsed support information.</param>
        public static Boolean TryParse(JObject JSON, out Support? Support)
        {

            Support = null;

            var email = JSON["email"]?.Value<String>();

            if (email is null)
                return false;

            var mediationServices = new List<MediationService>();

            if (JSON["mediationServices"] is JArray mediationServiceArray)
                foreach (var mediationServiceJSON in mediationServiceArray.OfType<JObject>())
                    if (MediationService.TryParse(mediationServiceJSON, out var mediationService))
                        mediationServices.Add(mediationService!);

            Support = new Support(
                          email,
                          JSON["hotline"]?.Value<String>(),
                          JSON["web"]?.    Value<String>(),
                          mediationServices,
                          PublicKeyList.Parse(JSON["publicKeys"])
                      );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this support information.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            if (Hotline is not null)
                json.Add(new JProperty("hotline",            Hotline));

            json.Add(new JProperty("email",                  EMail));

            if (Web     is not null)
                json.Add(new JProperty("web",                Web));

            if (MediationServices.Count > 0)
                json.Add(new JProperty("mediationServices",  new JArray(MediationServices.Select(service   => service.  ToJSON()))));

            if (PublicKeys.       Count > 0)
                json.Add(new JProperty("publicKeys",         new JArray(PublicKeys.       Select(publicKey => publicKey.ToJSON()))));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this support information.
        /// </summary>
        public override String ToString()

            => EMail;

        #endregion


    }

}
