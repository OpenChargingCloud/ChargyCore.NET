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

namespace cloud.charging.open.chargy.Formats.EMH
{

    /// <summary>
    /// What verifying an EMH meter reading concluded, field by field.
    ///
    /// Each property holds the hexadecimal form of one field as it went into the
    /// signed block, so that a user interface can show an EV driver which bytes
    /// were signed — not merely that the signature did or did not hold.
    /// </summary>
    /// <param name="Status">What the verification concluded.</param>
    public class EMHCryptoResult(VerificationResult Status) : CryptoResult(Status)
    {

        #region Properties

        /// <summary>
        /// The truncated SHA-256 hash of the signed block.
        /// </summary>
        public String?        SHA256Value                    { get; set; }

        /// <summary>
        /// The energy meter that carried the public key.
        /// </summary>
        public EnergyMeter?   EnergyMeter                    { get; set; }

        /// <summary>
        /// The identification of the energy meter, as signed.
        /// </summary>
        public String?        EnergyMeterId                  { get; set; }

        /// <summary>
        /// The timestamp of the reading, as signed.
        /// </summary>
        public String?        Timestamp                      { get; set; }

        /// <summary>
        /// The status word of the meter, as signed.
        /// </summary>
        public String?        InfoStatus                     { get; set; }

        /// <summary>
        /// The seconds index, as signed.
        /// </summary>
        public String?        SecondsIndex                   { get; set; }

        /// <summary>
        /// The pagination counter, as signed.
        /// </summary>
        public String?        PaginationId                   { get; set; }

        /// <summary>
        /// The OBIS code, as signed.
        /// </summary>
        public String?        OBIS                           { get; set; }

        /// <summary>
        /// The unit of the reading, as signed.
        /// </summary>
        public String?        UnitEncoded                    { get; set; }

        /// <summary>
        /// The scale of the reading, as signed.
        /// </summary>
        public String?        Scale                          { get; set; }

        /// <summary>
        /// The reading itself, as signed.
        /// </summary>
        public String?        Value                          { get; set; }

        /// <summary>
        /// The log book index, as signed.
        /// </summary>
        public String?        LogBookIndex                   { get; set; }

        /// <summary>
        /// The token the driver authorized with, as signed.
        /// </summary>
        public String?        AuthorizationStart             { get; set; }

        /// <summary>
        /// When the driver authorized, as signed.
        /// </summary>
        public String?        AuthorizationStartTimestamp    { get; set; }

        /// <summary>
        /// The public key of the meter.
        /// </summary>
        public String?        PublicKey                      { get; set; }

        /// <summary>
        /// The format of the public key.
        /// </summary>
        public String?        PublicKeyFormat                { get; set; }

        /// <summary>
        /// The signature that was checked.
        /// </summary>
        public SignatureRS?   Signature                      { get; set; }

        #endregion

    }

}
