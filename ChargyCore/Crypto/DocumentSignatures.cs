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

using System.Security.Cryptography;

using Newtonsoft.Json.Linq;

using org.GraphDefined.Vanaheimr.Illias;

#endregion

namespace cloud.charging.open.chargy.Crypto
{

    /// <summary>
    /// Signatures over a whole JSON document, as a charge transparency live link
    /// carries them: every entry of the "signatures" array names the key that
    /// signed by its id, which properties were covered, and how the covered
    /// properties were turned into bytes.
    ///
    /// Nothing here throws at the caller. A document that is unsigned, signed by
    /// an unknown key, or signed badly is reported as such and stays usable —
    /// whether that is worth a warning or worse is the caller's decision.
    ///
    /// The port of upstream's DocumentSignatures.ts (0.14.0, 0.16.1). It differs
    /// in one direction only: a raw key is wrapped into its SubjectPublicKeyInfo
    /// for every curve and every ML-DSA parameter set this library knows, where
    /// upstream carries fixed headers for P-256, P-384, P-521, Ed25519 and Ed448.
    /// </summary>
    public static class DocumentSignatures
    {

        #region Data

        /// <summary>
        /// How a key id is derived when a document does not say: the SHA-256 over
        /// the canonical SubjectPublicKeyInfo form, hexadecimal.
        /// </summary>
        public static IReadOnlyList<String> DefaultKeyIdGeneration { get; } = [ "SubjectPublicKeyInfo", "DER", "SHA-256", "hex" ];

        /// <summary>
        /// What the signatures cover when a document does not say.
        /// </summary>
        private static readonly String[] defaultExcludedProperties  = [ "signatures" ];

        /// <summary>
        /// The only way of turning covered properties into bytes understood here:
        /// canonicalize the remaining JSON per RFC 8785 and read it as UTF-8.
        /// </summary>
        private static readonly String[] canonicalJSONEncodings     = [ "JSON", "JCS", "UTF-8" ];

        #endregion


        #region CollectDocumentPublicKeys(Document)

