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
    /// A signature key pair.
    /// </summary>
    /// <param name="Algorithm">The signature algorithm.</param>
    /// <param name="PrivateKey">The private key.</param>
    /// <param name="PublicKey">The public key.</param>
    public class SignatureKeyPair(String  Algorithm,
                                  Byte[]  PrivateKey,
                                  Byte[]  PublicKey)
    {

        /// <summary>
        /// The signature algorithm.
        /// </summary>
        public String  Algorithm     { get; } = Algorithm;

        /// <summary>
        /// The private key.
        /// </summary>
        public Byte[]  PrivateKey    { get; } = PrivateKey;

        /// <summary>
        /// The public key.
        /// </summary>
        public Byte[]  PublicKey     { get; } = PublicKey;

    }

}
