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

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

using Newtonsoft.Json.Linq;

using Org.BouncyCastle.Asn1.X509;
using Org.BouncyCastle.Asn1.X9;

using org.GraphDefined.Vanaheimr.Illias;

using cloud.charging.open.chargy.Crypto;

#endregion

namespace cloud.charging.open.chargy.Formats.OCMF
{

    /// <summary>
    /// Checks the signature of an OCMF document.
    ///
    /// OCMF leaves a great deal open. The public key arrives from outside the
    /// document — from a separate file, from the container, or from the charge
    /// point operator's backend — and the standard does not say how it is
    /// encoded, so hexadecimal, base32 and base64 all occur and have to be told
    /// apart by inspection. The signature may be hexadecimal or base64. And the
    /// algorithm name carries both the curve and the digest, including two
    /// combinations that are cryptographically wrong but were nevertheless used
    /// to sign real charging sessions.
    ///
    /// Every one of those is a place where guessing wrong means telling an EV
    /// driver their receipt is invalid when it is not. So each failure is
    /// reported as its own kind: an unknown algorithm, an undecodable key and a
    /// signature that genuinely does not match are three different statements.
    /// </summary>
    /// <param name="I18N">The dictionary used to describe what went wrong.</param>
    public partial class OCMFSignatureValidator(I18NDictionary I18N)
    {

        #region Data

        private readonly I18NDictionary i18n = I18N;

        /// <summary>
        /// id-ecPublicKey (RFC 5480), the algorithm of every elliptic curve
        /// public key — the curve itself is named in the parameters.
        /// </summary>
        private const String ECPublicKeyOID = "1.2.840.10045.2.1";

        #endregion


        #region Validate(Document, PublicKeys, PublicKeyEncoding = null)

        /// <summary>
        /// Check the signature of an OCMF document against several candidate
        /// public keys, keeping the first one that verifies. When none does, the result
        /// of the first key is kept, or of the first one that could be used.
        ///
        /// A charging session is regularly signed by more than one key: some
        /// meters sign their start and end values with a different key than the
        /// intermediate ones, and an operator may hold several keys at once while
        /// rotating them. Without trying each of them, such a session could never
        /// validate as a whole.
        /// </summary>
        /// <param name="Document">An OCMF document.</param>
        /// <param name="PublicKeys">The candidate public keys.</param>
        /// <param name="PublicKeyEncoding">How the public keys are encoded, when known.</param>
        public VerificationResult Validate(OCMFDocument         Document,
                                           IEnumerable<String>  PublicKeys,
                                           String?              PublicKeyEncoding = null)

            => Validate(
                   Document,
                   new JArray(PublicKeys),
                   PublicKeyEncoding
               );

        /// <summary>
        /// Check the signature of an OCMF document against several candidate
        /// public keys, as texts or as a charge transparency record states them.
        /// </summary>
        /// <param name="Document">An OCMF document.</param>
        /// <param name="PublicKeys">The candidate public keys.</param>
        /// <param name="PublicKeyEncoding">How the public keys are encoded, when known.</param>
        internal VerificationResult Validate(OCMFDocument  Document,
                                             JArray        PublicKeys,
                                             String?       PublicKeyEncoding)
        {

            if (PublicKeys.Count == 0)
                return Validate(Document, null as JToken, PublicKeyEncoding);

            var best        = 0;
            var bestResult  = VerificationResult.Unvalidated;

            for (var index = 0; index < PublicKeys.Count; index++)
            {

                var result = Attempt(Document, PublicKeys[index], PublicKeyEncoding);

                if (result == VerificationResult.ValidSignature)
                    return result;

                // A key that could be used and was refused says more than one that
                // could not.
                if (index == 0 ||
                    result == VerificationResult.InvalidSignature && bestResult != result)
                {
                    best        = index;
                    bestResult  = result;
                }

            }

            // What is reported has to come from one and the same attempt.
            if (best < PublicKeys.Count - 1)
                bestResult = Attempt(Document, PublicKeys[best], PublicKeyEncoding);

            // Nobody can tell a missing key from changed data. A single key gets no second
            // error: it would say nothing new, and packages of older versions have only
            // the first.
            if (PublicKeys.Count > 1 &&
                Document.Errors.FirstOrDefault()?.Code is "Verification_SignatureMismatch" or "Verification_PublicKeyDecodingFailed")
                AddError(Document, "Verification_NoSuppliedKeyFits", PublicKeys.Count.ToString(CultureInfo.InvariantCulture));

            return bestResult;

        }