        /// <summary>
        /// Every public key a document lists, in the order they appear: the
        /// document's own "publicKeys", those of the charging station operator,
        /// of the charging station and of the energy meter of its EVSE, those of
        /// the grid operator, which signs the power constraints it sends rather
        /// than the document carrying them, those of the electric vehicle, and
        /// finally those of every entry of "electricVehicles",
        /// "chargingStations" and "chargingStationOperators", their EVSEs and
        /// the energy meters of those (CTR-EV, upstream c5cd6df).
        ///
        /// Every key remembers where it was found, its explicit "@id", its
        /// "subject" and its "certificateRole", because a CTR-EV signature names
        /// its key by that id, and a conflict between two keys claiming the same
        /// id has to be reported with both places.
        ///
        /// A key that does not carry the three things needed to use it — an
        /// algorithm, an encodings pipeline and a value — is skipped rather than
        /// guessed at.
        /// </summary>
        /// <param name="Document">A JSON document.</param>
        public static IReadOnlyList<DocumentPublicKey> CollectDocumentPublicKeys(JObject Document)
        {

            var publicKeys = new List<DocumentPublicKey>();

            void CollectFrom(JToken? Candidates, String Path)
            {

                if (Candidates is not JArray candidates)
                    return;

                var index = -1;

                foreach (var candidate in candidates)
                {

                    index++;

                    if (candidate is not JObject entry)
                        continue;

                    var id               = AsString     (entry["@id"]);
                    var certificateRole  = AsString     (entry["certificateRole"]);
                    var algorithm        = AsString     (entry["algorithm"]);
                    var value            = AsString     (entry["value"]);
                    var encodings        = AsStringArray(entry["encodings"]);
                    var keyUsage         = AsStringArray(entry["keyUsage"]) ?? [];

                    if (algorithm is null || algorithm.Length == 0 ||
                        value     is null || value.    Length == 0 ||
                        encodings is null || encodings.Length == 0)
                    {
                        continue;
                    }

                    publicKeys.Add(new DocumentPublicKey(algorithm, encodings, value, keyUsage) {
                                       Source           = $"{Path}[{index}]",
                                       Subject          = AsString(entry["subject"]),
                                       Id               = id              is not null && id.             Length > 0 ? id              : null,
                                       CertificateRole  = certificateRole is not null && certificateRole.Length > 0 ? certificateRole : null
                                   });

                }

            }

            void CollectFromEntities(JToken? Entities, String Path)
            {

                if (Entities is not JArray entities)
                    return;

                var index = -1;

                foreach (var entity in entities)
                {

                    index++;

                    if (entity is not JObject entityJSON)
                        continue;

                    var entityPath = $"{Path}[{index}]";

                    CollectFrom(entityJSON["publicKeys"], entityPath + ".publicKeys");

                    if (entityJSON["EVSEs"] is not JArray evses)
                        continue;

                    var evseIndex = -1;

                    foreach (var evse in evses)
                    {
                        evseIndex++;
                        var evsePath = $"{entityPath}.EVSEs[{evseIndex}]";
                        CollectFrom((evse as JObject)?["publicKeys"],                                evsePath + ".publicKeys");
                        CollectFrom(((evse as JObject)?["energyMeter"] as JObject)?["publicKeys"],   evsePath + ".energyMeter.publicKeys");
                    }

                }

            }

            var chargingStation = Document["chargingStation"] as JObject;

            CollectFrom        (Document["publicKeys"],                                                             "publicKeys");
            CollectFrom        ((Document["chargingStationOperator"] as JObject)?["publicKeys"],                    "chargingStationOperator.publicKeys");
            CollectFrom        (chargingStation?["publicKeys"],                                                     "chargingStation.publicKeys");
            CollectFrom        (((chargingStation?["EVSE"] as JObject)?["energyMeter"] as JObject)?["publicKeys"],  "chargingStation.EVSE.energyMeter.publicKeys");
            CollectFrom        ((Document["gridOperator"]            as JObject)?["publicKeys"],                    "gridOperator.publicKeys");
            CollectFrom        ((Document["electricVehicle"]         as JObject)?["publicKeys"],                    "electricVehicle.publicKeys");
            CollectFromEntities(Document["electricVehicles"],                                                       "electricVehicles");
            CollectFromEntities(Document["chargingStations"],                                                       "chargingStations");
            CollectFromEntities(Document["chargingStationOperators"],                                               "chargingStationOperators");

            return publicKeys;

        }

        #endregion

        #region DocumentKeyFingerprint(PublicKey)

        /// <summary>
        /// The identity of the key material itself, whatever encoding a document
        /// chose for it: the SHA-256 of the raw key. Two entries with the same
        /// fingerprint are the same key; two with the same id and different
        /// fingerprints are a conflict.
        /// </summary>
        /// <param name="PublicKey">A public key.</param>
        public static String? DocumentKeyFingerprint(DocumentPublicKey PublicKey)

            => ComputeKeyId(PublicKey, [ "raw", "SHA-256", "hex" ]);

        #endregion

        #region DocumentKeyIdGeneration(Document)

        /// <summary>
        /// How a document derives the ids of its keys: its "keyIdGeneration", or
        /// the default pipeline.
        /// </summary>
        /// <param name="Document">A JSON document.</param>
        public static IReadOnlyList<String> DocumentKeyIdGeneration(JObject Document)

            => Document.Property("keyIdGeneration") is null
                   ? [ .. DefaultKeyIdGeneration ]
                   : AsStringArray(Document["keyIdGeneration"]) ?? [];

