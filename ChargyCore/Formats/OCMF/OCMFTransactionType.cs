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

namespace cloud.charging.open.chargy.Formats.OCMF
{

    /// <summary>
    /// What an OCMF pagination counter counts.
    ///
    /// The counter is prefixed with a letter, and the letter decides what the
    /// document is: "T" counts the charging sessions a meter has signed, "F" the
    /// fiscal readings it has taken on its own. The two are separate sequences,
    /// so a gap in one is not a gap in the other.
    /// </summary>
    public enum OCMFTransactionType
    {

        /// <summary>
        /// Neither — which makes the document unreadable.
        /// </summary>
        Undefined,

        /// <summary>
        /// A charging session, OCMF "T".
        /// </summary>
        Transaction,

        /// <summary>
        /// A fiscal reading, OCMF "F".
        /// </summary>
        Fiscal

    }

}
