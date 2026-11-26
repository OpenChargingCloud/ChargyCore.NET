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
    /// How relevant a piece of information is for understanding a charging bill.
    /// </summary>
    public enum InformationRelevance
    {

        /// <summary>
        /// Not known.
        /// </summary>
        Unknown,

        /// <summary>
        /// Not relevant and not shown.
        /// </summary>
        Ignored,

        /// <summary>
        /// Shown, but not part of the billing.
        /// </summary>
        Informative,

        /// <summary>
        /// Part of the billing.
        /// </summary>
        Important

    }


    /// <summary>
    /// Extension methods for information relevances.
    /// </summary>
    public static class InformationRelevanceExtensions
    {

        #region TryParse(Text, out InformationRelevance)

        /// <summary>
        /// Try to parse the given text as an information relevance.
        /// </summary>
        /// <param name="Text">A text representation of an information relevance.</param>
        /// <param name="InformationRelevance">The parsed information relevance.</param>
        public static Boolean TryParse(String Text, out InformationRelevance InformationRelevance)

            => Enum.TryParse(Text.Trim(), out InformationRelevance);

        #endregion

        #region TryParse(Text)

        /// <summary>
        /// Try to parse the given text as an information relevance.
        /// </summary>
        /// <param name="Text">A text representation of an information relevance.</param>
        public static InformationRelevance? TryParse(String Text)

            => TryParse(Text, out var relevance)
                   ? relevance
                   : null;

        #endregion

        #region AsText  (this InformationRelevance)

        /// <summary>
        /// The wire representation of the given information relevance.
        /// </summary>
        /// <param name="InformationRelevance">An information relevance.</param>
        public static String AsText(this InformationRelevance InformationRelevance)

            => InformationRelevance.ToString();

        #endregion

    }

}
