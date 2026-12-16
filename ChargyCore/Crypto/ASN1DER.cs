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

using System.Text;

using Org.BouncyCastle.Math;

#endregion

namespace cloud.charging.open.chargy.Crypto
{

    /// <summary>
    /// A strict ASN.1 DER decoder for the two structures charge transparency
    /// records carry: a SubjectPublicKeyInfo (RFC 5280) and an ECDSA-Sig-Value
    /// (RFC 3279, SEC 1). This is "ASN1.ts" of ChargyCore.TS.
    ///
    /// BouncyCastle reads both too, but it reads BER: indefinite lengths, lengths
    /// with leading zeroes, integers with redundant sign bytes and bytes after the
    /// end are all accepted. Every one of them gives the same signature or key a
    /// second spelling, and a second spelling of signed evidence is exactly what a
    /// verifier must not accept. So the bytes are checked here first, and only
    /// what is canonical DER is handed on.
    ///
    /// Every method throws a <see cref="FormatException"/> with the message
    /// ChargyCore.TS uses, so a test or a bug report reads the same in both.
    /// </summary>
    public static class ASN1DER
    {

        #region Data

        private const Byte   TagInteger           = 0x02;
        private const Byte   TagBitString         = 0x03;
        private const Byte   TagNull              = 0x05;
        private const Byte   TagObjectIdentifier  = 0x06;
        private const Byte   TagSequence          = 0x30;

        /// <summary>
        /// The largest integer a JavaScript number holds exactly, 2^53 - 1. An
        /// object identifier component above it overflows in ChargyCore.TS, and
        /// is refused here at the same point so that both agree on every input.
        /// </summary>
        private const UInt64 MaxSafeInteger       = 9007199254740991UL;

        #endregion


        #region DecodeSubjectPublicKeyInfo(DER)

        /// <summary>
        /// Decode a DER encoded SubjectPublicKeyInfo.
        ///
        /// The algorithm parameters may be absent, a NULL or an object identifier
        /// (the named curve of an EC key); anything else is refused.
        /// </summary>
        /// <param name="DER">A DER encoded SubjectPublicKeyInfo.</param>
        /// <exception cref="FormatException">When the bytes are not a SubjectPublicKeyInfo in canonical DER.</exception>
        public static DERSubjectPublicKeyInfo DecodeSubjectPublicKeyInfo(ReadOnlySpan<Byte> DER)

            => DecodeSubjectPublicKeyInfo(DER, AllowExplicitParameters: false);

        #endregion

        #region DecodeSubjectPublicKeyInfo(DER, AllowExplicitParameters)