        /// <summary>
        /// Check the signature against one of several keys. A failed attempt must not
        /// leave its verdict, its errors or its key behind for the next one.
        /// </summary>
        private VerificationResult Attempt(OCMFDocument  Document,
                                           JToken        PublicKey,
                                           String?       PublicKeyEncoding)
        {

            Document.ValidationStatus   = VerificationResult.Unvalidated;
            Document.PublicKey          = null;
            Document.PublicKeyEncoding  = null;
            Document.PublicKeyX         = null;
            Document.PublicKeyY         = null;
            Document.Errors.Clear();

            return Validate(Document, PublicKey, PublicKeyEncoding);

        }

        #endregion

        #region Validate(Document, PublicKey,  PublicKeyEncoding = null)

        /// <summary>
        /// Check the signature of an OCMF document against the given public key.
        /// </summary>
        /// <param name="Document">An OCMF document.</param>
        /// <param name="PublicKey">The public key of the energy meter.</param>
        /// <param name="PublicKeyEncoding">How the public key is encoded, when known.</param>
        public VerificationResult Validate(OCMFDocument  Document,
                                           String?       PublicKey,
                                           String?       PublicKeyEncoding = null)

            => Validate(
                   Document,
                   PublicKey is null ? null : new JValue(PublicKey),
                   PublicKeyEncoding
               );

        /// <summary>
        /// Check the signature of an OCMF document against the given public key: a
        /// text, or the object a charge transparency record states it as, together
        /// with its coordinates.
        /// </summary>
        /// <param name="Document">An OCMF document.</param>
        /// <param name="PublicKey">The public key of the energy meter.</param>
        /// <param name="PublicKeyEncoding">How the public key is encoded, when known.</param>
        internal VerificationResult Validate(OCMFDocument  Document,
                                             JToken?       PublicKey,
                                             String?       PublicKeyEncoding)
        {

            Document.Composite          = null;
            Document.StatedPublicKey    = null;
            Document.PublicKeyEncoding  = PublicKeyEncoding;

            if (PublicKey is null)
            {
                Document.ValidationStatus = VerificationResult.PublicKeyNotFound;
                return Document.ValidationStatus;
            }

            if (Document.SignatureAlgorithm is not OCMFSignatureAlgorithm algorithm)
            {
                AddError(Document, "Verification_UnknownSignatureFormat");
                Document.ValidationStatus = VerificationResult.UnknownSignatureFormat;
                return Document.ValidationStatus;
            }

            return algorithm.SignsMessageDirectly
                       ? ValidateDirectlySigned(Document, algorithm, PublicKey, PublicKeyEncoding)
                       : ValidateECDSA         (Document, algorithm, PublicKey, PublicKeyEncoding);

        }

        #endregion


        #region (internal) Refuse    (Document, PublicKey, PublicKeyEncoding)

        /// <summary>
        /// State why the signature of a document the scanner turned down cannot be
        /// checked. No key is tried, but the document keeps the first one: without
        /// it, an exported record could not be checked again.
        /// </summary>
        /// <param name="Document">An OCMF document.</param>
        /// <param name="PublicKey">The public key of the energy meter, or an array of candidates.</param>
        /// <param name="PublicKeyEncoding">How the public key is encoded, when known.</param>
        internal void Refuse(OCMFDocument  Document,
                             JToken?       PublicKey,
                             String?       PublicKeyEncoding)
        {

            AddError(
                Document,
                Document.ValidationStatus == VerificationResult.UnknownSignatureFormat
                    ? "Verification_UnknownSignatureFormat"
                    : "Verification_SignatureMalformed",
                Document.RefusalDetail
            );

            Keep(Document, PublicKey is JArray publicKeys ? publicKeys.FirstOrDefault() : PublicKey);
            Document.PublicKeyEncoding = PublicKeyEncoding;

        }

        private static void Keep(OCMFDocument  Document,
                                 JToken?       PublicKey)
        {
            Document.PublicKey        = TextOf(PublicKey);
            Document.StatedPublicKey  = Document.PublicKey is null ? PublicKey : null;
        }

        #endregion

        #region (private) IsMissing  (Document, PublicKey)

