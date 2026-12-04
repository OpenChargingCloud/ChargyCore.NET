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

using System.Globalization;

using Newtonsoft.Json.Linq;

using org.GraphDefined.Vanaheimr.Aegir;
using org.GraphDefined.Vanaheimr.Illias;

#endregion

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// A pointer to the live charge transparency data of a charging station,
    /// as encoded in the QR code on the station itself.
    ///
    /// It describes one charging session that is still running, where a charge
    /// transparency record is a collection of finished ones, and it tells an
    /// application where to subscribe while that session lasts. It may carry the
    /// signed meter values read so far as well — see
    /// <see cref="IO.ContentFormatDetector.TryToParseLiveLinkMeterValues"/>,
    /// which turns them into an ordinary charge transparency record — but it
    /// does not thereby become one.
    /// </summary>
    /// <param name="Created">An optional timestamp of when this live link was created.</param>
    /// <param name="Description">An optional multi-language description.</param>
    /// <param name="ImageURLs">Optional URLs of images or logos.</param>
    /// <param name="GeoLocation">An optional geographical location of the charging station.</param>
    /// <param name="Connector">An optional technical description of the connector.</param>
    /// <param name="LiveTransports">The transports carrying the live data.</param>
    /// <param name="Signatures">Optional signatures over this live link.</param>
    /// <param name="OriginalJSON">The document this live link was read from, when it was read from one.</param>
    public class ChargeTransparencyLiveLink(String?                     Created         = null,
                                            I18NString?                 Description     = null,
                                            IEnumerable<String>?        ImageURLs       = null,
                                            GeoCoordinate?              GeoLocation     = null,
                                            LiveLinkConnector?          Connector       = null,
                                            IEnumerable<Transport>?     LiveTransports  = null,
                                            IEnumerable<Signature>?     Signatures      = null,
                                            JObject?                    OriginalJSON    = null)
    {

        #region Data

        /// <summary>
        /// The JSON-LD context that marks a JSON object as a charge transparency live link.
        /// </summary>
        public const String JSONLDContext = "https://open.charging.cloud/contexts/chargeTransparency/live/link/1.0";

        #endregion

        #region Properties

        /// <summary>
        /// An optional timestamp of when this live link was created.
        /// </summary>
        public String?                     Created           { get; } = Created;

        /// <summary>
        /// An optional multi-language description.
        /// </summary>
        public I18NString?                 Description       { get; } = Description;

        /// <summary>
        /// Optional URLs of images or logos.
        /// </summary>
        public IReadOnlyList<String>       ImageURLs         { get; } = ImageURLs?.     ToArray() ?? [];

        /// <summary>
        /// An optional geographical location of the charging station.
        /// </summary>
        public GeoCoordinate?              GeoLocation       { get; } = GeoLocation;

        /// <summary>
        /// An optional technical description of the connector.
        /// </summary>
        public LiveLinkConnector?          Connector         { get; } = Connector;

        /// <summary>
        /// The transports carrying the live data.
        /// </summary>
        public IReadOnlyList<Transport>    LiveTransports    { get; } = LiveTransports?.ToArray() ?? [];

        /// <summary>
        /// Optional signatures over this live link.
        /// </summary>
        public IReadOnlyList<Signature>    Signatures        { get; } = Signatures?.    ToArray() ?? [];

        /// <summary>
        /// The document this live link was read from, when it was read from one.
        ///
        /// A live link is an open document: everything this reader does not model
        /// — the charging station, its operator, the energy meter, the signed
        /// meter values — arrives alongside what it does, and the newer fixtures
        /// are signed over the whole of it. A reader that re-assembled the
        /// document from its own model would drop those parts and with them the
        /// bytes any such signature covers, so the original is kept and written
        /// back unchanged.
        ///
        /// This is the object <see cref="TryParse"/> was handed rather than a
        /// copy of it, so that recognising a document does not cost a clone of
        /// it. <see cref="ToJSON"/> clones before returning.
        /// </summary>
        public JObject?                    OriginalJSON      { get; } = OriginalJSON;

        /// <summary>
        /// How the signatures over this whole document came out, when the
        /// document was read through the content format detector.
        ///
        /// Kept here rather than written into the document: the signatures cover
        /// every property but their own, and <see cref="ToJSON"/> hands back the
        /// document as it was signed.
        /// </summary>
        public Crypto.DocumentSignaturesResult?  SignatureVerification    { get; internal set; }

        /// <summary>
        /// Non-fatal findings about this document, e.g. that it is unsigned or
        /// that a signature did not verify. None of them make it unusable.
        /// </summary>
        public IReadOnlyList<Warning>      Warnings
            => warnings;

        /// <summary>
        /// The electric vehicle identity, measuring points and keys (CTR-EV), as written.
        /// </summary>
        public JObject?                    ElectricVehicle
            => OriginalJSON?["electricVehicle"] as JObject;

        /// <summary>
        /// The clock comparison series between the EV clock and the station
        /// and meter clocks (CTR-EV), as written.
        /// </summary>
        public JArray?                     ClockComparisons
            => OriginalJSON?["clockComparisons"] as JArray;

        /// <summary>
        /// The EV-side measurement series (CTR-EV), as written.
        /// </summary>
        public JArray?                     EVMeasurements
            => OriginalJSON?["evMeasurements"] as JArray;

        /// <summary>
        /// The digitally signed EV confirmations (CTR-EV), as written.
        /// </summary>
        public JArray?                     EVConfirmations
            => OriginalJSON?["evConfirmations"] as JArray;

        /// <summary>
        /// The bidirectional scheduled signed meter reading requests (CTR-EV), as written.
        /// </summary>
        public JArray?                     ScheduledReadingRequests
            => OriginalJSON?["scheduledReadingRequests"] as JArray;

        #endregion

        #region Data (private)

        private readonly List<Warning> warnings = [];

        #endregion

        #region (internal) AddWarning(Warning)

        /// <summary>
        /// Add a non-fatal finding about this document.
        /// </summary>
        /// <param name="Warning">A warning.</param>
        internal ChargeTransparencyLiveLink AddWarning(Warning Warning)
        {
            warnings.Add(Warning);
            return this;
        }

        #endregion


        #region (static) IsAChargeTransparencyLiveLink(JSON)

        /// <summary>
        /// Whether the given JSON is a charge transparency live link.
        ///
        /// A live link is recognised by its context and by the two properties
        /// every one of them has: when it was created, and where its updates can
        /// be fetched. Nothing optional decides it. A malformed optional field —
        /// a broken transport most of all — must not turn the document into an
        /// unrecognised one that then fails as an "unknown format"; it is dropped
        /// where it is read, and the rest of the document stays usable. That is
        /// upstream 0.15.0, and it reverses what this reader did before, which
        /// refused the whole document over one transport it could not read.
        /// </summary>
        /// <param name="JSON">A JSON object.</param>
        public static Boolean IsAChargeTransparencyLiveLink(JObject JSON)

            // Deliberately the same code path as reading one: a predicate that
            // says yes where the reader says no would send an application off to
            // fetch data through a document nobody could read.
            => TryParse(JSON, out _);

        #endregion

        #region (static) TryParse(JSON, out ChargeTransparencyLiveLink)

        /// <summary>
        /// Try to parse the given JSON as a charge transparency live link.
        /// </summary>
        /// <param name="JSON">A JSON representation of a charge transparency live link.</param>
        /// <param name="ChargeTransparencyLiveLink">The parsed charge transparency live link.</param>
        public static Boolean TryParse(JObject JSON, out ChargeTransparencyLiveLink? ChargeTransparencyLiveLink)
        {

            ChargeTransparencyLiveLink = null;

            #region The context, alone or in a list naming it among extensions

            var isLiveLink = JSON["@context"] switch {
                                 JValue { Type: JTokenType.String } context  => context.Value<String>() == JSONLDContext,
                                 JArray contexts                              => contexts.All(context => context.Type == JTokenType.String) &&
                                                                                 contexts.Any(context => context.Value<String>() == JSONLDContext),
                                 _                                            => false
                             };

            if (!isLiveLink)
                return false;

            #endregion

            #region When the link was created, which every one of them says

            // Reading a document no longer fills in a missing timestamp: it would
            // record when the document was read, and in a legally relevant
            // document that is not what "created" means.
            String? created;

            switch (JSON["created"]?.Type)
            {

                case JTokenType.String:
                    created = JSON["created"]!.Value<String>();
                    break;

                // A JSON reader that turns timestamps into dates of its own
                // accord — which is the default of Newtonsoft — must not cost the
                // caller their live link. The instant survives; only its spelling
                // becomes the one Chargy writes.
                case JTokenType.Date:
                    // A JSON date arrives as a DateTime or as a DateTimeOffset,
                    // depending on whether the text carried an offset.
                    created = (JSON["created"] is JValue { Value: DateTimeOffset offset }
                                   ? offset
                                   : new DateTimeOffset(JSON["created"]!.Value<DateTime>().ToUniversalTime(), TimeSpan.Zero)).
                              ToUniversalTime().
                              ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
                    break;

                default:
                    return false;

            }

            #endregion

            #region How to reach it, which every one of them says too

            if (JSON["liveTransports"] is not JArray transportArray)
                return false;

            // A transport that does not hold up is dropped, and the others are
            // kept: the document is still a live link with working addresses.
            var liveTransports = new List<Transport>();

            foreach (var transportJSON in transportArray)
                if (transportJSON is JObject transportObject &&
                    Transport.TryParse(transportObject, out var transport))
                {
                    liveTransports.Add(transport!);
                }

            #endregion

            #region Everything optional, read where it holds up and dropped where it does not

            var description = JSON["description"] is JObject descriptionJSON
                                  ? I18NString.Parse(descriptionJSON)
                                  : null;

            var imageURLs   = JSON["imageURLs"] is JArray imageURLArray
                                  ? imageURLArray.Where (imageURL => imageURL.Type == JTokenType.String).
                                                  Select(imageURL => imageURL.Value<String>()!)
                                  : null;

            // Upstream 3a2d3ad moved the position onto the charging station and
            // 0.15.0 dropped it from the top level of the format; a document
            // that still states it there is read, the station is asked otherwise.
            var geoLocation = (JSON["geoLocation"] is JObject geoLocationJSON
                                   ? GeoCoordinate.TryParse(geoLocationJSON)
                                   : null) ??
                              (JSON["chargingStation"]?["geoLocation"] is JObject stationLocation
                                   ? GeoCoordinate.TryParse(stationLocation)
                                   : null);

            // The connector moved below the EVSE below the charging station the
            // same way.
            LiveLinkConnector? connector = null;

            if (JSON["connector"] is JObject connectorJSON)
                LiveLinkConnector.TryParse(connectorJSON, out connector);

            if (connector is null &&
                JSON["chargingStation"]?["EVSE"]?["connector"] is JObject evseConnector)
            {
                LiveLinkConnector.TryParse(evseConnector, out connector);
            }

            var signatures  = new List<Signature>();

            if (JSON["signatures"] is JArray signatureArray)
                foreach (var signatureJSON in signatureArray.OfType<JObject>())
                    if (Signature.TryParse(signatureJSON, out var signature))
                        signatures.Add(signature!);

            #endregion

            ChargeTransparencyLiveLink = new ChargeTransparencyLiveLink(
                                             created,
                                             description,
                                             imageURLs,
                                             geoLocation,
                                             connector,
                                             liveTransports,
                                             signatures,
                                             JSON
                                         );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this charge transparency live link.
        /// </summary>
        public JObject ToJSON()
        {

            #region A link that was read is written back as it arrived

            // Everything this reader does not model would be lost otherwise, and
            // the signatures a live link may carry are taken over the whole
            // document. The one property that may have changed on the way in is
            // the creation timestamp, and only when a JSON reader had turned it
            // into a date token: that is rewritten the way Chargy spells one.
            if (OriginalJSON is not null)
            {

                var document = (JObject) OriginalJSON.DeepClone();

                if (Created is not null)
                    document["created"] = Created;

                return document;

            }

            #endregion

            var json = new JObject(
                           new JProperty("@context", JSONLDContext)
                       );

            if (Created is not null)
                json.Add(new JProperty("created",         Created));

            if (Description.IsNotNullOrEmpty())
                json.Add(new JProperty("description",     Description.ToJSON()));

            if (ImageURLs. Count > 0)
                json.Add(new JProperty("imageURLs",       new JArray(ImageURLs)));

            if (GeoLocation.HasValue)
                json.Add(new JProperty("geoLocation",     GeoLocation.Value.ToJSON()));

            if (Connector is not null)
                json.Add(new JProperty("connector",       Connector.ToJSON()));

            if (LiveTransports.Count > 0)
                json.Add(new JProperty("liveTransports",  new JArray(LiveTransports.Select(transport => transport.ToJSON()))));

            if (Signatures.Count > 0)
                json.Add(new JProperty("signatures",      new JArray(Signatures.Select(signature => signature.ToJSON()))));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this charge transparency live link.
        /// </summary>
        public override String ToString()

            => $"{LiveTransports.Count} transport(s)";

        #endregion


    }

}