        /// <summary>Match aliases exactly. Only hexadecimal digests fold case.</summary>
        public static Boolean MatchesDocumentKey(DocumentPublicKey Key, String? Id, IReadOnlyList<String> Generation)
        {
            if (String.IsNullOrEmpty(Id))
                return false;

            Boolean Equal(String? candidate, Boolean hex)
                => candidate == Id || (hex && Id.All(Char.IsAsciiHexDigit) &&
                                       String.Equals(candidate, Id, StringComparison.OrdinalIgnoreCase));

            return Equal(Key.Id, Id.Length >= 64) ||
                   Equal(ComputeKeyId(Key, Generation), Generation.LastOrDefault() == "hex");
        }

        #endregion

        #region VerifyDocumentSignatures(Document)

        /// <summary>
        /// Verify every signature a document carries over itself.
        ///
        /// A document without signatures is reported as unsigned rather than as a
        /// failure: whether that is acceptable depends on the document, and saying
        /// so is the caller's job.
        ///
        /// The document must be the one as it was read. Verification covers every
        /// property except those the signatures exclude, so anything added to the
        /// object beforehand — a default timestamp, a verification result —
        /// changes the bytes that are verified and makes a good signature look bad.
        /// </summary>
        /// <param name="Document">A JSON document.</param>
        public static DocumentSignaturesResult VerifyDocumentSignatures(JObject Document)
        {

            if (Document["signatures"] is not JArray signatures || signatures.Count == 0)
                return new DocumentSignaturesResult(DocumentSignaturesStatus.Unsigned, []);

            return VerifySignaturesOf(
                       Document,
                       signatures,
                       CollectDocumentPublicKeys(Document),
                       DocumentKeyIdGeneration(Document)
                   );

        }

        #endregion

        #region VerifyDocumentSignaturesWithKeys(Document, PublicKeys)

        /// <summary>
        /// Verify every signature a document carries over itself, with keys the
        /// caller chose rather than those the document lists.
        ///
        /// A document that names its own keys proves only that whoever wrote it
        /// held them. Where it matters who that was — the operator a roaming
        /// network vouches for, say — the keys have to come from somewhere the
        /// document cannot reach, and the ones it lists are not looked at at all.
        /// </summary>
        /// <param name="Document">A JSON document, as it was read.</param>
        /// <param name="PublicKeys">The keys that may have signed it.</param>
        public static DocumentSignaturesResult VerifyDocumentSignaturesWithKeys(JObject                         Document,
                                                                                IEnumerable<DocumentPublicKey>  PublicKeys)
        {

            if (Document["signatures"] is not JArray signatures || signatures.Count == 0)
                return new DocumentSignaturesResult(DocumentSignaturesStatus.Unsigned, []);

            return VerifySignaturesOf(
                       Document,
                       signatures,
                       [ .. PublicKeys ],
                       DocumentKeyIdGeneration(Document)
                   );

        }

        #endregion

        #region VerifyEmbeddedSignatures(Embedded, EnclosingDocument)

        /// <summary>
        /// Verify the signatures an object inside a document carries over itself
        /// — a legally relevant log message, say, signed by the grid operator who
        /// sent it rather than by whoever assembled the document around it.
        ///
        /// The signatures sit on the object, the keys to check them and the
        /// "keyIdGeneration" belong to the enclosing document, so the two are
        /// passed separately. The object is canonicalized on its own, exactly as
        /// a document is.
        /// </summary>
        /// <param name="Embedded">The signed object.</param>
        /// <param name="EnclosingDocument">The document listing the keys.</param>
        public static DocumentSignaturesResult VerifyEmbeddedSignatures(JObject  Embedded,
                                                                        JObject  EnclosingDocument)

            => VerifyEmbeddedSignaturesWithProperty(Embedded, EnclosingDocument, "signatures");

        #endregion

        #region VerifyEmbeddedSignaturesWithProperty(Embedded, EnclosingDocument, SignaturePropertyName = "signatures", PublicKeys = null)

