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

#endregion

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// Helpers for the repeating list shapes of a charge transparency record.
    /// </summary>
    internal static class TransparencySoftwareList
    {

        #region Parse(JSON)

        /// <summary>
        /// The transparency software entries of the given JSON array.
        /// </summary>
        /// <param name="JSON">A JSON array of transparency software.</param>
        internal static List<TransparencySoftware> Parse(JToken? JSON)
        {

            var software = new List<TransparencySoftware>();

            if (JSON is JArray softwareArray)
                foreach (var softwareJSON in softwareArray.OfType<JObject>())
                    if (TransparencySoftware.TryParse(softwareJSON, out var singleSoftware))
                        software.Add(singleSoftware!);

            return software;

        }

        #endregion

    }

}
