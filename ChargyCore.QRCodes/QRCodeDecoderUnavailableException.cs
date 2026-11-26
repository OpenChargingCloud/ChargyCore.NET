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

namespace cloud.charging.open.chargy.qrcodes
{

    /// <summary>
    /// The QR code decoder could not run at all.
    ///
    /// Thrown when the native image decoding library is missing or does not match
    /// the running platform. This is deliberately not reported as "no QR code
    /// found": a deployment problem must never be dressed up as a verdict about
    /// an EV driver's charging receipt.
    /// </summary>
    /// <param name="InnerException">The platform error that made the decoder unavailable.</param>
    public class QRCodeDecoderUnavailableException(Exception InnerException)

        : Exception($"The QR code decoder could not run: {InnerException.Message} " +
                     "Is the SkiaSharp native library for this platform present?",
                    InnerException);

}