        /// <summary>
        /// Verify the signatures an object carries under any property name, such
        /// as "signatures" or the "stationCountersignatures" of a CTR-EV receipt,
        /// with the keys the enclosing document lists or, when given, with the
        /// keys of the caller.
        ///
        /// A countersignature covers the "signatures" of the object unless its
        /// entry explicitly excludes them: that is what makes it a signature of
        /// the signed receipt rather than of the bare data.
        /// </summary>
        /// <param name="Embedded">The signed object.</param>
        /// <param name="EnclosingDocument">The document listing the keys and its "keyIdGeneration".</param>
        /// <param name="SignaturePropertyName">The property holding the signatures.</param>
        /// <param name="PublicKeys">Optional keys of the caller, used instead of those of the document.</param>
        public static DocumentSignaturesResult VerifyEmbeddedSignaturesWithProperty(JObject                          Embedded,
                                                                                    JObject                          EnclosingDocument,
                                                                                    String                           SignaturePropertyName   = "signatures",
                                                                                    IEnumerable<DocumentPublicKey>?  PublicKeys              = null)
        {

            if (Embedded[SignaturePropertyName] is not JArray signatures || signatures.Count == 0)
                return new DocumentSignaturesResult(DocumentSignaturesStatus.Unsigned, []);

            return VerifySignaturesOf(
                       Embedded,
                       signatures,
                       PublicKeys is not null
                           ? [ .. PublicKeys ]
                           : CollectDocumentPublicKeys(EnclosingDocument),
                       DocumentKeyIdGeneration(EnclosingDocument),
                       SignaturePropertyName
                   );

        }

        #endregion

        #region ComputeCanonicalObjectHash(Value, ExcludedProperties = null)

        /// <summary>
        /// What derived verifier fields a canonical object hash leaves out by default.
        /// </summary>
        private static readonly String[] defaultHashExcludedProperties = [ "result", "errors", "warnings", "verificationResult" ];

        /// <summary>
        /// The SHA-256 of the canonical RFC 8785 (JCS) form of a JSON object, as
        /// "sha256:" followed by lowercase hex: the link of the hash chains of
        /// CTR-EV measurement values, clock-offset samples and confirmations.
        ///
        /// By default the fields a verifier derives — "result", "errors",
        /// "warnings" and "verificationResult" — are left out, while "signatures"
        /// stays in, so that the chain commits to the signed entry.
        /// </summary>
        /// <param name="Value">A JSON object.</param>
        /// <param name="ExcludedProperties">The top-level properties to leave out.</param>
        public static String ComputeCanonicalObjectHash(JObject               Value,
                                                        IEnumerable<String>?  ExcludedProperties   = null)
        {

            var excluded  = ExcludedProperties?.ToArray() ?? defaultHashExcludedProperties;

            var filtered  = new JObject(
                                Value.Properties().
                                      Where (property => !excluded.Contains(property.Name)).
                                      Select(property => new JProperty(property.Name, property.Value.DeepClone()))
                            );

            return "sha256:" + Convert.ToHexStringLower(SHA256.HashData(CanonicalJSON.ToUTF8Bytes(filtered)));

        }

        #endregion


        #region (private, static) VerifySignaturesOf(SignedObject, Signatures, PublicKeys, KeyIdGeneration, SignaturePropertyName = "signatures")

        /// <summary>
        /// What both of the above do once they know which object is signed, which
        /// keys may have signed it and how key ids are computed.
        /// </summary>
        private static DocumentSignaturesResult VerifySignaturesOf(JObject                           SignedObject,
                                                                   JArray                            Signatures,
                                                                   IReadOnlyList<DocumentPublicKey>  PublicKeys,
                                                                   IReadOnlyList<String>             KeyIdGeneration,
                                                                   String                            SignaturePropertyName   = "signatures")
        {

            var results     = Signatures.Select((signature, index) => VerifyDocumentSignature(SignedObject, signature, index, PublicKeys, KeyIdGeneration, SignaturePropertyName)).
                                         ToArray();

            var validCount  = results.Count(result => result.Status == DocumentSignatureStatus.ValidSignature);

            return new DocumentSignaturesResult(
                       validCount == 0              ? DocumentSignaturesStatus.NoneValid
                     : validCount == results.Length ? DocumentSignaturesStatus.AllValid
                     :                                DocumentSignaturesStatus.SomeValid,
                       results
                   );

        }

