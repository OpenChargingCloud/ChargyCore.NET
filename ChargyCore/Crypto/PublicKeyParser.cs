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

using System.Text.RegularExpressions;

using Org.BouncyCastle.Asn1;
using Org.BouncyCastle.Asn1.EdEC;
using Org.BouncyCastle.Asn1.X509;
using Org.BouncyCastle.Asn1.X9;

#endregion

namespace cloud.charging.open.chargy.Crypto
{

    /// <summary>
    /// Reads the public key files that come alongside a charge transparency
    /// record — an operator publishing the key of a charging station, or a PTB
    /// certificate handed over separately.
    ///
    /// Accepts what those files contain in practice: PEM, raw DER, and DER written
    /// out as a hexadecimal string.
    /// </summary>
    public static partial class PublicKeyParser
    {

        #region TryParse    (Text)

        /// <summary>
        /// Try to read a public key from PEM or from a hexadecimal DER string.
        /// </summary>
        /// <param name="Text">The contents of a public key file.</param>
        public static ParsedPublicKey? TryParse(String? Text)
        {

            if (String.IsNullOrWhiteSpace(Text))
                return null;

            var text = Text.Trim();

            if (text.Contains("-----BEGIN", StringComparison.Ordinal))
            {

                var base64 = PEMBodyRegex().Replace(text, "");

                try
                {
                    return TryParseDER(Convert.FromBase64String(WhitespaceRegex().Replace(base64, "")));
                }
                catch
                {
                    return null;
                }

            }

            var hex = WhitespaceRegex().Replace(text, "");

            return ECCurveVerifier.TryParseHex(hex) is Byte[] der
                       ? TryParseDER(der)
                       : null;

        }

        #endregion

        #region TryParseDER (DER)

        /// <summary>
        /// Try to read a public key from an ASN.1 DER encoded SubjectPublicKeyInfo.
        /// </summary>
        /// <param name="DER">A DER encoded SubjectPublicKeyInfo.</param>
        public static ParsedPublicKey? TryParseDER(ReadOnlySpan<Byte> DER)
        {

            if (DER.Length == 0)
                return null;

            try
            {

                // BouncyCastle reads BER, so the bytes are first checked to be
                // canonical DER: definite and minimal lengths, nothing after the
                // end, a BIT STRING without unused bits and with key material.
                // Explicit curve parameters pass this check only as well-formed
                // DER; whether they describe a known curve is decided below.
                ASN1DER.DecodeSubjectPublicKeyInfo(DER, AllowExplicitParameters: true);

                var info      = SubjectPublicKeyInfo.GetInstance(Asn1Object.FromByteArray(DER.ToArray()));
                var algorithm = info.Algorithm.Algorithm.Id;
                var keyBytes  = info.PublicKey.GetBytes();

                // Elliptic curve keys name their curve in the algorithm parameters,
                // or spell it out as explicit domain parameters.
                if (algorithm == X9ObjectIdentifiers.IdECPublicKey.Id)
                {

                    var parameters = X962Parameters.GetInstance(info.Algorithm.Parameters);

                    String? curveName;

                    if (parameters.IsNamedCurve)
                        curveName = NormalizeCurveName(ECNamedCurveTable.GetName(DerObjectIdentifier.GetInstance(parameters.Parameters)));

                    else
                    {

                        // Explicit parameters are only taken for a curve Chargy knows,
                        // and only when every one of them is that curve's. A key with
                        // parameters of its own is not guessed at, and neither is one
                        // that leaves them to the issuer's certificate (implicitlyCA).
                        curveName = parameters.IsImplicitlyCA
                                        ? null
                                        : NameOfExplicitCurve(X9ECParameters.GetInstance(parameters.Parameters));

                        if (curveName is null)
                            return null;

                    }

                    return new ParsedPublicKey(
                               ChargyAlgorithmName(curveName),
                               "ECC",
                               keyBytes,
                               curveName,
                               algorithm
                           );

                }

                if (algorithm == EdECObjectIdentifiers.id_Ed25519.Id)
                    return new ParsedPublicKey("Ed25519", "EdDSA", keyBytes, null, algorithm);

                if (algorithm == EdECObjectIdentifiers.id_Ed448.Id)
                    return new ParsedPublicKey("Ed448",   "EdDSA", keyBytes, null, algorithm);

                // FIPS 204, as registered by NIST under 2.16.840.1.101.3.4.3.x
                var mlDsa = algorithm switch {
                                "2.16.840.1.101.3.4.3.17"  => "ML-DSA-44",
                                "2.16.840.1.101.3.4.3.18"  => "ML-DSA-65",
                                "2.16.840.1.101.3.4.3.19"  => "ML-DSA-87",
                                _                          => null
                            };

                if (mlDsa is not null)
                    return new ParsedPublicKey(mlDsa, "ML-DSA", keyBytes, null, algorithm);

                return null;

            }
            catch
            {
                return null;
            }

        }