        /// <summary>
        /// Whether the public key is stated, but empty. Without a key nothing was
        /// verified, so this is not an invalid signature.
        ///
        /// Any other key is kept as it was stated: whatever becomes of it, it is what
        /// the document was checked with.
        /// </summary>
        /// <param name="Document">An OCMF document.</param>
        /// <param name="PublicKey">A public key.</param>
        private static Boolean IsMissing(OCMFDocument  Document,
                                         JToken        PublicKey)
        {

            var text = TextOf(PublicKey) ??
                       (HasCoordinates(PublicKey) ? null : TextOf((PublicKey as JObject)?["value"]));

            if (text?.All(ChargyLib.IsJavaScriptWhiteSpace) == true)
            {
                Document.PublicKey        = null;
                Document.ValidationStatus = VerificationResult.PublicKeyNotFound;
                return true;
            }

            Keep(Document, PublicKey);
            return false;

        }

        #endregion

        #region (private) Unusable   (Document, Status, Detail = null)

        /// <summary>
        /// The public key, and not the signature, is what is wrong.
        /// </summary>
        /// <param name="Document">An OCMF document.</param>
        /// <param name="Status">InvalidPublicKey, or UnknownPublicKeyFormat for a text in no known encoding.</param>
        /// <param name="Detail">An optional technical detail.</param>
        private VerificationResult Unusable(OCMFDocument        Document,
                                            VerificationResult  Status,
                                            Object?             Detail = null)
        {

            AddError(Document, "Verification_PublicKeyDecodingFailed", Detail);

            Document.ValidationStatus = Status;
            return Status;

        }

        #endregion

        #region (private) Malformed  (Document, Detail = null)

        /// <summary>
        /// The signature itself cannot be read.
        /// </summary>
        /// <param name="Document">An OCMF document.</param>
        /// <param name="Detail">An optional technical detail.</param>
        private VerificationResult Malformed(OCMFDocument  Document,
                                             Object?       Detail = null)
        {

            AddError(Document, "Verification_SignatureMalformed", Detail);

            Document.ValidationStatus = VerificationResult.InvalidSignature;
            return Document.ValidationStatus;

        }

        #endregion


        #region (private) ValidateDirectlySigned(Document, Algorithm, PublicKey, PublicKeyEncoding)

        /// <summary>
        /// Check an EdDSA or ML-DSA signature.
        ///
        /// These sign the payload itself rather than a digest of it, so the raw
        /// payload bytes go to the signature suite unchanged.
        /// </summary>
        private VerificationResult ValidateDirectlySigned(OCMFDocument            Document,
                                                          OCMFSignatureAlgorithm  Algorithm,
                                                          JToken                  PublicKey,
                                                          String?                 PublicKeyEncoding)
        {

            if (IsMissing(Document, PublicKey))
                return Document.ValidationStatus;

            #region The public key

            if (TextOf(PublicKey) is not String publicKeyText)
                return Unusable(Document, VerificationResult.InvalidPublicKey, "EdDSA and ML-DSA public keys must use a raw string encoding.");

            var (publicKeyBytes, encoding) = DecodeRawPublicKey(publicKeyText, PublicKeyEncoding);

            if (publicKeyBytes is null)
                return Unusable(Document, VerificationResult.UnknownPublicKeyFormat);

            Document.PublicKeyEncoding = encoding;

            var isComposite = OCMFKeyProfiles.Names.Contains(Algorithm.Name);

            if (isComposite && encoding == "base64" && Convert.ToBase64String(publicKeyBytes) != publicKeyText)
                return Unusable(Document, VerificationResult.InvalidPublicKey, "Non-canonical composite public key encoding");

            if (OCMFKeyProfiles.Resolve(Algorithm.Name, Convert.ToHexString(publicKeyBytes), []) is not { } profile)
                return Unusable(Document, VerificationResult.InvalidPublicKey, "Invalid OCMF key length or algorithm");

            var raw    = Convert.FromHexString(profile.VerificationHex);
            var suite  = isComposite ? null : SignatureSuites.TryGet(Algorithm.SuiteName);

            if (!isComposite && suite is null)
                return Document.ValidationStatus = VerificationResult.UnknownSignatureFormat;

            // Not every key of the right length is one: an Ed25519 or Ed448 key
            // is a point of its curve.
            if (!(isComposite ? OCMFKeyProfiles.IsValidPublicKey(Algorithm.Name, raw) : OCMFKeyProfiles.IsKeyOf(suite, raw)))
                return Unusable(Document, VerificationResult.InvalidPublicKey, "Public key is invalid for the selected signature algorithm.");

            #endregion

            #region The signature itself

            try
            {

                if (Document.SignatureBytes is not Byte[] signatureBytes)
                    return Malformed(Document);

                if (OCMFKeyProfiles.SignatureLength(Algorithm.Name) is Int32 length && signatureBytes.Length != length)
                    return Malformed(Document, $"Expected a signature of {length} bytes, but got {signatureBytes.Length}.");

                var message = Encoding.UTF8.GetBytes(Document.RawPayload);
                Boolean valid;

                if (suite is null)
                {
                    Document.Composite = OCMFKeyProfiles.Verify(Algorithm.Name, message, signatureBytes, raw);
                    if (Document.Composite.PostQuantum is ComponentStatus.Unsupported or ComponentStatus.Error ||
                        Document.Composite.Classical is ComponentStatus.Unsupported or ComponentStatus.Error)
                        return Document.ValidationStatus = VerificationResult.UnknownSignatureFormat;
                    valid = Document.Composite.Valid;
                }
                else
                    valid = suite.Verify(message, signatureBytes, raw);

                if (!valid)
                    AddError(Document, "Verification_SignatureMismatch");

                Document.ValidationStatus = valid
                                                ? VerificationResult.ValidSignature
                                                : VerificationResult.InvalidSignature;

                return Document.ValidationStatus;

            }
            catch (Exception exception)
            {
                return Malformed(Document, exception);
            }

            #endregion

        }