        #endregion

        #region VerifyDocumentSignature(SignedObject, Signature, Index, PublicKeys, KeyIdGeneration, SignaturePropertyName = "signatures")

        /// <summary>
        /// Verify one entry of a signature array over the object carrying it.
        ///
        /// The entry can never cover the array it is part of, so that array is
        /// always excluded, whatever the entry says. An entry under another name
        /// than "signatures" — a station countersignature, say — covers the
        /// "signatures" of the object unless it explicitly excludes them.
        /// </summary>
        /// <param name="SignedObject">The signed object.</param>
        /// <param name="Signature">The signature entry.</param>
        /// <param name="Index">The position of the entry within its array.</param>
        /// <param name="PublicKeys">The keys that may have signed.</param>
        /// <param name="KeyIdGeneration">How the ids of those keys are derived.</param>
        /// <param name="SignaturePropertyName">The property holding the signature array.</param>
        public static DocumentSignatureResult VerifyDocumentSignature(JObject                           SignedObject,
                                                                      JToken                            Signature,
                                                                      Int32                             Index,
                                                                      IReadOnlyList<DocumentPublicKey>  PublicKeys,
                                                                      IReadOnlyList<String>             KeyIdGeneration,
                                                                      String                            SignaturePropertyName   = "signatures")
        {

            if (Signature is not JObject entry)
                return new DocumentSignatureResult(Index, null, null, DocumentSignatureStatus.Malformed, "The signature is not a JSON object.");

            var keyId       = AsString     (entry["keyId"]);
            var algorithm   = AsString     (entry["algorithm"]);
            var value       = AsString     (entry["value"]);
            var encodings   = AsStringArray(entry["encodings"]);
            var signedData  = entry["signedData"] as JObject;

            // Set once worked out below, and a copy: the caller's document is never changed.
            List<String>? excludedProperties = null;

            // Everything the result can say about this entry, whatever happens below.
            DocumentSignatureResult Described(DocumentSignatureStatus  Status,
                                              String?                  Details = null)

                => new (Index, keyId, algorithm, Status, Details, excludedProperties);

            if (keyId     is null || keyId.    Length == 0 ||
                algorithm is null || algorithm.Length == 0 ||
                value     is null || value.    Length == 0 ||
                encodings is null || encodings.Length == 0)
            {
                return Described(DocumentSignatureStatus.Malformed, "A signature needs a keyId, an algorithm, encodings and a value.");
            }

            #region What was signed

            var signedEncodings = AsStringArray(signedData?["encodings"]) ?? canonicalJSONEncodings;

            if (!signedEncodings.SequenceEqual(canonicalJSONEncodings))
                return Described(DocumentSignatureStatus.UnsupportedAlgorithm,
                                 $"Only [ {String.Join(", ", canonicalJSONEncodings)} ] signed data is understood here.");

            // A signature under another name than "signatures" covers them unless
            // it says otherwise (CTR-EV station countersignatures, upstream c5cd6df).
            excludedProperties = (AsStringArray(signedData?["excludedProperties"]) ??
                                     (SignaturePropertyName == "signatures"
                                          ? defaultExcludedProperties
                                          : [ SignaturePropertyName ])).ToList();

            // The signature can never cover itself, so a document that forgets to
            // say so is still read the only way it could have been signed.
            if (!excludedProperties.Contains(SignaturePropertyName))
                excludedProperties.Add(SignaturePropertyName);

            Byte[] signedBytes;

            try
            {

                var covered = new JObject(
                                  SignedObject.Properties().
                                               Where (property => !excludedProperties.Contains(property.Name)).
                                               Select(property => new JProperty(property.Name, property.Value.DeepClone()))
                              );

                signedBytes = CanonicalJSON.ToUTF8Bytes(covered);

            }
            catch (Exception exception)
            {
                return Described(DocumentSignatureStatus.Malformed, $"The signed properties could not be canonicalized: {exception.Message}");
            }

            #endregion

            #region With which key

            var suiteName = SuiteName(algorithm);

            if (suiteName is null)
                return Described(DocumentSignatureStatus.UnsupportedAlgorithm, $"Unsupported signature algorithm: {algorithm}");

            var candidates = PublicKeys.Where(key => MatchesDocumentKey(key, keyId, KeyIdGeneration)).ToArray();
            if (candidates.Length == 0)
                return Described(DocumentSignatureStatus.UnknownPublicKey, $"No public key of this document has the key id {keyId}.");

            if (candidates.Length > 1 &&
                candidates.Select(key => (key.Algorithm, DocumentKeyFingerprint(key))).Distinct().Skip(1).Any())
                return Described(DocumentSignatureStatus.AmbiguousPublicKey, $"Conflicting public keys for {keyId}.");

            var publicKey = candidates[0];

            #endregion

            #region Does it match?

            try
            {

                var suite           = SignatureSuites.Get(suiteName);
                var publicKeyBytes  = PublicKeyBytes(publicKey, "raw");
                var signatureBytes  = DecodeText(value, encodings[^1]);

                if (!suite.IsValidPublicKey(publicKeyBytes))
                    return Described(DocumentSignatureStatus.Malformed, $"The public key is not valid for {algorithm}.");

                // The suite hashes the canonical bytes itself, with the digest the
                // algorithm names; the DER or compact shape of the signature is
                // detected rather than assumed.
                var outcome = Described(suite.Verify(signedBytes, signatureBytes, publicKeyBytes)
                                            ? DocumentSignatureStatus.ValidSignature
                                            : DocumentSignatureStatus.InvalidSignature);

                Audit.ReplayFacts.RememberSignature(outcome, "JCS", algorithm, publicKeyBytes, signedBytes);

                return outcome;

            }
            catch (Exception exception)
            {
                return Described(DocumentSignatureStatus.Malformed, exception.Message);
            }

            #endregion

        }