        #endregion

        #region KeyFileTypeOf     (Key)

        /// <summary>
        /// The key type a public key file is reported with, as ChargyCore.TS
        /// names it: "ecPublicKey" with the ANSI X9.62 object identifier for an
        /// elliptic curve key, and "EdDSA" or "ML-DSA" otherwise.
        /// </summary>
        /// <param name="Key">A parsed public key.</param>
        public static OIDInfo KeyFileTypeOf(ParsedPublicKey Key)

            => Key.KeyType == "ECC"
                   ? new OIDInfo("ecPublicKey", X9ObjectIdentifiers.IdECPublicKey.Id)
                   : new OIDInfo(Key.KeyType);

        #endregion

        #region KeyFileAlgorithmOf(Key)

        /// <summary>
        /// The algorithm a public key file is reported with, as ChargyCore.TS
        /// names it.
        ///
        /// ChargyCore.TS names an elliptic curve key after its curve, and knows
        /// four curves by name: secp224k1, secp256r1, secp384r1 and secp521r1.
        /// Every other curve — secp256k1, the secp192 and the brainpool curves —
        /// is "unknown" there, with the curve's object identifier. A key file is
        /// handed on to whatever record it belongs to, so the same name has to
        /// travel here: a verifier that found "secp192r1" here and "unknown"
        /// there would judge the same record differently. The names Chargy uses
        /// for signing ("ECDSA-P256" and friends) stay with
        /// <see cref="ParsedPublicKey.Algorithm"/>.
        /// </summary>
        /// <param name="Key">A parsed public key.</param>
        public static OIDInfo KeyFileAlgorithmOf(ParsedPublicKey Key)
        {

            if (Key.KeyType != "ECC")
                return new OIDInfo(Key.Algorithm, Key.AlgorithmOID);

            var curveOID = Key.CurveName is not null
                               ? ECNamedCurveTable.GetOid(Key.CurveName)?.Id
                               : null;

            return new OIDInfo(
                       Key.CurveName switch {
                           "secp224k1"  => "secp224k1",
                           "secp256r1"  => "secp256r1",
                           "secp384r1"  => "secp384r1",
                           "secp521r1"  => "secp521r1",
                           _            => "unknown"
                       },
                       curveOID ?? Key.AlgorithmOID
                   );

        }

        #endregion

        #region LooksLikeAPublicKeyFile(FileName, Text)

        /// <summary>
        /// Whether the given file looks like a hexadecimal public key file.
        ///
        /// Chargy accepts a public key as a bare hex blob next to a charge
        /// transparency record, so the file name has to carry the intent: a
        /// hexadecimal file that nobody called a public key is far more likely to
        /// be something else.
        /// </summary>
        /// <param name="FileName">The name of the file.</param>
        /// <param name="Text">The contents of the file.</param>
        public static Boolean LooksLikeAPublicKeyFile(String FileName, String Text)
        {

            var fileName = FileName.ToLowerInvariant();

            if (!fileName.Contains("publickey",  StringComparison.Ordinal) &&
                !fileName.Contains("public-key", StringComparison.Ordinal) &&
                !fileName.Contains("public_key", StringComparison.Ordinal))
            {
                return false;
            }

            var hex = WhitespaceRegex().Replace(Text, "");

            return hex.Length >= 80 &&
                   hex.Length % 2 == 0 &&
                   hex.StartsWith("30", StringComparison.OrdinalIgnoreCase) &&
                   HexRegex().IsMatch(hex);

        }

