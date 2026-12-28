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

using Newtonsoft.Json.Linq;

#endregion

namespace cloud.charging.open.chargy
{

    /// <summary>
    /// One measured quantity of an energy meter over the course of a charging
    /// session, e.g. the total imported energy, together with all of its signed
    /// readings.
    /// </summary>
    public class Measurement
    {

        #region Data

        private readonly List<MeasurementValue> values = [];

        /// <summary>
        /// The properties every measurement has, whatever its data format.
        /// </summary>
        private static readonly HashSet<String> commonProperties = [
            "@context", "energyMeterId", "name", "obis", "phenomena", "unit", "unitEncoded",
            "currentType", "valueType", "scale", "alreadyScaled", "verifyChain", "signatureInfos",
            "values", "verificationResult"
        ];

        #endregion

        #region Properties

        /// <summary>
        /// The identification of the energy meter.
        /// </summary>
        public String                           EnergyMeterId         { get; }

        /// <summary>
        /// The name of the measured quantity, e.g. "ENERGY_TOTAL".
        /// </summary>
        public String?                          Name                  { get; }

        /// <summary>
        /// The OBIS number of the measured quantity, e.g. "1-0:1.8.0*255".
        /// </summary>
        public String?                          OBIS                  { get; }

        /// <summary>
        /// The individual quantities, for the meters that sign several at once.
        /// </summary>
        public IReadOnlyList<Phenomenon>        Phenomena             { get; }

        /// <summary>
        /// The power of ten the measured values are scaled by.
        /// </summary>
        public Int32                            Scale                 { get; }

        /// <summary>
        /// An optional JSON-LD context.
        /// </summary>
        public IReadOnlyList<String>            Context               { get; }

        /// <summary>
        /// An optional unit, e.g. "kWh".
        /// </summary>
        public String?                          Unit                  { get; }

        /// <summary>
        /// An optional numeric unit code, as used by the SML based formats.
        /// </summary>
        public UInt16?                          UnitEncoded           { get; }

        /// <summary>
        /// Whether the energy was measured on alternating or direct current.
        /// </summary>
        public String?                          CurrentType           { get; }

        /// <summary>
        /// An optional value type.
        /// </summary>
        public String?                          ValueType             { get; }

        /// <summary>
        /// Whether the readings form a hash chain that has to be verified as a whole.
        /// </summary>
        public Boolean?                         VerifyChain           { get; }

        /// <summary>
        /// Whether the values are already expressed in <see cref="Unit"/>, rather
        /// than as raw register ticks that still have to be multiplied by ten to
        /// the power of <see cref="Scale"/>.
        ///
        /// Some formats (EDL40, PCDF) convert their readings while parsing and
        /// keep the scale only to document what the meter itself wrote. Applying
        /// that scale a second time makes 22 kWh look like 22 Wh, and turns every
        /// plausibility rule on the session into a rule about a different number.
        /// </summary>
        public Boolean?                         AlreadyScaled         { get; }

        /// <summary>
        /// Optional information about how the readings are signed.
        /// </summary>
        public SignatureInfos?                  SignatureInfos        { get; }

        /// <summary>
        /// The signed readings.
        /// </summary>
        public IReadOnlyList<MeasurementValue>  Values
            => values;

        /// <summary>
        /// The charging session this measurement belongs to. Set while a charge
        /// transparency record is being assembled.
        /// </summary>
        public ChargingSession?                 ChargingSession       { get; internal set; }

        /// <summary>
        /// The result of verifying this measurement.
        /// </summary>
        public CryptoResult?                    VerificationResult    { get; set; }

        /// <summary>
        /// What a measurement read from JSON states besides the properties every
        /// measurement has: the fields of its data format, e.g. the signing adapter
        /// of an Alfen measurement. They are part of what was signed, so a record
        /// that an application wrote out is verified again from them. Null for a
        /// measurement a format parser produced, which keeps the same in typed form.
        /// </summary>
        public JObject?                         FormatProperties      { get; private set; }

        /// <summary>
        /// The JSON this measurement was read from, exactly as it was written.
        /// </summary>
        internal JObject?                       SourceJSON            { get; private set; }

        /// <summary>
        /// Whether the JSON this measurement was read from lists readings that are
        /// none. They are not among the <see cref="Values"/>, and therefore were
        /// not verified.
        /// </summary>
        internal Boolean                        HasUnreadableValues   { get; private set; }

        /// <summary>
        /// This measurement as a record shows it, for the comparison with the signed
        /// data: exactly as it was written, or as it would be written.
        /// </summary>
        internal JObject                        Shown
            => SourceJSON ?? ToJSON(WithValues: false);

        #endregion


        #region Constructor(s)