        #endregion

        #region (private, static) ComputeKeyId      (PublicKey, KeyIdGeneration)

        /// <summary>
        /// The id of a public key, following the document's "keyIdGeneration"
        /// pipeline, e.g. [ "SubjectPublicKeyInfo", "DER", "SHA-256", "hex" ].
        /// </summary>
        private static String? ComputeKeyId(DocumentPublicKey      PublicKey,
                                            IReadOnlyList<String>  KeyIdGeneration)
        {

            if (KeyIdGeneration.Count == 0)
                return null;

            var index      = 0;
            var structure  = KeyIdGeneration[index++];

            // A SubjectPublicKeyInfo is only ever serialized as DER; the step is
            // part of the notation rather than a choice.
            if (structure == "SubjectPublicKeyInfo" && index < KeyIdGeneration.Count && KeyIdGeneration[index] == "DER")
                index++;

            Byte[] bytes;

            try
            {
                bytes = PublicKeyBytes(PublicKey, structure);
            }
            catch
            {
                return null;
            }

            for (; index < KeyIdGeneration.Count; index++)
            {

                if (index != KeyIdGeneration.Count - 1 && KeyIdGeneration[index] is "hex" or "base64")
                    return null;

                switch (KeyIdGeneration[index])
                {

                    case "SHA-256":  bytes = SHA256.HashData(bytes);  break;
                    case "SHA-384":  bytes = SHA384.HashData(bytes);  break;
                    case "SHA-512":  bytes = SHA512.HashData(bytes);  break;

                    // A pipeline ends with the text encoding of the id.
                    case "hex":      return Convert.ToHexString  (bytes);
                    case "base64":   return Convert.ToBase64String(bytes);

                    default:         return null;

                }

            }

            return null;

        }

