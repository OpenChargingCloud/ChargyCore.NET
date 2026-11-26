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

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// A file together with whatever Chargy managed to make of it: a charge
    /// transparency record, a URL, a public key, or the reason why none of those
    /// worked out.
    /// </summary>
    /// <param name="FileInfo">The file this result belongs to.</param>
    /// <param name="Result">What Chargy made of the file.</param>
    public class ExtendedFileInfo(FileInfo  FileInfo,
                                  Object?   Result = null)
    {

        #region Properties

        /// <summary>
        /// The file this result belongs to.
        /// </summary>
        public FileInfo  FileInfo    { get; }      = FileInfo;

        /// <summary>
        /// What Chargy made of the file: a <see cref="ChargeTransparencyRecord"/>,
        /// a <see cref="ChargeTransparencyLiveLink"/>, a <see cref="SimpleURL"/>,
        /// a <see cref="PublicKey"/>, a <see cref="PublicKeyLookup"/> or a
        /// <see cref="SessionCryptoResult"/> describing what went wrong.
        /// </summary>
        public Object?   Result      { get; set; } = Result;

        #endregion


        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this file result.
        /// </summary>
        public override String ToString()

            => $"{FileInfo.Name}: {Result?.GetType().Name ?? "<no result>"}";

        #endregion


    }

}
