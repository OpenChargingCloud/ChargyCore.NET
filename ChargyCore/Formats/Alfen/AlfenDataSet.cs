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

namespace cloud.charging.open.chargy.Formats.Alfen
{

    /// <summary>
    /// One signed Alfen meter reading.
    /// </summary>
    internal class AlfenDataSet
    {
        public String   AdapterId          = "";
        public String   AdapterFWVersion   = "";
        public String   AdapterFWChecksum  = "";
        public String   MeterId            = "";
        public String   MeterStatus        = "";
        public String   AdapterStatus      = "";
        public Int32    SecondIndex;
        public String   Timestamp          = "";
        public String   ObisId             = "";
        public UInt16   UnitEncoded;
        public String   Scalar             = "";
        public Decimal  Value;
        public String   UID                = "";
        public Int32    InternalSessionId;
        public Int32    Paging;
        public String   Signature          = "";
    }

}