        #endregion

        #region (private) NameOfExplicitCurve(Parameters)

        /// <summary>
        /// The curves that explicit domain parameters are compared against: the
        /// curves Chargy has a verifier for (see ECCurveVerifier), by SEC name.
        /// </summary>
        private static readonly String[] knownCurveNames = [
            "secp192r1", "secp192k1", "secp224k1", "secp256k1",
            "secp256r1", "secp384r1", "secp521r1",
            "brainpoolP256r1", "brainpoolP384r1"
        ];

        /// <summary>
        /// The SEC name of the known curve the given explicit domain parameters
        /// describe, or null when they describe none of them.
        ///
        /// Field, coefficients, generator and order all have to match, and the
        /// cofactor too where the parameters carry one. The generator in particular
        /// is not optional: a key that brings a generator of its own on a
        /// well-known curve can be made to verify a signature its owner never
        /// made — CVE-2020-0601 was exactly that. The seed is ignored, because it
        /// only documents how the curve was found and changes nothing about it.
        /// </summary>
        /// <param name="Parameters">Explicit elliptic curve domain parameters.</param>
        private static String? NameOfExplicitCurve(X9ECParameters Parameters)
        {

            var curve     = Parameters.Curve;
            var generator = Parameters.G.Normalize();

            foreach (var name in knownCurveNames)
            {

                var known          = ECNamedCurveTable.GetByName(name);
                var knownGenerator = known.G.Normalize();

                if (curve.Field.Characteristic.Equals(known.Curve.Field.Characteristic) &&
                    curve.Field.Dimension == known.Curve.Field.Dimension                &&
                    curve.A.ToBigInteger().Equals(known.Curve.A.ToBigInteger())         &&
                    curve.B.ToBigInteger().Equals(known.Curve.B.ToBigInteger())         &&
                    generator.AffineXCoord.ToBigInteger().Equals(knownGenerator.AffineXCoord.ToBigInteger()) &&
                    generator.AffineYCoord.ToBigInteger().Equals(knownGenerator.AffineYCoord.ToBigInteger()) &&
                    Parameters.N.Equals(known.N) &&
                    (Parameters.H is null || Parameters.H.Equals(known.H)))
                {
                    return name;
                }

            }

            return null;

        }

        #endregion

        #region (private) NormalizeCurveName(CurveName)

        /// <summary>
        /// The SEC name of a curve.
        ///
        /// BouncyCastle answers with the ANSI X9.62 spelling for the two curves
        /// that have one — "prime256v1" for secp256r1 — while Chargy names its
        /// curves after SEC throughout.
        /// </summary>
        private static String? NormalizeCurveName(String? CurveName)

            => CurveName switch {
                   "prime192v1"  => "secp192r1",
                   "prime256v1"  => "secp256r1",
                   _             => CurveName
               };

        #endregion

        #region (private) ChargyAlgorithmName(CurveName)

        /// <summary>
        /// The Chargy algorithm name of an elliptic curve.
        ///
        /// The curves the signature suites know are named after their algorithm;
        /// the legacy verification-only curves keep their SEC name, because there
        /// is no signing algorithm to name them after.
        /// </summary>
        private static String ChargyAlgorithmName(String? CurveName)

            => CurveName switch {
                   "secp256k1"  => "ECDSA-secp256k1",
                   "secp256r1"  => "ECDSA-P256",
                   "prime256v1" => "ECDSA-P256",
                   "secp384r1"  => "ECDSA-P384",
                   "secp521r1"  => "ECDSA-P521",
                   null         => "ECDSA",
                   _            => CurveName
               };

        #endregion

        #region (private) Regular expressions

        [GeneratedRegex(@"-----(BEGIN|END)[^-]*-----")]
        private static partial Regex PEMBodyRegex();

        [GeneratedRegex(@"\s+")]
        private static partial Regex WhitespaceRegex();

        [GeneratedRegex("^[0-9a-fA-F]+$")]
        private static partial Regex HexRegex();

        #endregion

    }

}
