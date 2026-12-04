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

namespace cloud.charging.open.chargy.Crypto
{

    /// <summary>
    /// A SubjectPublicKeyInfo (RFC 5280) as the strict DER decoder read it.
    ///
    /// SubjectPublicKeyInfo ::= SEQUENCE { algorithm AlgorithmIdentifier, subjectPublicKey BIT STRING }
    /// </summary>
    /// <param name="AlgorithmOID">The object identifier of the algorithm, e.g. "1.2.840.10045.2.1".</param>
    /// <param name="ParameterOID">The object identifier among the algorithm parameters, e.g. the named curve of an EC key.</param>
    /// <param name="UnusedBits">The number of unused bits of the BIT STRING, which is always zero here.</param>
    /// <param name="PublicKey">The key material: the bytes of the BIT STRING after its unused bits byte.</param>
    /// <param name="ExplicitParameters">
    /// The complete DER encoding of explicit domain parameters, when the caller allowed
    /// them and the key carried them instead of a named curve.
    /// </param>
    public sealed class DERSubjectPublicKeyInfo(String   AlgorithmOID,
                                                String?  ParameterOID,
                                                Byte     UnusedBits,
                                                Byte[]   PublicKey,
                                                Byte[]?  ExplicitParameters = null)
    {

        #region Properties

        /// <summary>
        /// The object identifier of the algorithm, e.g. "1.2.840.10045.2.1".
        /// </summary>
        public String                 AlgorithmOID          { get; } = AlgorithmOID;

        /// <summary>
        /// The object identifier among the algorithm parameters, e.g. the named
        /// curve of an EC key, or null when there is none.
        /// </summary>
        public String?                ParameterOID          { get; } = ParameterOID;

        /// <summary>
        /// The algorithm and, when present, the parameter object identifier,
        /// in this order. This is "oids" of ChargyCore.TS.
        /// </summary>
        public IReadOnlyList<String>  OIDs                  { get; } = ParameterOID is not null
                                                                           ? [ AlgorithmOID, ParameterOID ]
                                                                           : [ AlgorithmOID ];

        /// <summary>
        /// The number of unused bits of the BIT STRING, which is always zero here.
        /// </summary>
        public Byte                   UnusedBits            { get; } = UnusedBits;

        /// <summary>
        /// The key material: the bytes of the BIT STRING after its unused bits byte.
        /// </summary>
        public Byte[]                 PublicKey             { get; } = PublicKey;

        /// <summary>
        /// The complete DER encoding of explicit domain parameters, when the caller
        /// allowed them and the key carried them instead of a named curve.
        /// </summary>
        public Byte[]?                ExplicitParameters    { get; } = ExplicitParameters;

        #endregion


        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this SubjectPublicKeyInfo.
        /// </summary>
        public override String ToString()

            => $"{String.Join(" / ", OIDs)}: {Convert.ToHexStringLower(PublicKey)}";

        #endregion

    }

}
