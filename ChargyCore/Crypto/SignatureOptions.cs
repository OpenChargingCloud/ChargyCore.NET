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
    /// Options for a single signing or verification operation.
    /// </summary>
    /// <param name="Context">
    /// An optional context string, for the algorithms that take one:
    /// Ed25519ctx, Ed448 and ML-DSA.
    ///
    /// It separates domains and nothing else. A signature made under one context
    /// does not verify under another, so a signature meant to vouch for a charging
    /// record cannot be replayed as vouching for something else — the arithmetic
    /// fails rather than a policy check being expected to notice.
    ///
    /// It is <b>not</b> an identity and must not be used as one. Everyone holding
    /// the key can sign under any context they like, so a context naming a person,
    /// a device or a department proves only what the signer chose to claim. Two
    /// signers sharing one key stay indistinguishable, and worse than if the name
    /// had been written into the message: a context travels out of band, so a
    /// verifier who guesses it wrongly is told "invalid signature" and cannot tell
    /// that apart from a forgery. Who signed is a question for one key per signer
    /// and the public key infrastructure that binds a key to its owner.
    /// </param>
    /// <param name="Prehashed">
    /// Whether <c>Message</c> is already the hash to be signed rather than the
    /// message itself. Only meaningful for ECDSA — the pre-hash variants of EdDSA
    /// and ML-DSA are separate algorithms and must be selected by name.
    /// </param>
    /// <param name="LowS">
    /// Whether an ECDSA signature must use the lower of the two equivalent s
    /// values. Signing normalizes to low s by default; verification does not
    /// require it, because energy meters in the field produced both.
    /// </param>
    /// <param name="Encoding">The signature layout; defaults to the suite's own.</param>
    public class SignatureOptions(Byte[]?             Context    = null,
                                  Boolean?            Prehashed  = null,
                                  Boolean?            LowS       = null,
                                  SignatureEncoding?  Encoding   = null)
    {

        /// <summary>
        /// An optional context string.
        /// </summary>
        public Byte[]?             Context      { get; } = Context;

        /// <summary>
        /// Whether the message is already a hash.
        /// </summary>
        public Boolean?            Prehashed    { get; } = Prehashed;

        /// <summary>
        /// Whether an ECDSA signature must use the lower s value.
        /// </summary>
        public Boolean?            LowS         { get; } = LowS;

        /// <summary>
        /// The signature layout.
        /// </summary>
        public SignatureEncoding?  Encoding     { get; } = Encoding;

    }

}
