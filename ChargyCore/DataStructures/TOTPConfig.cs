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

using System.Globalization;

using Newtonsoft.Json.Linq;

using org.GraphDefined.Vanaheimr.Illias;

#endregion

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// A time-based one-time password configuration, used to authenticate against
    /// a live link without a long-lived secret travelling in the QR code.
    ///
    /// The shape is the one the TOTP library takes. Only the secret is required;
    /// everything else falls back to what both sides default to. Upstream 0.15.0
    /// renamed "initialSharedSecret" to "sharedSecret" without a fallback, so a
    /// configuration still spelling it the old way is not one.
    /// </summary>
    /// <param name="SharedSecret">The shared secret.</param>
    /// <param name="TimeStep">The optional length of one time step in seconds.</param>
    /// <param name="ValidityTime">The optional time one password stays valid, in seconds.</param>
    /// <param name="TOTPLength">The optional length of a password.</param>
    /// <param name="Alphabet">The optional alphabet a password is made of.</param>
    /// <param name="Timestamp">An optional timestamp the configuration states.</param>
    /// <param name="HashAlgorithm">The optional HMAC hash algorithm, e.g. "SHA-256".</param>
    public class TOTPConfig(String   SharedSecret,
                            Double?  TimeStep       = null,
                            Double?  ValidityTime   = null,
                            Int32?   TOTPLength     = null,
                            String?  Alphabet       = null,
                            String?  Timestamp      = null,
                            String?  HashAlgorithm  = null)
    {

        #region Properties

        /// <summary>
        /// The shared secret.
        /// </summary>
        public String   SharedSecret     { get; } = SharedSecret;

        /// <summary>
        /// The optional length of one time step in seconds.
        /// </summary>
        public Double?  TimeStep         { get; } = TimeStep;

        /// <summary>
        /// The optional time one password stays valid, in seconds.
        /// </summary>
        public Double?  ValidityTime     { get; } = ValidityTime;

        /// <summary>
        /// The optional length of a password.
        /// </summary>
        public Int32?   TOTPLength       { get; } = TOTPLength;

        /// <summary>
        /// The optional alphabet a password is made of.
        /// </summary>
        public String?  Alphabet         { get; } = Alphabet;

        /// <summary>
        /// An optional timestamp the configuration states.
        /// </summary>
        public String?  Timestamp        { get; } = Timestamp;

        /// <summary>
        /// The optional HMAC hash algorithm, e.g. "SHA-256".
        /// </summary>
        public String?  HashAlgorithm    { get; } = HashAlgorithm;

        #endregion


        #region (static) TryParse(JSON, out TOTPConfig)

        /// <summary>
        /// Try to parse the given JSON as a TOTP configuration.
        /// </summary>
        /// <param name="JSON">A JSON representation of a TOTP configuration.</param>
        /// <param name="TOTPConfig">The parsed TOTP configuration.</param>
        public static Boolean TryParse(JObject JSON, out TOTPConfig? TOTPConfig)
        {

            TOTPConfig = null;

            static Boolean IsOptional(JToken? JSON, params JTokenType[] Types)
                => JSON is null || Types.Contains(JSON.Type);

            if (JSON["sharedSecret"]?.Type != JTokenType.String                           ||
                !IsOptional(JSON["timeStep"],      JTokenType.Integer, JTokenType.Float) ||
                !IsOptional(JSON["validityTime"],  JTokenType.Integer, JTokenType.Float) ||
                !IsOptional(JSON["totpLength"],    JTokenType.Integer, JTokenType.Float) ||
                !IsOptional(JSON["alphabet"],      JTokenType.String)                    ||
                !IsOptional(JSON["timestamp"],     JTokenType.String)                    ||
                !IsOptional(JSON["hashAlgorithm"], JTokenType.String))
            {
                return false;
            }

            TOTPConfig = new TOTPConfig(
                             JSON["sharedSecret"]!.Value<String>()!,
                             JSON["timeStep"]?.     Value<Double>(),
                             JSON["validityTime"]?. Value<Double>(),
                             JSON["totpLength"] is JValue totpLength ? (Int32) Math.Round(totpLength.Value<Double>()) : null,
                             JSON["alphabet"]?.     Value<String>(),
                             JSON["timestamp"]?.    Value<String>(),
                             JSON["hashAlgorithm"]?.Value<String>()
                         );

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this TOTP configuration.
        /// </summary>
        public JObject ToJSON()
        {

            var json = new JObject(
                           new JProperty("sharedSecret",  SharedSecret)
                       );

            if (TimeStep.     HasValue)
                json.Add(new JProperty("timeStep",       TimeStep.    Value));

            if (ValidityTime. HasValue)
                json.Add(new JProperty("validityTime",   ValidityTime.Value));

            if (TOTPLength.   HasValue)
                json.Add(new JProperty("totpLength",     TOTPLength.  Value));

            if (Alphabet      is not null)
                json.Add(new JProperty("alphabet",       Alphabet));

            if (Timestamp     is not null)
                json.Add(new JProperty("timestamp",      Timestamp));

            if (HashAlgorithm is not null)
                json.Add(new JProperty("hashAlgorithm",  HashAlgorithm));

            return json;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this TOTP configuration.
        /// </summary>
        public override String ToString()

            => (ValidityTime ?? TimeStep) is Double seconds
                   ? $"TOTP every {seconds.ToString(CultureInfo.InvariantCulture)}s"
                   :  "TOTP";

        #endregion


    }

}