        #endregion

        #region (private) ValidateECDSA         (Document, Algorithm, PublicKey, PublicKeyEncoding)

        /// <summary>
        /// Check an ECDSA signature over the hashed payload.
        /// </summary>
        private VerificationResult ValidateECDSA(OCMFDocument            Document,
                                                 OCMFSignatureAlgorithm  Algorithm,
                                                 JToken                  PublicKey,
                                                 String?                 PublicKeyEncoding)
        {

            #region The curve

            // Chargy recognises more algorithm names than it can verify. Saying
            // so plainly is better than reporting a bad signature for a curve
            // this library simply does not implement.
            var curve = ECCurveVerifier.TryGet(Algorithm.CurveName);

            // That is a statement about the signature format, not about the key:
            // nothing is known to be wrong with a key that was never looked at.
            var isMissing = IsMissing(Document, PublicKey);

            if (curve is null)
            {
                AddError(Document, "Verification_UnknownSignatureFormat", $"Unsupported ECC curve '{Algorithm.Name}'!");
                Document.ValidationStatus = VerificationResult.UnknownSignatureFormat;
                return Document.ValidationStatus;
            }

            #endregion

            if (isMissing)
                return Document.ValidationStatus;

            #region The public key

            ECVerificationKey? verificationKey;

            try
            {

                if (TextOf(PublicKey) is not String publicKeyText)
                {

                    if (!HasCoordinates(PublicKey))
                        return Unusable(Document, VerificationResult.InvalidPublicKey, "The public key has no coordinates.");

                    var x = PublicKey["x"]!.Value<String>()!;
                    var y = PublicKey["y"]!.Value<String>()!;

                    // The coordinates verify the signature, but the text beside
                    // them is what is shown, so it must be the same key.
                    if (!ShowsCoordinates(PublicKey["value"], x + y))
                        return Unusable(Document, VerificationResult.InvalidPublicKey, "The public key value differs from its coordinates.");

                    verificationKey = curve.ParsePublicKey(x, y);

                    if (verificationKey is null)
                        return Unusable(Document, VerificationResult.InvalidPublicKey, "Public key is not a valid point on the selected curve.");

                    var point = Convert.FromHexString("04" + x.PadLeft(2 * curve.CoordinateLength, '0') + y.PadLeft(2 * curve.CoordinateLength, '0'));

                    Document.StatedPublicKey  = null;
                    Document.PublicKey        = TextOf(PublicKey["value"]) is String { Length: > 0 } shown
                                                    ? shown
                                                    : SubjectPublicKeyInfoOf(curve.CurveName, point);

                    SetPublicKeyCoordinates(Document, point, curve.CoordinateLength);

                    return ValidateECDSASignature(Document, verificationKey);

                }

                var (publicKeyBytes, encoding) = DecodePublicKey(publicKeyText, PublicKeyEncoding);

                if (publicKeyBytes is null)
                    return Unusable(Document, VerificationResult.UnknownPublicKeyFormat);

                Document.PublicKeyEncoding = encoding;

                // An OCMF public key is a canonically DER encoded SubjectPublicKeyInfo
                // of an elliptic curve key on exactly the curve the signature
                // algorithm names, holding an uncompressed point of exactly that
                // curve's size. Each of these is checked on its own, because each
                // one is a way to have a key accepted that is not the key it looks
                // like: a key of another algorithm, a key on another curve, a
                // compressed point whose other half is left to be guessed, or
                // bytes appended to a valid point.
                var spki = ASN1DER.DecodeSubjectPublicKeyInfo(publicKeyBytes);

                if (spki.AlgorithmOID != ECPublicKeyOID)
                    throw new FormatException($"Unexpected SPKI algorithm OID '{spki.AlgorithmOID}' (expected id-ecPublicKey {ECPublicKeyOID}).");

                var expectedCurveOID = ECNamedCurveTable.GetOid(curve.CurveName)?.Id;

                if (expectedCurveOID is not null && (spki.ParameterOID ?? "") != expectedCurveOID)
                    throw new FormatException($"SPKI curve OID '{spki.ParameterOID ?? ""}' does not match signature algorithm curve OID '{expectedCurveOID}'.");

                var rawPoint = spki.PublicKey;

                if (rawPoint.Length < 3 || rawPoint[0] != 0x04)
                    throw new FormatException("Expected an uncompressed EC public key point (leading 0x04 byte).");

                if (rawPoint.Length != 1 + 2 * curve.CoordinateLength)
                    throw new FormatException($"Invalid EC public key coordinate length ({rawPoint.Length - 1} bytes).");

                // Fails when the point does not lie on the curve the algorithm named.
                verificationKey = curve.ParsePublicKey(Convert.ToHexStringLower(rawPoint));

                if (verificationKey is null)
                    return Unusable(Document, VerificationResult.InvalidPublicKey);

                SetPublicKeyCoordinates(Document, rawPoint, curve.CoordinateLength);

            }
            catch (Exception exception)
            {
                return Unusable(Document, VerificationResult.InvalidPublicKey, exception);
            }

            #endregion

            return ValidateECDSASignature(Document, verificationKey);

        }

