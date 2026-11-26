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
    /// One signature algorithm, with everything Chargy needs to verify a charge
    /// transparency record signed with it.
    /// </summary>
    public interface ISignatureSuite
    {

        /// <summary>
        /// The name of the algorithm, as it appears in a charge transparency record.
        /// </summary>
        String             Algorithm          { get; }

        /// <summary>
        /// The signature layout this algorithm uses unless told otherwise.
        /// </summary>
        SignatureEncoding  SignatureEncoding  { get; }

        /// <summary>
        /// Generate a new key pair.
        /// </summary>
        SignatureKeyPair   GenerateKeyPair();

        /// <summary>
        /// The public key belonging to the given private key.
        /// </summary>
        /// <param name="PrivateKey">A private key.</param>
        Byte[]             GetPublicKey     (ReadOnlySpan<Byte> PrivateKey);

        /// <summary>
        /// Whether the given bytes are a usable private key.
        /// </summary>
        /// <param name="PrivateKey">A private key.</param>
        Boolean            IsValidPrivateKey(ReadOnlySpan<Byte> PrivateKey);

        /// <summary>
        /// Whether the given bytes are a usable public key.
        /// </summary>
        /// <param name="PublicKey">A public key.</param>
        Boolean            IsValidPublicKey (ReadOnlySpan<Byte> PublicKey);

        /// <summary>
        /// Sign the given message.
        /// </summary>
        /// <param name="Message">The message, or its hash when <c>Prehashed</c> is set.</param>
        /// <param name="PrivateKey">The private key.</param>
        /// <param name="Options">Optional signing options.</param>
        Byte[]             Sign  (ReadOnlySpan<Byte>  Message,
                                  ReadOnlySpan<Byte>  PrivateKey,
                                  SignatureOptions?   Options = null);

        /// <summary>
        /// Verify the given signature.
        ///
        /// Implementations fail closed: a malformed key, a malformed signature or
        /// any failure while computing returns false rather than throwing, so that
        /// a caller trying several candidate public keys is never interrupted.
        /// </summary>
        /// <param name="Message">The message, or its hash when <c>Prehashed</c> is set.</param>
        /// <param name="Signature">The signature.</param>
        /// <param name="PublicKey">The public key.</param>
        /// <param name="Options">Optional verification options.</param>
        Boolean            Verify(ReadOnlySpan<Byte>  Message,
                                  ReadOnlySpan<Byte>  Signature,
                                  ReadOnlySpan<Byte>  PublicKey,
                                  SignatureOptions?   Options = null);

    }

}
