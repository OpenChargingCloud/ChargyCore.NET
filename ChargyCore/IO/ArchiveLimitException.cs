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

namespace cloud.charging.open.chargy.IO
{

    /// <summary>
    /// An archive that would unpack into more entries or more bytes than Chargy
    /// is willing to hold, or that nests deeper than it is willing to follow.
    ///
    /// A few kilobytes of crafted ZIP, gzip or bzip2 can expand into gigabytes
    /// (a "decompression bomb"). The limits stop that while the data is still
    /// being decompressed, not after it has filled the memory. This is its own
    /// exception type so that it is never mistaken for an ordinary damaged entry,
    /// which the readers skip rather than give up on.
    /// </summary>
    /// <param name="Message">What limit was exceeded, as ChargyCore.TS words it.</param>
    public class ArchiveLimitException(String Message)

        : IOException(Message)

    { }

}
