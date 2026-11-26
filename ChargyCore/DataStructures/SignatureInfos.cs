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
    /// How an energy meter signs its measurements: which hash, which algorithm,
    /// which curve, and how the resulting signature is encoded.
    ///
    /// The five enums below exist only to describe this, which is why they live
    /// in the same file.
    /// </summary>
    /// <param name="Hash">The hash algorithm.</param>
    /// <param name="Algorithm">The signature algorithm.</param>
    /// <param name="Curve">The elliptic curve.</param>
    /// <param name="Format">The signature format.</param>
    /// <param name="HashTruncation">An optional number of bits the hash is truncated to.</param>
    /// <param name="Encoding">An optional encoding of the signature.</param>
    public class SignatureInfos(CryptoHashAlgorithm  Hash,
                                CryptoAlgorithm      Algorithm,
                                ECCurve              Curve,
                                SignatureFormat      Format,
                                UInt16?              HashTruncation  = null,
                                DataEncoding?        Encoding        = null)
    {

        #region Properties

        /// <summary>
        /// The hash algorithm.
        /// </summary>
        public CryptoHashAlgorithm  Hash              { get; } = Hash;

        /// <summary>
        /// The signature algorithm.
        /// </summary>
        public CryptoAlgorithm      Algorithm         { get; } = Algorithm;

        /// <summary>
        /// The elliptic curve.
        /// </summary>
        public ECCurve              Curve             { get; } = Curve;

        /// <summary>
        /// The signature format.
        /// </summary>
        public SignatureFormat      Format            { get; } = Format;

        /// <summary>
        /// An optional number of bits the hash is truncated to.
        /// </summary>
        public UInt16?              HashTruncation    { get; } = HashTruncation;

        /// <summary>
        /// An optional encoding of the signature.
        /// </summary>
        public DataEncoding?        Encoding          { get; } = Encoding;

        #endregion


        #region (static) TryParse(JSON, out SignatureInfos)

        /// <summary>
        /// Try to parse the given JSON as signature information.
        /// </summary>
        /// <param name="JSON">A JSON representation of signature information.</param>
        /// <param name="SignatureInfos">The parsed signature information.</param>
        public static Boolean TryParse(JObject JSON, out SignatureInfos? SignatureInfos)
        {

            SignatureInfos = null;

            if (!CryptoHashAlgorithmExtensions.TryParse(JSON["hash"]?.     Value<String>() ?? "", out var hash)      ||
                !CryptoAlgorithmExtensions.    TryParse(JSON["algorithm"]?.Value<String>() ?? "", out var algorithm) ||
                !ECCurveExtensions.            TryParse(JSON["curve"]?.    Value<String>() ?? "", out var curve)     ||
                !SignatureFormatExtensions.    TryParse(JSON["format"]?.   Value<String>() ?? "", out var format))
            {
                return false;
            }

            SignatureInfos = new SignatureInfos(
                                 hash,
                                 algorithm,
                                 curve,
                                 format,
                                 JSON["hashTruncation"]?.Value<UInt16>(),
                                 DataEncodingExtensions.TryParse(JSON["encoding"]?.Value<String>() ?? "")
                             );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this signature information.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(
                           new JProperty("hash",       Hash.     AsText()),
                           new JProperty("algorithm",  Algorithm.AsText()),
                           new JProperty("curve",      Curve.    AsText()),
                           new JProperty("format",     Format.   AsText())
                       );

            if (HashTruncation.HasValue)
                json.Add(new JProperty("hashTruncation",  HashTruncation.Value));

            if (Encoding.HasValue)
                json.Add(new JProperty("encoding",        Encoding.Value.AsText()));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this signature information.
        /// </summary>
        public override String ToString()

            => $"{Algorithm.AsText()} {Curve.AsText()}, {Hash.AsText()}, {Format.AsText()}";

        #endregion


    }

}