        #endregion

        #region (private) ValidateECDSASignature(Document, PublicKey)

        /// <summary>
        /// Check the ECDSA signature itself, once the public key is known to be one.
        /// </summary>
        private VerificationResult ValidateECDSASignature(OCMFDocument       Document,
                                                          ECVerificationKey  PublicKey)
        {

            try
            {

                if (Document.SignatureRS is not SignatureRS signature)
                    return Malformed(Document);

                var valid = PublicKey.Verify(
                                Document.HashValue,
                                signature.R,
                                signature.S
                            );

                if (!valid)
                    AddError(Document, "Verification_SignatureMismatch");

                Document.ValidationStatus = valid
                                                ? VerificationResult.ValidSignature
                                                : VerificationResult.InvalidSignature;

                return Document.ValidationStatus;

            }
            catch (Exception exception)
            {
                return Malformed(Document, exception);
            }

        }

        #endregion


        #region (private, static) DecodePublicKey(PublicKey, PublicKeyEncoding)

        /// <summary>
        /// Decode a public key, working out how it was encoded when nobody said.
        ///
        /// OCMF does not prescribe an encoding for the public key, and all three
        /// in use are made of characters the others also use — so the order the
        /// candidates are tried in decides the answer for short keys. It is the
        /// order ChargyCore.TS uses, and it must stay that way: changing it would
        /// silently change which keys decode.
        /// </summary>
        /// <param name="PublicKey">The public key, as text.</param>
        /// <param name="PublicKeyEncoding">How it is encoded, when known.</param>
        private static (Byte[]? Bytes, String? Encoding) DecodePublicKey(String   PublicKey,
                                                                         String?  PublicKeyEncoding)
        {

            var isHex  = PublicKey.All(Char.IsAsciiHexDigit);

            var (bytes, encoding) = PublicKeyEncoding?.ToLowerInvariant() switch {
                                        // Like ChargyCore.TS, a last half byte is dropped.
                                        "hex"     => (isHex ? ChargyLib.ParseHexString(PublicKey) : null,    "hex"),
                                        "base32"  => (PublicKey.Any(Char.IsAsciiLetterLower)
                                                          ? null
                                                          : TryDecode(() => PublicKey.FromBASE32()), "base32"),
                                        "base64"  => (ChargyLib.FromLenientBase64(PublicKey),                "base64"),
                                        _ when isHex                              => (ChargyLib.ParseHexString(PublicKey),     "hex"),
                                        _ when Base32Regex().IsMatch(PublicKey)   => (TryDecode(() => PublicKey.FromBASE32()), "base32"),
                                        _ when Base64Regex().IsMatch(PublicKey)   => (ChargyLib.FromLenientBase64(PublicKey),  "base64"),
                                        _         => (null, null as String)
                                    };

            return bytes is { Length: > 0 }
                       ? (bytes, encoding)
                       : (null,  null);

        }