        /// <summary>
        /// Create a new measurement.
        /// </summary>
        /// <remarks>
        /// The readings given here go in through <see cref="AddValue"/> rather
        /// than straight into the list, which is the whole point of this
        /// constructor existing at all.
        ///
        /// They used to be copied in, and a reading copied in did not know
        /// which measurement it belonged to. Every format that builds its
        /// measurements this way - and most of them do - therefore produced
        /// readings that ACrypt could not verify: AlfenCrypt01 answers "Not an
        /// Alfen measurement!" for one of them, whoever wrote the record. It
        /// was invisible because the record processor sets the same links again
        /// in a pass of its own, so anything going through the whole pipeline
        /// worked and anything calling a format directly did not.
        ///
        /// Two ways of building the same object that produced different objects.
        /// </remarks>
        /// <param name="EnergyMeterId">The identification of the energy meter.</param>
        /// <param name="Name">
        /// The name of the measured quantity, e.g. "ENERGY_TOTAL".
        ///
        /// Absent for the meters that report several quantities under one signature —
        /// a BSM snapshot signs an energy reading, a total and a power at once, and
        /// naming the group after any one of them would misdescribe the other two.
        /// Those name themselves per <see cref="Phenomenon"/> instead.
        /// </param>
        /// <param name="OBIS">The OBIS number of the measured quantity, e.g. "1-0:1.8.0*255"; absent for the same reason as the name.</param>
        /// <param name="Scale">The power of ten the measured values are scaled by.</param>
        /// <param name="Values">The signed readings.</param>
        /// <param name="Context">An optional JSON-LD context.</param>
        /// <param name="Unit">An optional unit, e.g. "kWh".</param>
        /// <param name="UnitEncoded">An optional numeric unit code, as used by the SML based formats.</param>
        /// <param name="CurrentType">
        /// Whether the energy was measured on alternating or direct current, "AC" or
        /// "DC". It is not a detail of presentation: the two are measured by different
        /// hardware, and a meter that says which it was is saying which of its own
        /// calibrations the reading rests on.
        /// </param>
        /// <param name="ValueType">An optional value type.</param>
        /// <param name="VerifyChain">Whether the readings form a hash chain that has to be verified as a whole.</param>
        /// <param name="SignatureInfos">Optional information about how the readings are signed.</param>
        /// <param name="Phenomena">The individual quantities, for the meters that sign several at once.</param>
        /// <param name="AlreadyScaled">Whether the values are already expressed in the unit, with the scale applied.</param>
        public Measurement(String                          EnergyMeterId,
                           String?                         Name,
                           String?                         OBIS,
                           Int32                           Scale,
                           IEnumerable<MeasurementValue>?  Values          = null,
                           IEnumerable<String>?            Context         = null,
                           String?                         Unit            = null,
                           UInt16?                         UnitEncoded     = null,
                           String?                         CurrentType     = null,
                           String?                         ValueType       = null,
                           Boolean?                        VerifyChain     = null,
                           SignatureInfos?                 SignatureInfos  = null,
                           IEnumerable<Phenomenon>?        Phenomena       = null,
                           Boolean?                        AlreadyScaled   = null)
        {

            this.EnergyMeterId   = EnergyMeterId;
            this.Name            = Name;
            this.OBIS            = OBIS;
            this.Phenomena       = Phenomena?.ToArray() ?? [];
            this.Scale           = Scale;
            this.Context         = Context?.ToArray() ?? [];
            this.Unit            = Unit;
            this.UnitEncoded     = UnitEncoded;
            this.CurrentType     = CurrentType;
            this.ValueType       = ValueType;
            this.VerifyChain     = VerifyChain;
            this.SignatureInfos  = SignatureInfos;
            this.AlreadyScaled   = AlreadyScaled;

            foreach (var value in Values ?? [])
                AddValue(value);

        }

        #endregion

        #region AddValue(Value)

        /// <summary>
        /// Add a signed reading to this measurement, linking it to its predecessor
        /// so that the hash chained data formats can verify the chain.
        /// </summary>
        /// <param name="Value">A signed reading.</param>
        public Measurement AddValue(MeasurementValue Value)
        {

            Value.Measurement   = this;
            Value.PreviousValue = values.Count > 0
                                      ? values[^1]
                                      : null;

            values.Add(Value);

            return this;

        }

        #endregion


        #region (static) TryParse(JSON, out Measurement)

