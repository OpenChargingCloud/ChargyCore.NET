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

namespace cloud.charging.open.chargy.IO
{

    /// <summary>
    /// A charge transparency data format written as text, e.g. OCMF or the Alfen
    /// format an EV driver reads off a charging station's display.
    /// </summary>
    public interface ITextChargeTransparencyFormat : IChargeTransparencyFormat
    {

        /// <summary>
        /// Whether this format recognises the given text as its own.
        /// </summary>
        /// <param name="Text">The contents of a file.</param>
        Boolean CanParse(String Text);

        /// <summary>
        /// Try to read a charge transparency record from text.
        /// </summary>
        /// <param name="Text">The contents of a file.</param>
        /// <param name="PublicKeyHEX">
        /// An optional public key that arrived alongside the data, because these
        /// formats routinely carry no key of their own.
        /// </param>
        Object TryParseText(String   Text,
                            String?  PublicKeyHEX = null);

        /// <summary>
        /// Try to read a charge transparency record from text that arrived together
        /// with several public key files. Nobody said which of them belongs to it.
        ///
        /// A format that cannot tell either gets a key only when there is just one.
        /// </summary>
        /// <param name="Text">The contents of a file.</param>
        /// <param name="PublicKeysHEX">The public keys, hexadecimal.</param>
        Object TryParseTextWithAnyOf(String                 Text,
                                     IReadOnlyList<String>  PublicKeysHEX)

            => TryParseText(
                   Text,
                   PublicKeysHEX.Count == 1
                       ? PublicKeysHEX[0]
                       : null
               );

    }

}