        #endregion

        #region (private, static) DecodeRawPublicKey(PublicKey, PublicKeyEncoding)

        /// <summary>
        /// Decode an EdDSA, ML-DSA or composite public key. Those are stated as
        /// hexadecimal or Base64 only, and whole bytes.
        /// </summary>
        /// <param name="PublicKey">The public key, as text.</param>
        /// <param name="PublicKeyEncoding">How it is encoded, when known.</param>
        private static (Byte[]? Bytes, String? Encoding) DecodeRawPublicKey(String   PublicKey,
                                                                            String?  PublicKeyEncoding)
        {

            var isHex     = PublicKey.All(Char.IsAsciiHexDigit);
            var encoding  = PublicKeyEncoding?.ToLowerInvariant() ?? (isHex ? "hex" : "base64");

            var bytes     = encoding switch {
                                "hex"     => isHex && PublicKey.Length % 2 == 0 ? Convert.FromHexString(PublicKey) : null,
                                "base64"  => ChargyLib.FromLenientBase64(PublicKey),
                                _         => null
                            };

            return bytes is { Length: > 0 }
                       ? (bytes, encoding)
                       : (null,  null);

        }

        #endregion

        #region (private, static) TextOf / HasCoordinates / ShowsCoordinates

        private static String? TextOf(JToken? JSON)

            => SignedReadings.TextOf(JSON);

        /// <summary>
        /// Whether a public key is stated as an object with both of its coordinates,
        /// and the other properties that describe it have the types they should have
        /// ("IsAPublicKeyXY" of ChargyCore.TS).
        /// </summary>
        /// <param name="PublicKey">A public key.</param>
        private static Boolean HasCoordinates(JToken PublicKey)
        {

            static Boolean IsTexts(JToken? JSON)
                => TextOf(JSON) is not null || JSON is JArray texts && texts.All(text => TextOf(text) is not null);

            static Boolean IsTextOrOID(JToken? JSON)
                => TextOf(JSON) is not null || TextOf((JSON as JObject)?["oid"]) is not null && TextOf(JSON!["name"]) is not null;

            return PublicKey is JObject key                                                            &&
                   TextOf(key["x"]) is not null                                                        &&
                   TextOf(key["y"]) is not null                                                        &&
                   (key["value"]     is null || TextOf(key["value"]) is not null && IsTextOrOID(key["algorithm"])) &&
                   (key["type"]      is null || IsTextOrOID(key["type"]))                              &&
                   (key["encoding"]  is null || TextOf     (key["encoding"]) is not null)              &&
                   (key["certainty"] is null || key["certainty"]!.Type is JTokenType.Integer or JTokenType.Float) &&
                   (key["@context"]  is null || IsTexts    (key["@context"]))                          &&
                   (key["subject"]   is null || IsTexts    (key["subject"]) ||
                    key["subject"] is JObject subject && subject.PropertyValues().All(IsTexts));

        }

