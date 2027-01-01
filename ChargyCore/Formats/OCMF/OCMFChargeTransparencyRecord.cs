/*
 * Copyright (c) 2018-2027 GraphDefined GmbH <achim.friedland@graphdefined.com>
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

using org.GraphDefined.Vanaheimr.Illias;

#endregion

namespace cloud.charging.open.chargy.Formats.OCMF
{

    /// <summary>
    /// A charge transparency record that came out of OCMF documents, keeping what
    /// OCMF said beyond what every format says.
    /// </summary>
    /// <param name="Id">The identification of the charge transparency record.</param>
    /// <param name="OCMF">What the OCMF payload stated.</param>
    /// <param name="Context">An optional JSON-LD context.</param>
    /// <param name="Begin">An optional start of the covered time span.</param>
    /// <param name="End">An optional end of the covered time span.</param>
    /// <param name="Certainty">How sure we are that this record was parsed by the right parser.</param>
    /// <param name="Status">An optional overall verification status.</param>
    /// <param name="Description">An optional description.</param>
    public class OCMFChargeTransparencyRecord(String                      Id,
                                              OCMFInfo                    OCMF,
                                              IEnumerable<String>?        Context      = null,
                                              String?                     Begin        = null,
                                              String?                     End          = null,
                                              Double                      Certainty    = 0,
                                              SessionVerificationResult?  Status       = null,
                                              I18NString?                 Description  = null)

        : ChargeTransparencyRecord(Id,
                                   Context,
                                   Begin,
                                   End,
                                   Description,
                                   Certainty:  Certainty,
                                   Status:     Status)

    {

        #region Properties

        /// <summary>
        /// What the OCMF payload stated.
        /// </summary>
        public OCMFInfo OCMF { get; } = OCMF;

        #endregion

    }

}
