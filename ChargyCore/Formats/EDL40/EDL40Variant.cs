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

namespace cloud.charging.open.chargy.Formats.EDL40
{

    /// <summary>
    /// Which of the two SML layouts a document uses.
    /// </summary>
    public enum EDL40Variant
    {

        /// <summary>
        /// The EDL40 layout: one signed meter reading per message.
        /// </summary>
        EDL_40_P,

        /// <summary>
        /// The ISA layout: a start and a stop reading in one message.
        /// </summary>
        ISA_EDL_40_P

    }


    /// <summary>
    /// Extension methods for the EDL40 layouts.
    /// </summary>
    public static class EDL40VariantExtensions
    {

        /// <summary>
        /// The wire representation of the given layout.
        /// </summary>
        /// <param name="Variant">An EDL40 layout.</param>
        public static String AsText(this EDL40Variant Variant)

            => Variant.ToString();

    }

}
