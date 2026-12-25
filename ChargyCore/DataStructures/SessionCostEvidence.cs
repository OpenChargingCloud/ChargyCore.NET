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

#endregion

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// Where a billing field of a charging session came from, and what vouches
    /// for it: nothing. No tariff, period or monetary amount is independently
    /// verified; this only says so, instead of leaving an EV driver to assume
    /// that a valid meter signature also covers the price next to it.
    /// </summary>
    /// <param name="Field">The field: "chargingTariffs", "chargingPeriods" or "totalCosts".</param>
    /// <param name="Source">"alfen-container" for the unsigned wrapper around Alfen readings, otherwise "session".</param>
    /// <param name="MeterSignature">"not-covered" when the meter signature is known not to cover the field, otherwise "not-evaluated".</param>
    /// <param name="Verification">Always "not-evaluated".</param>
    public sealed record SessionCostEvidence(String  Field,
                                             String  Source,
                                             String  MeterSignature,
                                             String  Verification = "not-evaluated");


    /// <summary>
    /// The provenance of billing data. It is owned by the verifier: no property
    /// of an imported document can claim it.
    /// </summary>
    internal sealed class SessionCosts
    {

        internal static readonly IReadOnlyList<String> Fields = [ "chargingTariffs", "chargingPeriods", "totalCosts" ];

        // What the wrapper said, and the parsed objects it was turned into.
        private readonly Dictionary<String, (JToken JSON, Object[] Parsed)> container = new (StringComparer.Ordinal);

        internal static JToken? Defined(JToken? JSON)

            => JSON is null or { Type: JTokenType.Null or JTokenType.Undefined }
                   ? null
                   : JSON;

        private static Object[] Parsed(ChargingSession Session, String Field)

            => Field switch {
                   "chargingTariffs"  => [ .. Session.ChargingTariffs ],
                   "chargingPeriods"  => [ .. Session.ChargingPeriods ],
                   _                  => Session.TotalCosts is null ? [] : [ Session.TotalCosts ]
               };

        internal void Remember(ChargingSession Session, String Field, JToken JSON)

            => container[Field] = (JSON.DeepClone(), Parsed(Session, Field));

        /// <summary>
        /// The field as the container wrote it, unless it was replaced since.
        /// </summary>
        internal JToken? FromContainer(ChargingSession Session, String Field)

            => container.TryGetValue(Field, out var entry) &&
               entry.Parsed.SequenceEqual(Parsed(Session, Field), ReferenceEqualityComparer.Instance)
                   ? entry.JSON
                   : null;

        /// <summary>
        /// The prices of a tariff that was derived rather than read, e.g. from an
        /// OCMF tariff text, as decimal text. ChargyCore.TS serializes them this
        /// way, and a v7 report states the hash of this very JSON.
        /// </summary>
        private static JArray WithTextualPrices(JArray Tariffs)
        {

            foreach (var component in Tariffs.SelectTokens("$[*].elements[*].price_components[*]").OfType<JObject>())
                if (component["price"] is JValue { Value: Decimal price })
                    component["price"] = price.ToString(
                                             // decimal.js leaves the plain notation at the same two magnitudes.
                                             price != 0 && Math.Abs(price) <  0.000001m         ? "0.############################e-0" :
                                             Math.Abs(price) >= 1000000000000000000000m         ? "0.############################e+0" :
                                                                                                  "0.############################",
                                             CultureInfo.InvariantCulture
                                         );

            return Tariffs;

        }

        /// <summary>
        /// The field as the session itself carries it.
        /// </summary>
        internal static JToken? FromSession(ChargingSession Session, String Field)
        {

            if (Defined(Session.SourceJSON?[Field]) is JToken source)
                return source;

            var parsed = Parsed(Session, Field);

            return parsed.Length == 0
                       ? null
                       : Field switch {
                             "chargingTariffs"  => WithTextualPrices(new JArray(Session.ChargingTariffs.Select(tariff => tariff.ToJSON()))),
                             "chargingPeriods"  => new JArray(Session.ChargingPeriods.Select(period => period.ToJSON())),
                             _                  => Session.TotalCosts!.ToJSON()
                         };

        }

    }

}
