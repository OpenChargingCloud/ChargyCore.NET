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

using Org.BouncyCastle.Crypto.Parameters;

using org.GraphDefined.Vanaheimr.Illias;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;
using org.GraphDefined.Vanaheimr.COSE;

using cloud.charging.open.chargy.Crypto;

#endregion

namespace cloud.charging.open.chargy.tests.EV
{

    /// <summary>
    /// Helpers shared by the CTR-EV tests.
    /// </summary>
    public static class EVTestHelpers
    {

        #region ParseJSON(Text)

        /// <summary>
        /// Parse JSON the way Chargy reads documents: timestamps stay text.
        /// </summary>
        /// <param name="Text">A JSON object.</param>
        public static JObject ParseJSON(String Text)

            => ChargyLib.ParseJSON(Text);

        #endregion

        #region PrivateScalarKey(HexScalar, Curve, Algorithm)

        /// <summary>
        /// A COSE key pair from a fixed private scalar, as upstream's
        /// CoseKey.fromPrivateScalar() makes it.
        /// </summary>
        /// <param name="HexScalar">The private scalar, hex encoded.</param>
        /// <param name="Curve">The elliptic curve.</param>
        /// <param name="Algorithm">The algorithm the key is restricted to.</param>
        public static COSEKey PrivateScalarKey(String         HexScalar,
                                               COSECurve      Curve,
                                               COSEAlgorithm  Algorithm)

            => COSEKey.From(
                   new ECPrivateKeyParameters(
                       new Org.BouncyCastle.Math.BigInteger(1, Convert.FromHexString(HexScalar)),
                       Curve.DomainParameters!
                   ),
                   null,
                   Algorithm
               );

        #endregion

        #region NewKey(Algorithm)

        /// <summary>
        /// A fresh COSE key pair for ES256, ES384 or ES512.
        /// </summary>
        /// <param name="Algorithm">ES256, ES384 or ES512.</param>
        public static COSEKey NewKey(COSEAlgorithm Algorithm)
        {

            var pair = Algorithm.Name switch {
                           "ES512" => COSEKeyPair.NewES512(),
                           "ES384" => COSEKeyPair.NewES384(),
                           _       => COSEKeyPair.NewES256()
                       };

            return COSEKey.From(pair.Private, null, Algorithm);

        }

        #endregion

        #region CBORAtPath(Root, params Path)

        /// <summary>
        /// The node of a decoded CBOR value at the given path of map keys and
        /// array indices.
        /// </summary>
        /// <param name="Root">A decoded CBOR value.</param>
        /// <param name="Path">Map keys (strings) and array indices (integers).</param>
        public static CBORValue CBORAtPath(CBORValue Root, params Object[] Path)
        {

            var current = Root;

            foreach (var segment in Path)
            {

                if (segment is Int32 index)
                    current = current.AsArray()[index];

                else
                {

                    var entry = current.AsMap().Where(pair => pair.Key.Kind == CBORValueKind.TextString && pair.Key.AsText() == (String) segment).ToArray();

                    if (entry.Length != 1)
                        throw new InvalidOperationException($"Missing CBOR node at path {String.Join("/", Path)}");

                    current = entry[0].Value;

                }

            }

            return current;

        }

        #endregion

        #region IsMetrologicalTag(Value)

        /// <summary>
        /// Whether the given CBOR value is tagged as a metrological value (Tag 44252).
        /// </summary>
        public static Boolean IsMetrologicalTag(CBORValue Value)

            => Value.Kind == CBORValueKind.Tagged &&
               Value.Tag  == CBORTag.MetrologicalValue;

        #endregion

        #region TextMap(params Entries)

        /// <summary>
        /// A CBOR map with text keys.
        /// </summary>
        public static CBORValue TextMap(params (String Key, CBORValue Value)[] Entries)

            => CBORValue.FromMap(Entries.Select(entry => new KeyValuePair<CBORValue, CBORValue>(CBORValue.FromText(entry.Key), entry.Value)));

        #endregion

        #region SignObjectJCS(Object, KeyId, Algorithm, PrivateKey, ExcludedProperties, SignerRole, CertificateRole = null)

