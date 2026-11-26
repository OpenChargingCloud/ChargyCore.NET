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
    /// A legally relevant event that happened during a charging session, e.g. a
    /// clock adjustment or a firmware update.
    ///
    /// Under the German Calibration Law these events are part of the evidence:
    /// an EV driver has to be able to see that the meter's clock was corrected
    /// mid-session, because it changes how the timestamps are to be read.
    /// </summary>
    /// <param name="Timestamp">When the event happened.</param>
    /// <param name="Context">An optional JSON-LD context.</param>
    /// <param name="Code">An optional machine-readable event code.</param>
    /// <param name="Data">Optional structured event data.</param>
    /// <param name="Text">An optional multi-language description.</param>
    /// <param name="Signatures">Optional signatures over this log message.</param>
    public class LegallyRelevantLogMessage(String                   Timestamp,
                                           IEnumerable<String>?     Context     = null,
                                           String?                  Code        = null,
                                           JObject?                 Data        = null,
                                           I18NString?              Text        = null,
                                           IEnumerable<Signature>?  Signatures  = null)
    {

        #region Properties

        /// <summary>
        /// When the event happened.
        /// </summary>
        public String                    Timestamp        { get; } = Timestamp;

        /// <summary>
        /// An optional JSON-LD context.
        /// </summary>
        public IReadOnlyList<String>     JSONLDContext    { get; } = Context?.   ToArray() ?? [];

        /// <summary>
        /// An optional machine-readable event code.
        /// </summary>
        public String?                   Code             { get; } = Code;

        /// <summary>
        /// Optional structured event data.
        /// </summary>
        public JObject?                  Data             { get; } = Data;

        /// <summary>
        /// An optional multi-language description.
        /// </summary>
        public I18NString?               Text             { get; } = Text;

        /// <summary>
        /// Optional signatures over this log message.
        /// </summary>
        public IReadOnlyList<Signature>  Signatures       { get; } = Signatures?.ToArray() ?? [];

        #endregion


        #region (static) TryParse(JSON, out LegallyRelevantLogMessage)

        /// <summary>
        /// Try to parse the given JSON as a legally relevant log message.
        /// </summary>
        /// <param name="JSON">A JSON representation of a legally relevant log message.</param>
        /// <param name="LegallyRelevantLogMessage">The parsed legally relevant log message.</param>
        public static Boolean TryParse(JObject JSON, out LegallyRelevantLogMessage? LegallyRelevantLogMessage)
        {

            LegallyRelevantLogMessage = null;

            var timestamp = JSON["timestamp"]?.Value<String>();

            if (timestamp is null)
                return false;

            var signatures = new List<Signature>();

            if (JSON["signatures"] is JArray signatureArray)
                foreach (var signatureJSON in signatureArray.OfType<JObject>())
                    if (Signature.TryParse(signatureJSON, out var signature))
                        signatures.Add(signature!);

            LegallyRelevantLogMessage = new LegallyRelevantLogMessage(
                                            timestamp,
                                            PublicKey.ParseContext(JSON["@context"]),
                                            JSON["code"]?.Value<String>(),
                                            JSON["data"] as JObject,
                                            JSON["text"] is JObject textJSON
                                                ? I18NString.Parse(textJSON)
                                                : null,
                                            signatures
                                        );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this legally relevant log message.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject();

            if (JSONLDContext.Count == 1)
                json.Add(new JProperty("@context",    JSONLDContext[0]));

            else if (JSONLDContext.Count > 1)
                json.Add(new JProperty("@context",    new JArray(JSONLDContext)));

            json.Add(new JProperty("timestamp",       Timestamp));

            if (Code is not null)
                json.Add(new JProperty("code",        Code));

            if (Data is not null)
                json.Add(new JProperty("data",        Data));

            if (Text.IsNotNullOrEmpty())
                json.Add(new JProperty("text",        Text.ToJSON()));

            if (Signatures.Count > 0)
                json.Add(new JProperty("signatures",  new JArray(Signatures.Select(signature => signature.ToJSON()))));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this legally relevant log message.
        /// </summary>
        public override String ToString()

            => $"{Timestamp}: {Code ?? Text?.FirstText() ?? "<no code>"}";

        #endregion


    }

}
