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

using Newtonsoft.Json.Linq;

using org.GraphDefined.Vanaheimr.Illias;

#endregion

namespace cloud.charging.open.chargy.Formats.QIDigital
{

    /// <summary>
    /// A quantity whose numeric shape the DCC schema defers to the SI types.
    /// </summary>
    public class PrimitiveQuantity(I18NString?           Name        = null,
                                   RichContent?          Description = null,
                                   RichContent?          NoQuantity  = null,
                                   IEnumerable<String>?  Chars       = null,
                                   JToken?               Real        = null,
                                   JToken?               Hybrid      = null,
                                   JToken?               Complex     = null,
                                   JToken?               Constant    = null,
                                   JToken?               RealList    = null,
                                   String?               Id          = null,
                                   IEnumerable<String>?  RefIds      = null,
                                   String?               RefType     = null)

        : DCCQuantity(Name, Description, NoQuantity, Chars, Real, Hybrid, Complex, Constant, RealList, Id, RefIds, RefType)

    {

        /// <summary>
        /// Read a primitive quantity out of its JSON.
        /// </summary>
        public new static PrimitiveQuantity Parse(JObject JSON)
        {

            var quantity = DCCQuantity.Parse(JSON);

            return new PrimitiveQuantity(
                       quantity.Name,
                       quantity.Description,
                       quantity.NoQuantity,
                       quantity.Chars,
                       quantity.Real,
                       quantity.Hybrid,
                       quantity.Complex,
                       quantity.Constant,
                       quantity.RealList,
                       quantity.Id,
                       quantity.RefIds,
                       quantity.RefType
                   );

        }

    }

}