        /// <summary>
        /// A JCS signature over the given object without the excluded properties,
        /// in the shape a CTR-EV receipt carries it.
        /// </summary>
        /// <param name="Object">The object to sign.</param>
        /// <param name="KeyId">The id of the signing key.</param>
        /// <param name="Algorithm">"ECDSA-secp256r1-SHA256", "ECDSA-secp521r1-SHA512" or "EdDSA-Ed448".</param>
        /// <param name="PrivateKey">The private key.</param>
        /// <param name="ExcludedProperties">The properties the signature does not cover.</param>
        /// <param name="SignerRole">The role of the signer.</param>
        /// <param name="CertificateRole">An optional certificate role.</param>
        public static JObject SignObjectJCS(JObject              Object,
                                            String               KeyId,
                                            String               Algorithm,
                                            Byte[]               PrivateKey,
                                            IEnumerable<String>  ExcludedProperties,
                                            String               SignerRole,
                                            String?              CertificateRole   = null)
        {

            var excluded  = ExcludedProperties.ToArray();
            var suite     = SignatureSuites.Get(Algorithm switch {
                                "ECDSA-secp256r1-SHA256"  => "ECDSA-P256",
                                "ECDSA-secp521r1-SHA512"  => "ECDSA-P521",
                                _                         => "Ed448"
                            });

            var payload   = new JObject(Object.Properties().
                                               Where (property => !excluded.Contains(property.Name)).
                                               Select(property => new JProperty(property.Name, property.Value.DeepClone())));

            var signature = new JObject(
                                new JProperty("keyId",       KeyId),
                                new JProperty("signerRole",  SignerRole)
                            );

            if (CertificateRole is not null)
                signature.Add("certificateRole", CertificateRole);

            signature.Add("algorithm",   Algorithm);
            signature.Add("signedData",  new JObject(
                                             new JProperty("excludedProperties",  new JArray(excluded)),
                                             new JProperty("encodings",           new JArray("JSON", "JCS", "UTF-8"))
                                         ));
            signature.Add("encodings",   Algorithm == "EdDSA-Ed448"
                                             ? new JArray("raw", "base64")
                                             : new JArray("Ecdsa-Sig-Value", "DER", "base64"));
            signature.Add("value",       Convert.ToBase64String(suite.Sign(CanonicalJSON.ToUTF8Bytes(payload), PrivateKey)));

            return signature;

        }

        #endregion

        #region BuildKeyEntry(Id, Subject, Algorithm, PublicKey, CertificateRole, KeyUsage)

        /// <summary>
        /// A public key entry as a CTR lists it.
        /// </summary>
        /// <param name="Id">The key id.</param>
        /// <param name="Subject">The subject of the key.</param>
        /// <param name="Algorithm">"ECDSA-secp256r1", "ECDSA-secp521r1" or "EdDSA-Ed448".</param>
        /// <param name="PublicKey">The raw public key.</param>
        /// <param name="CertificateRole">The certificate role.</param>
        /// <param name="KeyUsage">The permitted key usages.</param>
        public static JObject BuildKeyEntry(String               Id,
                                            String               Subject,
                                            String               Algorithm,
                                            Byte[]               PublicKey,
                                            String               CertificateRole,
                                            IEnumerable<String>  KeyUsage)

            => new (
                   new JProperty("@id",              Id),
                   new JProperty("@context",         "https://open.charging.cloud/contexts/PublicKeyInfo+json"),
                   new JProperty("subject",          Subject),
                   new JProperty("certificateRole",  CertificateRole),
                   new JProperty("keyUsage",         new JArray(KeyUsage.ToArray())),
                   new JProperty("algorithm",        Algorithm),
                   new JProperty("encodings",        new JArray("raw", "hex")),
                   new JProperty("value",            Convert.ToHexString(PublicKey))
               );

        #endregion

        #region Pin(Id, Subject, Algorithm, PublicKey, CertificateRole, KeyUsage, EnergyMeterIds = null)

        /// <summary>
        /// A caller-pinned trusted key.
        /// </summary>
        /// <param name="Id">The key id.</param>
        /// <param name="Subject">The subject of the key.</param>
        /// <param name="Algorithm">"ECDSA-secp256r1", "ECDSA-secp521r1" or "EdDSA-Ed448".</param>
        /// <param name="PublicKey">The raw public key.</param>
        /// <param name="CertificateRole">The certificate role.</param>
        /// <param name="KeyUsage">The permitted key usages.</param>
        /// <param name="EnergyMeterIds">The EV energy meters the key may sign for.</param>
        public static DocumentPublicKey Pin(String                Id,
                                            String                Subject,
                                            String                Algorithm,
                                            Byte[]                PublicKey,
                                            String                CertificateRole,
                                            IEnumerable<String>   KeyUsage,
                                            IEnumerable<String>?  EnergyMeterIds   = null)

            => new (Algorithm, [ "raw", "hex" ], Convert.ToHexStringLower(PublicKey), [ .. KeyUsage ]) {
                   Id               = Id,
                   Subject          = Subject,
                   CertificateRole  = CertificateRole,
                   EnergyMeterIds   = EnergyMeterIds?.ToArray()
               };

        #endregion

        #region Sample(Timestamp, Value)

        /// <summary>
        /// An EV measurement value: { timestamp, value }.
        /// </summary>
        public static JObject Sample(String Timestamp, String Value)

            => new (
                   new JProperty("timestamp",  Timestamp),
                   new JProperty("value",      Value)
               );

        #endregion

    }

}
