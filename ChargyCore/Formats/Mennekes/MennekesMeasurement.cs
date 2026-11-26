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

using System.Xml.Linq;

#endregion

namespace cloud.charging.open.chargy.Formats.Mennekes
{

    /// <summary>
    /// One signed reading of a Mennekes EDL40 charging station.
    /// </summary>
    public class MennekesMeasurement
    {

        #region Properties

        /// <summary>
        /// When the driver authorized, if this reading states it separately.
        /// </summary>
        public String?  TimestampCustomerIdent    { get; init; }

        /// <summary>
        /// When the value was measured, in the meter's own local time.
        /// </summary>
        public required String  Timestamp         { get; init; }

        /// <summary>
        /// The signature over the reading, hexadecimal.
        /// </summary>
        public required String  Signature         { get; init; }

        /// <summary>
        /// The event counter of the meter.
        /// </summary>
        public required Int64   EventCounter      { get; init; }

        /// <summary>
        /// The status word of the meter.
        /// </summary>
        public required Int64   MeterStatus       { get; init; }

        /// <summary>
        /// The reading itself.
        /// </summary>
        public required Int64   Value             { get; init; }

        /// <summary>
        /// The power of ten the reading is scaled by.
        /// </summary>
        public required Int32   Scaler            { get; init; }

        /// <summary>
        /// The pagination counter of the meter.
        /// </summary>
        public required Int64   Pagination        { get; init; }

        /// <summary>
        /// How many seconds the meter has been in operation.
        /// </summary>
        public required Int64   SecondIndex       { get; init; }

        #endregion

        #region SignatureRS

        /// <summary>
        /// The signature as its two integers.
        ///
        /// A Mennekes signature is 48 bytes — r and s, 24 each on secp192r1 — or
        /// 50, where the two extra bytes are not part of the signature at all:
        /// they belong inside the signed block, and only the first 48 are checked.
        /// </summary>
        public SignatureRS SignatureRS
        {
            get
            {

                var signature = Signature.Length == 100
                                    ? Signature[..96]
                                    : Signature;

                return new SignatureRS(
                           signature.Length >= 96 ? signature[..48]   : signature,
                           signature.Length >= 96 ? signature[48..96] : "",
                           Value:      signature,
                           Algorithm:  CryptoAlgorithm.ECC.AsText(),
                           Format:     SignatureFormat.RS.AsText()
                       );

            }
        }

        #endregion

        #region (static) Parse(Element)

        /// <summary>
        /// Read one signed reading out of its XML element.
        /// </summary>
        /// <param name="Element">A "MeasurementStart" or "MeasurementEnd" element.</param>
        /// <exception cref="MennekesValidationException">When a field is missing or not a number.</exception>
        public static MennekesMeasurement Parse(XElement Element)

            => new () {
                   TimestampCustomerIdent  = MennekesChargingProcess.OptionalText(Element, "TimestampCustomerIdent"),
                   Timestamp               = MennekesChargingProcess.RequiredText(Element, "Timestamp"),
                   Signature               = ChargyLib.CleanHex(MennekesChargingProcess.RequiredText(Element, "Signature")),
                   EventCounter            = MennekesChargingProcess.RequiredNumber(Element, "EventCounter"),
                   MeterStatus             = MennekesChargingProcess.RequiredNumber(Element, "MeterStatus"),
                   Value                   = MennekesChargingProcess.RequiredNumber(Element, "Value"),
                   Scaler                  = (Int32) MennekesChargingProcess.RequiredNumber(Element, "Scaler"),
                   Pagination              = MennekesChargingProcess.RequiredNumber(Element, "Pagination"),
                   SecondIndex             = MennekesChargingProcess.RequiredNumber(Element, "SecondIndex")
               };

        #endregion

    }

}
