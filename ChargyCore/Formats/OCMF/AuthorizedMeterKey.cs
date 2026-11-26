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

namespace cloud.charging.open.chargy.Formats.OCMF
{

    /// <summary>
    /// The measurement key of a meter, as an authorized caller hands it over.
    /// </summary>
    /// <param name="Id">The key's identifier.</param>
    /// <param name="IdScheme">How the identifier was made, e.g. "sha256-spki".</param>
    /// <param name="CanonicalId">The identifier the caller compares keys by.</param>
    /// <param name="Value">The key.</param>
    /// <param name="Encodings">How the key is encoded, innermost first, e.g. SubjectPublicKeyInfo, DER, base64.</param>
    /// <param name="Algorithm">The key type, e.g. "ECDSA-secp256r1".</param>
    public sealed record AuthorizedMeterKey(String                 Id,
                                            String                 IdScheme,
                                            String                 CanonicalId,
                                            String                 Value,
                                            IReadOnlyList<String>  Encodings,
                                            String                 Algorithm);

}
