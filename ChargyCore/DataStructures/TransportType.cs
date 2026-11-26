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
    /// How a live link delivers its charge transparency data.
    /// </summary>
    public enum TransportType
    {

        /// <summary>
        /// Plain HTTPS requests.
        /// </summary>
        HTTPS,

        /// <summary>
        /// HTTP Server-Sent Events.
        /// </summary>
        HTTPSSE,

        /// <summary>
        /// A WebSocket connection.
        /// </summary>
        WebSocket

    }


    /// <summary>
    /// Extension methods for live link transport types.
    /// </summary>
    public static class TransportTypeExtensions
    {

        #region TryParse(Text, out TransportType)

        /// <summary>
        /// Try to parse the given text as a transport type.
        /// </summary>
        /// <param name="Text">A text representation of a transport type.</param>
        /// <param name="TransportType">The parsed transport type.</param>
        public static Boolean TryParse(String Text, out TransportType TransportType)
        {

            switch (Text.Trim())
            {

                case "https":
                    TransportType = TransportType.HTTPS;
                    return true;

                case "httpSSE":
                    TransportType = TransportType.HTTPSSE;
                    return true;

                case "websocket":
                    TransportType = TransportType.WebSocket;
                    return true;

                default:
                    TransportType = TransportType.HTTPS;
                    return false;

            }

        }

        #endregion

        #region AsText  (this TransportType)

        /// <summary>
        /// The wire representation of the given transport type.
        /// </summary>
        /// <param name="TransportType">A transport type.</param>
        public static String AsText(this TransportType TransportType)

            => TransportType switch {
                   TransportType.HTTPSSE    => "httpSSE",
                   TransportType.WebSocket  => "websocket",
                   _                        => "https"
               };

        #endregion

    }

}