        /// <summary>
        /// Whether an encoded key — a SubjectPublicKeyInfo or a raw point — ends with
        /// the coordinates beside it. A record may state the coordinates alone.
        /// </summary>
        /// <param name="PublicKey">The key shown.</param>
        /// <param name="Coordinates">Its coordinates x and y, hexadecimal.</param>
        private static Boolean ShowsCoordinates(JToken?  PublicKey,
                                                String   Coordinates)
        {

            if (TextOf(PublicKey) is not String { Length: > 0 } value)
                return true;

            var text = SignedReadings.WithoutWhitespace(value);

            return new[] {
                       text.All(Char.IsAsciiHexDigit) ? text : "",
                       Convert.ToHexString(TryDecode(() => text.FromBASE32()) ?? []),
                       Convert.ToHexString(ChargyLib.FromLenientBase64(text))
                   }.Any(hex => hex.EndsWith(Coordinates, StringComparison.OrdinalIgnoreCase));

        }

        #endregion

        #region (private, static) SubjectPublicKeyInfoOf(CurveName, Point)

        /// <summary>
        /// The form an OCMF public key is stated in, for a record that has its
        /// coordinates alone.
        /// </summary>
        /// <param name="CurveName">The name of the elliptic curve.</param>
        /// <param name="Point">The uncompressed point.</param>
        private static String SubjectPublicKeyInfoOf(String  CurveName,
                                                     Byte[]  Point)

            => Convert.ToHexStringLower(
                   new SubjectPublicKeyInfo(
                       new AlgorithmIdentifier(X9ObjectIdentifiers.IdECPublicKey, ECNamedCurveTable.GetOid(CurveName)),
                       Point
                   ).GetDerEncoded()
               );

        #endregion

        #region (private, static) SetPublicKeyCoordinates(Document, PublicKeyBytes, CoordinateLength)

        /// <summary>
        /// Record the two coordinates of the public key, for the verification trace.
        /// </summary>
        /// <param name="Document">An OCMF document.</param>
        /// <param name="PublicKeyBytes">The uncompressed SEC1 point.</param>
        /// <param name="CoordinateLength">The length of one coordinate in bytes.</param>
        private static void SetPublicKeyCoordinates(OCMFDocument  Document,
                                                    Byte[]        PublicKeyBytes,
                                                    Int32         CoordinateLength)
        {

            // The leading 0x04 marks an uncompressed point; the two coordinates follow.
            if (PublicKeyBytes.Length != 1 + 2 * CoordinateLength ||
                PublicKeyBytes[0]     != 0x04)
            {
                return;
            }

            Document.PublicKeyX = Convert.ToHexStringLower(PublicKeyBytes.AsSpan(1,                    CoordinateLength));
            Document.PublicKeyY = Convert.ToHexStringLower(PublicKeyBytes.AsSpan(1 + CoordinateLength, CoordinateLength));

        }

        #endregion

        #region (private, static) TryDecode      (Decode)

        /// <summary>
        /// Run a decoder, treating a failure as "not this encoding".
        /// </summary>
        /// <param name="Decode">A decoder.</param>
        private static Byte[]? TryDecode(Func<Byte[]> Decode)
        {

            try
            {
                return Decode();
            }
            catch (Exception)
            {
                return null;
            }

        }

        #endregion

        #region (private) AddError               (Document, ReasonKey, Detail = null)

        /// <summary>
        /// Record why the verification of an OCMF document failed.
        /// </summary>
        /// <param name="Document">An OCMF document.</param>
        /// <param name="ReasonKey">The i18n key of the reason.</param>
        /// <param name="Detail">An optional technical detail.</param>
        private void AddError(OCMFDocument  Document,
                              String        ReasonKey,
                              Object?       Detail = null)
        {

            Document.Errors.Add(
                new Error(
                    i18n.GetMultilanguageText(ReasonKey),
                    SeverityLevel.High,
                    ReasonKey,
                    Detail switch {
                        Exception exception  => exception.Message,
                        String    text       => text,
                        _                    => null
                    }
                )
            );

        }

        #endregion

        #region (private) Regular expressions

        [GeneratedRegex("^(?:[A-Z2-7]{8})*(?:[A-Z2-7]{2}={6}|[A-Z2-7]{4}={4}|[A-Z2-7]{5}={3}|[A-Z2-7]{7}=)?\\z")]
        private static partial Regex Base32Regex();

        [GeneratedRegex("^(?:[A-Za-z0-9+/]{4})*(?:[A-Za-z0-9+/]{2}==|[A-Za-z0-9+/]{3}=)?\\z")]
        private static partial Regex Base64Regex();

        #endregion


    }

}
