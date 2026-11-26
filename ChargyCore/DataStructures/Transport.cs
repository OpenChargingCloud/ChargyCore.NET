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
    /// One way of reaching the live data of a charging station.
    /// </summary>
    /// <param name="Type">How this transport delivers its data.</param>
    /// <param name="URL">An optional single endpoint, for a transport built in code.</param>
    /// <param name="URLs">Optional endpoints, when there is more than one.</param>
    /// <param name="TOTP">An optional TOTP configuration.</param>
    /// <param name="Refresh">How often to ask for the document again; HTTPS only.</param>
    /// <param name="CustomHeaders">Optional HTTP headers to send with every request to this transport.</param>
    public class Transport(TransportType                                    Type,
                           String?                                          URL            = null,
                           IEnumerable<TransportURL>?                       URLs           = null,
                           TOTPConfig?                                      TOTP           = null,
                           TimeSpan?                                        Refresh        = null,
                           IEnumerable<KeyValuePair<String, CustomHeaderValue>>?  CustomHeaders  = null)
    {

        #region Data

        /// <summary>
        /// How often an HTTPS transport is asked again when the document does not
        /// say. A charging session that is still running changes every few
        /// seconds, so "it did not say" means "the usual period", not "never ask
        /// again" — upstream's defaultRefreshSeconds since 0.14.4.
        /// </summary>
        public static readonly TimeSpan DefaultRefresh = TimeSpan.FromSeconds(10);

        #endregion

        #region Properties

        /// <summary>
        /// How this transport delivers its data.
        /// </summary>
        public TransportType                 Type       { get; } = Type;

        /// <summary>
        /// An optional single endpoint, for a transport built in code.
        ///
        /// The format names endpoints in "urls" and only there — the singular
        /// "url" was the older spelling and upstream 0.15.0 stopped reading it —
        /// so a document never sets this, and <see cref="ToJSON"/> writes it as
        /// the first entry of "urls".
        /// </summary>
        public String?                       URL        { get; } = URL;

        /// <summary>
        /// Optional endpoints, when there is more than one.
        /// </summary>
        public IReadOnlyList<TransportURL>   URLs       { get; } = URLs?.ToArray() ?? [];

        /// <summary>
        /// An optional TOTP configuration.
        /// </summary>
        public TOTPConfig?                   TOTP       { get; } = TOTP;

        /// <summary>
        /// Additional HTTP headers to send with every request to this transport,
        /// by header name — an API key or a tenant selector its endpoint expects.
        ///
        /// Every transport can carry them: an HTTPS poll, the opening request of
        /// a server-sent event stream and the handshake of a WebSocket are all
        /// HTTP requests. They belong to the transport that states them and are
        /// sent to its endpoints alone.
        /// </summary>
        public IReadOnlyDictionary<String, CustomHeaderValue>  CustomHeaders    { get; } = CustomHeaders?.ToDictionary() ?? [];

        /// <summary>
        /// How often to ask for the document again.
        ///
        /// A live link points at a charging session that is still running, so the
        /// document goes stale by itself and something has to say how often to
        /// fetch it again. This belongs to HTTPS alone: a WebSocket or a
        /// server-sent event stream delivers a new document when there is one,
        /// and if either ever needs a period of its own it will mean something
        /// else than asking again.
        /// </summary>
        public TimeSpan?                     Refresh    { get; } = Refresh;

        #endregion


        #region (static) TryParse(JSON, out Transport)

        /// <summary>
        /// Try to parse the given JSON as a live link transport.
        /// </summary>
        /// <param name="JSON">A JSON representation of a live link transport.</param>
        /// <param name="Transport">The parsed live link transport.</param>
        public static Boolean TryParse(JObject JSON, out Transport? Transport)
        {

            Transport = null;

            if (!TransportTypeExtensions.TryParse(JSON["type"]?.Value<String>() ?? "", out var type))
                return false;

            var urls = new List<TransportURL>();

            if (JSON["urls"] is JToken urlsJSON)
            {

                if (urlsJSON is not JArray urlArray)
                    return false;

                foreach (var urlJSON in urlArray)
                    if (TransportURL.TryParse(urlJSON, out var transportURL))
                        urls.Add(transportURL!);
                    else
                        return false;

            }

            TOTPConfig? totp = null;

            if (JSON["totp"] is JToken totpJSON &&
               (totpJSON is not JObject totpObject ||
                !TOTPConfig.TryParse(totpObject, out totp)))
            {
                return false;
            }

            #region The headers to send along

            var customHeaders = new Dictionary<String, CustomHeaderValue>();

            if (JSON["customHeaders"] is JToken customHeadersJSON)
            {

                if (customHeadersJSON is not JObject customHeadersObject)
                    return false;

                foreach (var header in customHeadersObject.Properties())
                    if (CustomHeaderValue.TryParse(header.Value, out var value))
                        customHeaders[header.Name] = value!;
                    else
                        return false;

            }

            #endregion

            #region How often to ask again

            TimeSpan? refresh = null;

            // Only HTTPS declares a refresh period, so only there is it
            // validated. On the other two it is an unknown property like any
            // other: neither checked nor a reason to reject the document.
            if (type == TransportType.HTTPS &&
                JSON["refresh"] is JToken refreshJSON)
            {

                if (refreshJSON.Type != JTokenType.Integer &&
                    refreshJSON.Type != JTokenType.Float)
                {
                    return false;
                }

                refresh = TimeSpan.FromSeconds(refreshJSON.Value<Double>());

            }

            #endregion

            // The singular "url" is not read: upstream 0.15.0 made "urls" the one
            // place a transport names its endpoints, and a transport carrying
            // only "url" is a transport with nothing to reach.
            Transport = new Transport(
                            type,
                            null,
                            urls,
                            totp,
                            refresh,
                            customHeaders
                        );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this live link transport.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(
                           new JProperty("type", Type.AsText())
                       );

            if (URL is not null || URLs.Count > 0)
                json.Add(new JProperty("urls",  new JArray(
                                                    (URL is not null ? [ new JValue(URL) ] : Array.Empty<JToken>()).
                                                    Concat(URLs.Select(url => url.ToJSON()))
                                                )));

            if (TOTP is not null)
                json.Add(new JProperty("totp",  TOTP.ToJSON()));

            if (Refresh.HasValue)
                json.Add(new JProperty("refresh",  Refresh.Value.TotalSeconds % 1 == 0
                                                       ? new JValue((Int64) Refresh.Value.TotalSeconds)
                                                       : new JValue(        Refresh.Value.TotalSeconds)));

            if (CustomHeaders.Count > 0)
                json.Add(new JProperty("customHeaders",  new JObject(
                                                             CustomHeaders.Select(header => new JProperty(header.Key, header.Value.ToJSON()))
                                                         )));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this live link transport.
        /// </summary>
        public override String ToString()

            => $"{Type.AsText()}: {URL ?? (URLs.Count > 0 ? URLs[0].URL : "<no URL>")}";

        #endregion


    }

}