        /// <summary>
        /// Decode a DER encoded SubjectPublicKeyInfo, optionally also accepting
        /// explicit elliptic curve domain parameters in place of a named curve.
        ///
        /// ChargyCore.TS refuses explicit parameters altogether. This port reads them
        /// for the curves it verifies on (see PublicKeyParser), so the structure is
        /// checked to be canonical DER here, and whether the parameters really
        /// describe a known curve is decided there.
        /// </summary>
        /// <param name="DER">A DER encoded SubjectPublicKeyInfo.</param>
        /// <param name="AllowExplicitParameters">Whether a SEQUENCE of explicit domain parameters is accepted.</param>
        /// <exception cref="FormatException">When the bytes are not a SubjectPublicKeyInfo in canonical DER.</exception>
        public static DERSubjectPublicKeyInfo DecodeSubjectPublicKeyInfo(ReadOnlySpan<Byte>  DER,
                                                                         Boolean             AllowExplicitParameters)
        {

            var (outerTag, outerStart, outerLength, outerNext) = ReadElement(DER, 0);

            if (outerTag != TagSequence)
                throw new FormatException("SubjectPublicKeyInfo must start with an ASN.1 SEQUENCE.");

            if (outerNext != DER.Length)
                throw new FormatException("SubjectPublicKeyInfo contains trailing data.");

            var outer = DER.Slice(outerStart, outerLength);

            #region AlgorithmIdentifier ::= SEQUENCE { algorithm OBJECT IDENTIFIER, parameters ANY OPTIONAL }

            var (algorithmTag, algorithmStart, algorithmLength, algorithmNext) = ReadElement(outer, 0);

            if (algorithmTag != TagSequence)
                throw new FormatException("SubjectPublicKeyInfo must begin with an AlgorithmIdentifier SEQUENCE.");

            var algorithm = outer.Slice(algorithmStart, algorithmLength);

            var (oidTag, oidStart, oidLength, oidNext) = ReadElement(algorithm, 0);

            if (oidTag != TagObjectIdentifier)
                throw new FormatException("AlgorithmIdentifier must start with an OBJECT IDENTIFIER.");

            var     algorithmOID        = DecodeOID(algorithm.Slice(oidStart, oidLength));
            String? parameterOID        = null;
            Byte[]? explicitParameters  = null;

            if (oidNext < algorithm.Length)
            {

                var (parameterTag, parameterStart, parameterLength, parameterNext) = ReadElement(algorithm, oidNext);

                if (parameterNext != algorithm.Length)
                    throw new FormatException("AlgorithmIdentifier contains unexpected trailing parameters.");

                if (parameterTag == TagObjectIdentifier)
                    parameterOID = DecodeOID(algorithm.Slice(parameterStart, parameterLength));

                else if (parameterTag == TagSequence && AllowExplicitParameters)
                    explicitParameters = algorithm[oidNext..parameterNext].ToArray();

                else if (parameterTag != TagNull || parameterLength != 0)
                    throw new FormatException("Unsupported AlgorithmIdentifier parameter in SubjectPublicKeyInfo.");

            }

            #endregion

            #region subjectPublicKey BIT STRING

            var (bitStringTag, bitStringStart, bitStringLength, bitStringNext) = ReadElement(outer, algorithmNext);

            if (bitStringTag != TagBitString)
                throw new FormatException("SubjectPublicKeyInfo must contain a BIT STRING.");

            if (bitStringNext != outer.Length)
                throw new FormatException("SubjectPublicKeyInfo contains trailing fields.");

            if (bitStringLength == 0)
                throw new FormatException("SubjectPublicKeyInfo BIT STRING is empty.");

            var unusedBits = outer[bitStringStart];

            if (unusedBits != 0)
                throw new FormatException("SubjectPublicKeyInfo BIT STRING has unused bits.");

            if (bitStringLength == 1)
                throw new FormatException("SubjectPublicKeyInfo contains no key material.");

            #endregion

            return new DERSubjectPublicKeyInfo(
                       algorithmOID,
                       parameterOID,
                       unusedBits,
                       outer.Slice(bitStringStart + 1, bitStringLength - 1).ToArray(),
                       explicitParameters
                   );

        }

        #endregion

        #region DecodeECDSASignature      (DER)

        /// <summary>
        /// Decode a DER encoded ECDSA signature.
        ///
        /// Both integers have to be minimally encoded and strictly positive, and
        /// nothing may follow them: each of those is a second spelling of the same
        /// signature otherwise.
        /// </summary>
        /// <param name="DER">A DER encoded ECDSA signature.</param>
        /// <exception cref="FormatException">When the bytes are not an ECDSA signature in canonical DER.</exception>
        public static DERECDSASignature DecodeECDSASignature(ReadOnlySpan<Byte> DER)
        {

            var (outerTag, outerStart, outerLength, outerNext) = ReadElement(DER, 0);

            if (outerTag != TagSequence)
                throw new FormatException("ECDSA signature must start with an ASN.1 SEQUENCE.");

            if (outerNext != DER.Length)
                throw new FormatException("ECDSA signature contains trailing data.");

            var outer = DER.Slice(outerStart, outerLength);

            var (rTag, rStart, rLength, rNext) = ReadElement(outer, 0);

            if (rTag != TagInteger)
                throw new FormatException("ECDSA signature must start with an INTEGER r.");

            var (sTag, sStart, sLength, sNext) = ReadElement(outer, rNext);

            if (sTag != TagInteger)
                throw new FormatException("ECDSA signature must contain an INTEGER s.");

            if (sNext != outer.Length)
                throw new FormatException("ECDSA signature contains trailing fields.");

            return new DERECDSASignature(
                       DecodePositiveInteger(outer.Slice(rStart, rLength)),
                       DecodePositiveInteger(outer.Slice(sStart, sLength))
                   );

        }

        #endregion


        #region (private) ReadLength           (Bytes, Offset)

