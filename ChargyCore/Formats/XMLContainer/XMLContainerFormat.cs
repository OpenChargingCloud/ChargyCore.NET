/*
 * Copyright (c) 2018-2027 GraphDefined GmbH <achim.friedland@graphdefined.com>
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

using System.Buffers.Binary;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;

using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.IO;
using cloud.charging.open.chargy.Formats.EMH;

#endregion

namespace cloud.charging.open.chargy.Formats.XMLContainer
{

    /// <summary>
    /// The EDL XML container: a namespace-free list of signed meter values, each
    /// carrying the public key, the signature and the complete 320 byte message an
    /// EDL meter signed (ChargyCore.TS d83e637).
    ///
    /// Only the documented EDL envelope is decoded. The public key, the signature
    /// and the message are binary and are never round-tripped through text; a
    /// permissive decoder that ignores trailing or non-canonical characters would
    /// let two different files show the same values. Every reading must belong to
    /// the same meter, key, OBIS code, scale, authorization and start, and at
    /// least two are needed for a session. The decoded readings are not trusted:
    /// EMHCrypt01 verifies every reconstructed 320 byte message in the normal
    /// session verification step.
    /// </summary>
    /// <param name="I18N">The dictionary used to describe what went wrong.</param>
    public class XMLContainerFormat(I18NDictionary I18N) : IXMLChargeTransparencyFormat
    {

        #region Data

        private readonly I18NDictionary i18n = I18N;

        private const Int32 PublicKeyLength  =  48;
        private const Int32 SignatureLength  =  50;
        private const Int32 MessageLength    = 320;

        #endregion

        #region Properties

        /// <summary>
        /// The name of the data format.
        /// </summary>
        public String Name
            => "XML container";

        #endregion


        #region TryParseXML(Document)

        /// <summary>
        /// Try to read a charge transparency record from an EDL XML container.
        /// </summary>
        /// <param name="Document">An XML document.</param>
        public Object TryParseXML(XDocument Document)
        {

            try
            {

                var root = Document.Root;

                if (Document.DocumentType is not null ||
                    root is null                      ||
                    root.Name.NamespaceName != ""     ||
                    root.Name.LocalName     != "signedMeterValues")
                {
                    throw new FormatException("Expected a namespace-free EDL container");
                }

                var readings  = Elements(root).Select(Reading).ToArray();

                if (readings.Length < 2)
                    throw new FormatException("Incomplete or mixed EDL session");

                var first     = readings[0];
                var last      = readings[^1];

                if (readings.Any(item => item.Key           != first.Key           ||
                                         item.Meter         != first.Meter         ||
                                         item.OBIS          != first.OBIS          ||
                                         item.Scale         != first.Scale         ||
                                         item.Authorization != first.Authorization ||
                                         item.Start         != first.Start))
                {
                    throw new FormatException("Incomplete or mixed EDL session");
                }

                var id = first.Meter + "/" + first.PaginationId + "/" + last.PaginationId;

                var json = new JObject(
                               new JProperty("@id",       id),
                               new JProperty("@context",  "https://open.charging.cloud/contexts/CTR+json"),
                               new JProperty("certainty", 1),
                               new JProperty("chargingSessions", new JArray(
                                   new JObject(
                                       new JProperty("@id",                 id),
                                       new JProperty("@context",            EMHCrypt01.EDLXMLSessionContext),
                                       new JProperty("begin",               first.Timestamp),
                                       new JProperty("end",                 last. Timestamp),
                                       new JProperty("authorizationStart",  new JObject(
                                           new JProperty("@id",        first.Authorization),
                                           new JProperty("timestamp",  first.Start)
                                       )),
                                       new JProperty("measurements",        new JArray(
                                           new JObject(
                                               new JProperty("energyMeterId",  first.Meter),
                                               new JProperty("obis",           first.OBIS),
                                               new JProperty("name",           ChargyLib.OBIS2MeasurementName(first.OBIS)),
                                               new JProperty("unit",           "Wh"),
                                               new JProperty("unitEncoded",    30),
                                               new JProperty("scale",          first.Scale),
                                               new JProperty("values",         new JArray(readings.Select(item => item.Value)))
                                           )
                                       ))
                                   )
                               ))
                           );

                if (ChargeTransparencyRecord.TryParse(json, out var record) && record is not null)
                {

                    // The container names no charging station. Added as an object,
                    // because a station read from JSON needs an identification.
                    record.AddChargingStation(
                        new ChargingStation(
                            "",
                            EnergyMeters: [
                                new EnergyMeter(
                                    first.Meter,
                                    PublicKeys: [
                                        new PublicKey(
                                            "04" + first.Key,
                                            new OIDInfo("secp192r1"),
                                            Format:    "SEC1",
                                            Encoding:  "hex"
                                        )
                                    ]
                                )
                            ]
                        )
                    );

                    return record;

                }

                throw new FormatException("Invalid EDL charge transparency record");

            }
            catch (Exception)
            {
                return new SessionCryptoResult(
                           SessionVerificationResult.InvalidSessionFormat,
                           i18n.GetMultilanguageText("UnknownOrInvalidChargingSessionFormat"),
                           Certainty: 0
                       );
            }

        }

        #endregion


        #region (private) EDLReading

        private sealed record EDLReading(String   Key,
                                         String   Meter,
                                         String   OBIS,
                                         Int32    Scale,
                                         String   Authorization,
                                         String   Start,
                                         String   Timestamp,
                                         String   PaginationId,
                                         JObject  Value);

        #endregion

        #region (private, static) Reading   (Element)

        /// <summary>
        /// Decode one signed meter value of the EDL profile.
        /// </summary>
        private static EDLReading Reading(XElement Element)
        {

            var fields = Elements(Element);

            if (Element.Name.LocalName != "signedMeterValue" ||
                fields.Count           != 5                  ||
                Field(fields, "signatureMethod").Value.Trim() != "ECDSA192SHA256" ||
                Field(fields, "encodingMethod"). Value.Trim() != "EDL")
            {
                throw new FormatException("Unsupported EDL profile");
            }

            var key        = Convert.ToHexStringLower(Binary(fields, "publicKey",           PublicKeyLength));
            var signature  =                          Binary(fields, "meterValueSignature", SignatureLength);
            var bytes      =                          Binary(fields, "encodedMeterValue",   MessageLength);

            String Hex(Int32 Begin, Int32 End)
                => Convert.ToHexStringLower(bytes, Begin, End - Begin);

            if (bytes[29] != 30                                     ||
                bytes.AsSpan(173).ContainsAnyExcept((Byte) 0)       ||
                Convert.ToHexStringLower(signature, 48, 2) != Hex(39, 41))
            {
                throw new FormatException("Unsupported EDL unit, padding or logbook index");
            }

            var timestamp     = Timestamp(bytes, 10);
            var paginationId  = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(19)).ToString("x8", CultureInfo.InvariantCulture);

            var value = new JObject(
                            new JProperty("timestamp",     timestamp),
                            new JProperty("value",         BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(31)).ToString(CultureInfo.InvariantCulture)),
                            new JProperty("statusMeter",   Hex(14, 15)),
                            // ChargyCore.TS reads the status word under this name.
                            new JProperty("infoStatus",    Hex(14, 15)),
                            new JProperty("secondsIndex",  BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(15))),
                            new JProperty("paginationId",  paginationId),
                            new JProperty("logBookIndex",  Hex(39, 41)),
                            new JProperty("signatures",    new JArray(
                                new JObject(
                                    new JProperty("r", Convert.ToHexStringLower(signature,  0, 24)),
                                    new JProperty("s", Convert.ToHexStringLower(signature, 24, 24))
                                )
                            ))
                        );

            return new EDLReading(
                       key,
                       Hex(0, 10),
                       ChargyLib.ParseOBIS(Hex(23, 29)),
                       (SByte) bytes[30],
                       Hex(41, 169),
                       Timestamp(bytes, 169),
                       timestamp,
                       paginationId,
                       value
                   );

        }

        #endregion

        #region (private, static) Elements  (Parent)

        /// <summary>
        /// The child elements of the given element. Namespaced children and text
        /// beside them make the structure ambiguous and are refused.
        /// </summary>
        private static List<XElement> Elements(XElement Parent)
        {

            var children = Parent.Elements().ToList();

            if (children.Any(child => child.Name.NamespaceName != "") ||
                Parent.Nodes().OfType<XText>().Any(text => text.Value.Trim() != ""))
            {
                throw new FormatException("Ambiguous XML structure");
            }

            return children;

        }

        #endregion

        #region (private, static) Field     (Children, Name)

        /// <summary>
        /// The first child of the given name, which must be a single text field.
        /// </summary>
        private static XElement Field(IEnumerable<XElement>  Children,
                                      String                 Name)
        {

            var child = Children.FirstOrDefault(entry => entry.Name.LocalName == Name);

            if (child is null || child.HasElements)
                throw new FormatException("Expected a single text field");

            return child;

        }

        #endregion

        #region (private, static) Binary    (Children, Name, Length)

        /// <summary>
        /// The public key, the signature and the signed message are binary. They are
        /// accepted only in their canonical hex or base64 form and with their exact length.
        /// </summary>
        private static Byte[] Binary(IEnumerable<XElement>  Children,
                                     String                 Name,
                                     Int32                  Length)
        {

            var node      = Field(Children, Name);
            var encoding  = node.Attribute("encoding")?.Value.Trim().ToLowerInvariant();
            var text      = new String(node.Value.Where(c => c is not (' ' or '\t' or '\r' or '\n')).ToArray());

            var bytes     = encoding switch {
                                "hex"    => Convert.FromHexString   (text),
                                "base64" => Convert.FromBase64String(text),
                                _        => throw new FormatException("Unsupported EDL encoding")
                            };

            var canonical = encoding == "hex"
                                ? Convert.ToHexStringLower(bytes) == text.ToLowerInvariant()
                                : Convert.ToBase64String  (bytes) == text;

            if (bytes.Length != Length || !canonical)
                throw new FormatException("Non-canonical EDL field");

            return bytes;

        }

        #endregion

        #region (private, static) Timestamp (Data, Offset)

        /// <summary>
        /// EDL supplies a wall-clock count without a zone. An explicit zero offset
        /// keeps the projection lossless; it is not trusted UTC evidence.
        /// </summary>
        private static String Timestamp(Byte[]  Data,
                                        Int32   Offset)

            => DateTimeOffset.FromUnixTimeSeconds(BinaryPrimitives.ReadUInt32LittleEndian(Data.AsSpan(Offset))).
                              ToString("yyyy-MM-dd'T'HH:mm:ss.fff'+00:00'", CultureInfo.InvariantCulture);

        #endregion

    }

}
