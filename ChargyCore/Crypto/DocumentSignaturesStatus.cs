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
    /// How a document as a whole came out.
    /// </summary>
    public enum DocumentSignaturesStatus
    {

        /// <summary>
        /// No "signatures" array, or an empty one: nothing to verify.
        /// </summary>
        Unsigned,

        /// <summary>
        /// Every signature verified.
        /// </summary>
        AllValid,

        /// <summary>
        /// At least one verified and at least one did not.
        /// </summary>
        SomeValid,

        /// <summary>
        /// Signatures are present, but not one of them verified.
        /// </summary>
        NoneValid

    }


    /// <summary>
    /// Extension methods for <see cref="DocumentSignaturesStatus"/>.
    /// </summary>
    public static class DocumentSignaturesStatusExtensions
    {

        /// <summary>
        /// The text ChargyCore.TS uses for the given status, e.g. in JSON.
        /// </summary>
        /// <param name="Status">A status.</param>
        public static String AsText(this DocumentSignaturesStatus Status)

            => Status switch {
                   DocumentSignaturesStatus.Unsigned        => "unsigned",
                   DocumentSignaturesStatus.AllValid        => "allValid",
                   DocumentSignaturesStatus.SomeValid       => "someValid",
                   DocumentSignaturesStatus.NoneValid       => "noneValid",
                   _                                        => Status.ToString()
               };

    }

}