        /// <summary>
        /// Try to parse the given JSON as a measurement.
        /// </summary>
        /// <param name="JSON">A JSON representation of a measurement.</param>
        /// <param name="Measurement">The parsed measurement.</param>
        public static Boolean TryParse(JObject JSON, out Measurement? Measurement)
        {

            Measurement = null;

            // A measurement that names no meter is still shown, so it must not be
            // skipped here: whether it needs one is a question of its data format.
            var energyMeterId = LenientJSON.Text(JSON["energyMeterId"]) ?? "";
            var name          = LenientJSON.Text(JSON["name"]);
            var obis          = LenientJSON.Text(JSON["obis"]);

            SignatureInfos? signatureInfos = null;

            if (JSON["signatureInfos"] is JObject signatureInfosJSON)
                chargy.SignatureInfos.TryParse(signatureInfosJSON, out signatureInfos);

            var measurement = new Measurement(
                                  energyMeterId,
                                  name,
                                  obis,
                                  LenientJSON.ToInt32 (JSON["scale"]) ?? 0,
                                  null,
                                  PublicKey.ParseContext(JSON["@context"]),
                                  LenientJSON.Text    (JSON["unit"]),
                                  LenientJSON.ToUInt16(JSON["unitEncoded"]),
                                  LenientJSON.Text    (JSON["currentType"]),
                                  LenientJSON.Text    (JSON["valueType"]),
                                  JSON["verifyChain"]?. Value<Boolean>(),
                                  signatureInfos,
                                  JSON["phenomena"] is JArray phenomenaArray
                                      ? phenomenaArray.OfType<JObject>().
                                                       Select(Phenomenon.Parse)
                                      : null,
                                  JSON["alreadyScaled"]?.Type == JTokenType.Boolean
                                      ? JSON["alreadyScaled"]!.Value<Boolean>()
                                      : null
                              );

            if (JSON["values"] is JArray valueArray)
            {

                foreach (var valueJSON in valueArray.OfType<JObject>())
                    if (MeasurementValue.TryParse(valueJSON, out var value))
                        measurement.AddValue(value!);

                measurement.HasUnreadableValues = measurement.Values.Count != valueArray.Count;

            }

            var formatProperties = new JObject(
                                       JSON.Properties().
                                            Where (property => !commonProperties.Contains(property.Name)).
                                            Select(property => new JProperty(property.Name, property.Value.DeepClone()))
                                   );

            if (formatProperties.HasValues)
                measurement.FormatProperties = formatProperties;

            measurement.SourceJSON = JSON;

            Measurement = measurement;

            return true;

        }

        #endregion

        #region ToJSON()

        /// <summary>
        /// Return a JSON representation of this measurement.
        /// </summary>
        public JObject ToJSON()

            => ToJSON(WithValues: true);

        /// <summary>
        /// Return a JSON representation of this measurement, with or without its readings.
        /// </summary>
        /// <param name="WithValues">Whether to include the readings.</param>
        private JObject ToJSON(Boolean WithValues)
        {

            var json = new JObject();

            if (Context.Count == 1)
                json.Add(new JProperty("@context",        Context[0]));

            else if (Context.Count > 1)
                json.Add(new JProperty("@context",        new JArray(Context)));

            if (EnergyMeterId.Length > 0)
                json.Add(new JProperty("energyMeterId",   EnergyMeterId));

            if (Name           is not null)
                json.Add(new JProperty("name",            Name));

            if (OBIS           is not null)
                json.Add(new JProperty("obis",            OBIS));

            if (Phenomena.Count > 0)
                json.Add(new JProperty("phenomena",       new JArray(Phenomena.Select(phenomenon => phenomenon.ToJSON()))));

            if (Unit           is not null)
                json.Add(new JProperty("unit",            Unit));

            if (UnitEncoded.HasValue)
                json.Add(new JProperty("unitEncoded",     UnitEncoded.Value));

            if (CurrentType    is not null)
                json.Add(new JProperty("currentType",     CurrentType));

            if (ValueType      is not null)
                json.Add(new JProperty("valueType",       ValueType));

            json.Add(new JProperty("scale",               Scale));

            if (AlreadyScaled.HasValue)
                json.Add(new JProperty("alreadyScaled",   AlreadyScaled.Value));

            if (VerifyChain.HasValue)
                json.Add(new JProperty("verifyChain",     VerifyChain.Value));

            if (SignatureInfos is not null)
                json.Add(new JProperty("signatureInfos",  SignatureInfos.ToJSON()));

            AddFormatProperties(json);

            if (WithValues)
                json.Add(new JProperty("values",          new JArray(values.Select(value => value.ToJSON()))));

            if (VerificationResult is not null)
                json.Add(new JProperty("verificationResult", VerificationResult.ToJSON()));

            return json;

        }

        #endregion

        #region (protected) AddFormatProperties(JSON)

        /// <summary>
        /// Add what this measurement says in the terms of its data format to its
        /// JSON representation, so that a record written out can be verified again
        /// when it is read back in. A measurement read from JSON writes back what it
        /// was read with.
        /// </summary>
        /// <param name="JSON">The JSON representation of this measurement.</param>
        protected virtual void AddFormatProperties(JObject JSON)
        {

            if (FormatProperties is null)
                return;

            foreach (var property in FormatProperties.Properties())
                if (!JSON.ContainsKey(property.Name))
                    JSON.Add(new JProperty(property.Name, property.Value.DeepClone()));

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this measurement.
        /// </summary>
        public override String ToString()

            => $"{Name} ({OBIS}): {values.Count} value(s)";

        #endregion


    }

}
