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

// Hermod's URL and Chargy's SimpleURL parameter share the name "URL".

#endregion

namespace cloud.charging.open.chargy.IO
{

    /// <summary>
    /// Asks a URL what it has to offer.
    ///
    /// A QR code on a charging station often holds nothing but a link. Following
    /// it turns a bare address into something an application can act on — but it
    /// also tells the operator that this particular EV driver is looking at this
    /// particular charging session, which is precisely the kind of observation
    /// transparency software should not force on anyone. Resolution is therefore
    /// off unless the application asks for it.
    /// </summary>
    public interface IURLResolver
    {

        /// <summary>
        /// Find out what the given URL serves.
        /// </summary>
        /// <param name="URL">A URL.</param>
        /// <param name="CancellationToken">An optional token to cancel this request.</param>
        Task<SimpleURL> ResolveURL(SimpleURL          URL,
                                   CancellationToken  CancellationToken = default);

    }

}
