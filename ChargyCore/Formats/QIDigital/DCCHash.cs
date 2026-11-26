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

namespace cloud.charging.open.chargy.Formats.QIDigital
{

    /// <summary>
    /// A reference to another document, secured by a hash of it.
    /// </summary>
    public class DCCHash(I18NString?           Referral         = null,
                         String?               ReferralID       = null,
                         String?               Procedure        = null,
                         String?               Value            = null,
                         RichContent?          Description      = null,
                         Boolean?              InValidityRange  = null,
                         Boolean?              Traceable        = null,
                         DCCHash?              LinkedReport     = null,
                         String?               Id               = null,
                         String?               RefType          = null)

        : ADCCElement(Id, null, RefType)

    {

        /// <summary>
        /// What is being referred to.
        /// </summary>
        public I18NString?   Referral           { get; } = Referral;

        /// <summary>
        /// Its identification.
        /// </summary>
        public String?       ReferralID         { get; } = ReferralID;

        /// <summary>
        /// Which hash procedure secures the reference.
        /// </summary>
        public String?       Procedure          { get; } = Procedure;

        /// <summary>
        /// The hash itself.
        /// </summary>
        public String?       Value              { get; } = Value;

        /// <summary>
        /// An optional description.
        /// </summary>
        public RichContent?  Description        { get; } = Description;

        /// <summary>
        /// Whether the referred document is still within its validity.
        /// </summary>
        public Boolean?      InValidityRange    { get; } = InValidityRange;

        /// <summary>
        /// Whether the referred document is traceable.
        /// </summary>
        public Boolean?      Traceable          { get; } = Traceable;

        /// <summary>
        /// A further report the referred one links to.
        /// </summary>
        public DCCHash?      LinkedReport       { get; } = LinkedReport;

        /// <summary>
        /// Read a reference out of its JSON.
        /// </summary>
        public static DCCHash Parse(JObject JSON)

            => new (
                   DCC.I18N  (JSON, "referral"),
                   DCC.Text  (JSON, "referralID"),
                   DCC.Text  (JSON, "procedure"),
                   DCC.Text  (JSON, "value"),
                   DCC.Object(JSON, "description")  is JObject description  ? RichContent.Parse(description) : null,
                   DCC.Flag  (JSON, "inValidityRange"),
                   DCC.Flag  (JSON, "traceable"),
                   DCC.Object(JSON, "linkedReport") is JObject linkedReport ? Parse(linkedReport)            : null,
                   DCC.Text  (JSON, "id"),
                   DCC.Text  (JSON, "refType")
               );

        /// <summary>
        /// Return a JSON representation of this reference.
        /// </summary>
        public override JObject ToJSON()
        {

            var json = new JObject();

            DCC.AddIfSet(json, "referral",         Referral);
            DCC.AddIfSet(json, "referralID",       ReferralID);
            DCC.AddIfSet(json, "procedure",        Procedure);
            DCC.AddIfSet(json, "value",            Value);
            DCC.AddIfSet(json, "description",      Description);
            DCC.AddIfSet(json, "inValidityRange",  InValidityRange);
            DCC.AddIfSet(json, "traceable",        Traceable);
            DCC.AddIfSet(json, "linkedReport",     LinkedReport);

            return WithIdentification(json);

        }

    }

}