        #endregion

        #region (private, static) PublicKeyBytes    (PublicKey, Structure)

        /// <summary>
        /// The key material of a public key in the requested structure, converting
        /// between the stored form and the requested one. A COSE key or a bare
        /// point arrives here already as the SubjectPublicKeyInfo or raw key it
        /// stands for, so it has a key id like any other key.
        /// </summary>
        /// <exception cref="ArgumentException">When the key cannot be read or not be represented so.</exception>
        private static Byte[] PublicKeyBytes(DocumentPublicKey  PublicKey,
                                             String             Structure)
        {

            var read = LiveLinkPublicKey.Read(PublicKey.Value, PublicKey.Encodings, PublicKey.Algorithm);

            if (read.KeyHEX is not String keyHEX)
                throw new ArgumentException(read.Details ?? "The public key cannot be read!");

            var stored = Convert.FromHexString(keyHEX);

            // The verifiers take an elliptic curve key as its SubjectPublicKeyInfo
            // and every other key raw, so the stored bytes say which they are.
            var subjectPublicKeyInfo = PublicKeyParser.TryParseDER(stored);

            return Structure switch {

                       "SubjectPublicKeyInfo" when subjectPublicKeyInfo is not null
                           => stored,

                       "SubjectPublicKeyInfo"
                           => LiveLinkPublicKey.SubjectPublicKeyInfoOf(stored, PublicKey.Algorithm)
                                  ?? throw new ArgumentException($"Cannot wrap a raw {PublicKey.Algorithm} key into a SubjectPublicKeyInfo!"),

                       "raw"
                           => subjectPublicKeyInfo?.Value ?? stored,

                       _   => throw new ArgumentException($"Cannot represent a key as {Structure}!")

                   };

        }

        #endregion

        #region (private, static) SuiteName         (Algorithm)

        /// <summary>
        /// The signature algorithms of a document, mapped onto the suites
        /// available here. The key entries and the signature entries spell these
        /// differently: a key says "ECDSA-secp256r1", the signature that used it
        /// names the digest as well, "ECDSA-secp256r1-SHA256".
        /// </summary>
        private static String? SuiteName(String Algorithm)

            => Algorithm switch {
                   "ECDSA-secp256r1-SHA256"  => "ECDSA-P256",
                   "ECDSA-secp384r1-SHA384"  => "ECDSA-P384",
                   "ECDSA-secp521r1-SHA512"  => "ECDSA-P521",
                   "EdDSA-Ed25519"           => "Ed25519",
                   "EdDSA-Ed448"             => "Ed448",
                   "ML-DSA-44"               => "ML-DSA-44",
                   "ML-DSA-65"               => "ML-DSA-65",
                   "ML-DSA-87"               => "ML-DSA-87",
                   _                         => null
               };

        #endregion

        #region (private, static) DecodeText        (Value, Encoding)

        private static Byte[] DecodeText(String  Value,
                                         String  Encoding)

            => Encoding switch {
                   "hex"     => Convert.FromHexString   (Value),
                   "base64"  => Convert.FromBase64String(Value),
                   _         => throw new ArgumentException($"Unsupported text encoding: {Encoding}")
               };

        #endregion

        #region (private, static) AsString / AsStringArray

        private static String? AsString(JToken? JSON)

            => JSON?.Type == JTokenType.String
                   ? JSON.Value<String>()
                   : null;

        private static String[]? AsStringArray(JToken? JSON)

            => JSON is JArray array && array.All(entry => entry.Type == JTokenType.String)
                   ? [ .. array.Select(entry => entry.Value<String>()!) ]
                   : null;

        #endregion

    }

}
