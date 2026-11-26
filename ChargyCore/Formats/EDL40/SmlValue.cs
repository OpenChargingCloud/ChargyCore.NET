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
    /// One value of an SML (Smart Message Language) message.
    ///
    /// SML is a tag-length-value encoding: every value announces its own type and
    /// length, and lists simply announce how many values follow. That is all the
    /// structure there is — an SML message carries no field names, so what a value
    /// *means* is decided entirely by the OBIS code that sits next to it.
    /// </summary>
    public abstract class SmlValue
    { }

}