        /// <summary>
        /// Read the length field starting at the given offset.
        /// </summary>
        /// <returns>The length of the value and the number of bytes of the length field.</returns>
        private static (Int64 Length, Int32 Size) ReadLength(ReadOnlySpan<Byte>  Bytes,
                                                             Int32               Offset)
        {

            if (Offset >= Bytes.Length)
                throw new FormatException("Truncated ASN.1 DER length.");

            var first = Bytes[Offset];

            if (first < 0x80)
                return (first, 1);

            var count = first & 0x7f;

            // Indefinite length (0) is forbidden in DER, and a length of more than
            // four bytes exceeds any valid key or signature structure.
            if (count == 0 || count > 4)
                throw new FormatException("Unsupported ASN.1 DER length encoding.");

            if (Offset + 1 >= Bytes.Length)
                throw new FormatException("Truncated ASN.1 DER length.");

            // DER requires the minimal encoding: no leading zero byte...
            if (Bytes[Offset + 1] == 0)
                throw new FormatException("Non-minimal ASN.1 DER length encoding.");

            var length = 0L;

            for (var index = 1; index <= count; index++)
            {

                if (Offset + index >= Bytes.Length)
                    throw new FormatException("Truncated ASN.1 DER length.");

                length = (length * 256) + Bytes[Offset + index];

            }

            // ..., and the short form for everything below 128.
            if (length < 0x80)
                throw new FormatException("Non-minimal ASN.1 DER long-form length.");

            return (length, count + 1);

        }

        #endregion

        #region (internal) ReadElement         (Bytes, Offset)

        /// <summary>
        /// Read the tag, length and value position of the element at the given offset.
        /// </summary>
        /// <returns>The tag, where its value starts, how long it is, and where the next element starts.</returns>
        internal static (Byte Tag, Int32 ValueStart, Int32 ValueLength, Int32 NextOffset) ReadElement(ReadOnlySpan<Byte>  Bytes,
                                                                                                    Int32               Offset)
        {

            if (Offset >= Bytes.Length)
                throw new FormatException("Truncated ASN.1 DER element.");

            var tag              = Bytes[Offset];
            var (length, size)   = ReadLength(Bytes, Offset + 1);
            var valueStart       = Offset + 1 + size;
            var nextOffset       = valueStart + length;

            if (nextOffset > Bytes.Length)
                throw new FormatException("Truncated ASN.1 DER value.");

            return (tag, valueStart, (Int32) length, (Int32) nextOffset);

        }

        #endregion

        #region (internal) DecodeOID           (Bytes)

        /// <summary>
        /// Decode the value of an OBJECT IDENTIFIER into its dotted form.
        /// </summary>
        internal static String DecodeOID(ReadOnlySpan<Byte> Bytes)
        {

            if (Bytes.Length == 0)
                throw new FormatException("Empty ASN.1 OBJECT IDENTIFIER.");

            var text    = new StringBuilder();
            var offset  = 0;
            var first   = true;

            while (offset < Bytes.Length)
            {

                // X.690 §8.19.2: a subidentifier must be minimally encoded, so
                // it never starts with 0x80.
                if (Bytes[offset] == 0x80)
                    throw new FormatException("Non-minimal ASN.1 OBJECT IDENTIFIER subidentifier.");

                var  value = 0UL;
                Byte current;

                do
                {

                    if (offset >= Bytes.Length)
                        throw new FormatException("Truncated ASN.1 OBJECT IDENTIFIER subidentifier.");

                    current = Bytes[offset++];
                    value   = (value * 128) + (UInt64) (current & 0x7f);

                    if (value > MaxSafeInteger)
                        throw new FormatException("ASN.1 OBJECT IDENTIFIER component overflow.");

                }
                while ((current & 0x80) != 0);

                if (first)
                {

                    // The first subidentifier holds the first two components.
                    text.Append(value < 40 ? "0." + value
                              : value < 80 ? "1." + (value - 40)
                              :              "2." + (value - 80));

                    first = false;

                }
                else
                    text.Append('.').Append(value);

            }

            return text.ToString();

        }

        #endregion

        #region (private) DecodePositiveInteger(Bytes)

        /// <summary>
        /// Decode the value of an INTEGER that has to be strictly positive, as both
        /// halves of an ECDSA signature have to be.
        /// </summary>
        private static BigInteger DecodePositiveInteger(ReadOnlySpan<Byte> Bytes)
        {

            if (Bytes.Length == 0)
                throw new FormatException("Empty ASN.1 DER INTEGER.");

            // The sign bit set means a negative integer.
            if ((Bytes[0] & 0x80) != 0)
                throw new FormatException("Negative ASN.1 DER INTEGER is not valid for ECDSA.");

            // A leading zero byte is only valid in front of a set high bit.
            if (Bytes.Length > 1 && Bytes[0] == 0x00 && (Bytes[1] & 0x80) == 0)
                throw new FormatException("Non-minimal ASN.1 DER INTEGER encoding.");

            var value = new BigInteger(1, Bytes.ToArray());

            if (value.SignValue <= 0)
                throw new FormatException("ECDSA signature integer must be strictly positive.");

            return value;

        }

        #endregion

    }

}
