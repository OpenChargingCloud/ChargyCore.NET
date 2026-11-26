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

namespace cloud.charging.open.chargy.LiveLink
{

    /// <summary>
    /// One event of a server-sent event stream.
    /// </summary>
    /// <param name="Data">What the event carries.</param>
    /// <param name="EventType">What kind of event this is, when the server said.</param>
    /// <param name="Id">The identification of the event, when the server gave one.</param>
    /// <param name="Retry">How long the server asks a client to wait before reconnecting.</param>
    public readonly record struct ServerSentEvent(String     Data,
                                                  String?    EventType  = null,
                                                  String?    Id         = null,
                                                  TimeSpan?  Retry      = null);

}
