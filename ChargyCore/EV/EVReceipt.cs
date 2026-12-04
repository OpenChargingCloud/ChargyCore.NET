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

namespace cloud.charging.open.chargy.EV
{

    /// <summary>
    /// Extension methods for CTR-EV receipt types.
    /// </summary>
    public static class EVReceiptExtensions
    {

        /// <summary>
        /// The text upstream uses within a signature context, e.g. "clockComparison".
        /// </summary>
        /// <param name="Receipt">A receipt type.</param>
        public static String AsText(this EVReceipt Receipt)

            => Receipt switch {
                   EVReceipt.Measurement       => "measurement",
                   EVReceipt.ClockComparison   => "clockComparison",
                   EVReceipt.Confirmation      => "confirmation",
                   EVReceipt.ScheduledReading  => "scheduledReading",
                   _                           => "controlPilot"
               };

        /// <summary>
        /// The key usage a key needs to sign this receipt, e.g. "signEVMeasurements".
        /// </summary>
        /// <param name="Receipt">A receipt type.</param>
        public static String KeyUsage(this EVReceipt Receipt)

            => Receipt switch {
                   EVReceipt.Measurement       => "signEVMeasurements",
                   EVReceipt.ClockComparison   => "signClockComparisons",
                   EVReceipt.Confirmation      => "signEVConfirmations",
                   EVReceipt.ScheduledReading  => "scheduleReadings",
                   _                           => "signCPEvents"
               };

        /// <summary>
        /// The properties a signature over this receipt has to cover.
        /// </summary>
        /// <param name="Receipt">A receipt type.</param>
        public static IReadOnlyList<String> RequiredProperties(this EVReceipt Receipt)

            => Receipt switch {
                   EVReceipt.Measurement       => [ "timestamp", "value" ],
                   EVReceipt.ClockComparison   => [ "timestamp", "offset", "phase" ],
                   EVReceipt.Confirmation      => [ "@id", "timestamp", "decision", "stationReadingRef" ],
                   EVReceipt.ScheduledReading  => [ "@id", "issuedAt", "issuerRole", "targetRole", "reason", "targetTimestamp", "clockReference", "maxTimeDeviation" ],
                   _                           => [ "timestamp", "code", "data" ]
               };

    }

    /// <summary>
    /// The kinds of signed CTR-EV receipts.
    /// </summary>
    public enum EVReceipt
    {

        /// <summary>
        /// An EV measurement value.
        /// </summary>
        Measurement,

        /// <summary>
        /// A clock comparison sample.
        /// </summary>
        ClockComparison,

        /// <summary>
        /// An EV confirmation.
        /// </summary>
        Confirmation,

        /// <summary>
        /// A scheduled reading request.
        /// </summary>
        ScheduledReading,

        /// <summary>
        /// A Control Pilot state change event.
        /// </summary>
        ControlPilot

    }

}
