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

namespace cloud.charging.open.chargy.Formats.BSM
{

    /// <summary>
    /// One signed snapshot of a BAUER Electronic BSM-WS36A energy meter.
    ///
    /// The meter does not sign a single reading. It signs a snapshot of its whole
    /// state — three measured quantities, four counters, three free-text fields
    /// and an event word — as one block, in a fixed order. So every one of these
    /// fields has to be carried through the charge transparency record intact:
    /// none of them can be recomputed, and leaving one out means the block cannot
    /// be reassembled and the signature cannot be checked.
    /// </summary>
    /// <param name="Timestamp">When the snapshot was taken, as an ISO 8601 string.</param>
    /// <param name="Value">The energy delivered since the charging session began.</param>
    /// <param name="Type">Which kind of snapshot this is — start, current, end, turn on, turn off.</param>
    /// <param name="Signatures">The signature over the snapshot.</param>
    /// <param name="ValueDisplayPrefix">An optional display scaling.</param>
    /// <param name="ValueDisplayPrecision">An optional number of decimal places to display.</param>
    public class BSMMeasurementValue(String                   Timestamp,
                                     Decimal                  Value,
                                     Int64                    Type,
                                     IEnumerable<Signature>?  Signatures             = null,
                                     DisplayPrefix?           ValueDisplayPrefix     = null,
                                     UInt16?                  ValueDisplayPrecision  = null)

        : MeasurementValue(Timestamp,
                           Value,
                           Signatures,
                           ValueDisplayPrefix,
                           ValueDisplayPrecision)

    {

        #region Properties — the snapshot, field by field

        /// <summary>
        /// Which kind of snapshot this is.
        /// </summary>
        public Int64    Type              { get; }      = Type;

        /// <summary>
        /// Real energy imported since the last turn-on sequence.
        /// </summary>
        public Int64    RCR               { get; init; }

        /// <summary>
        /// The scale of <see cref="RCR"/>, as a power of ten.
        /// </summary>
        public Int32    RCRScale          { get; init; }

        /// <summary>
        /// The unit of <see cref="RCR"/>.
        /// </summary>
        public String   RCRUnit           { get; init; } = "";

        /// <summary>
        /// Total real energy imported over the meter's lifetime.
        /// </summary>
        public Int64    TotWhImp          { get; init; }

        /// <summary>
        /// The scale of <see cref="TotWhImp"/>, as a power of ten.
        /// </summary>
        public Int32    TotWhImpScale     { get; init; }

        /// <summary>
        /// The unit of <see cref="TotWhImp"/>.
        /// </summary>
        public String   TotWhImpUnit      { get; init; } = "";

        /// <summary>
        /// Total real power at the moment of the snapshot.
        /// </summary>
        public Int64    W                 { get; init; }

        /// <summary>
        /// The scale of <see cref="W"/>, as a power of ten.
        /// </summary>
        public Int32    WScale            { get; init; }

        /// <summary>
        /// The unit of <see cref="W"/>.
        /// </summary>
        public String   WUnit             { get; init; } = "";

        /// <summary>
        /// Meter address 1, which is the meter's own identification.
        /// </summary>
        public String   MA1               { get; init; } = "";

        /// <summary>
        /// A counter incremented with every snapshot.
        /// </summary>
        public Int64    RCnt              { get; init; }

        /// <summary>
        /// How many seconds the meter has been in operation.
        /// </summary>
        public Int64    OS                { get; init; }

        /// <summary>
        /// The meter's local time, in seconds since the UNIX epoch.
        /// </summary>
        public Int64    Epoch             { get; init; }

        /// <summary>
        /// The offset of that local time to UTC, in minutes.
        /// </summary>
        public Int64    TZO               { get; init; }

        /// <summary>
        /// How often the time has been set.
        /// </summary>
        public Int64    EpochSetCnt       { get; init; }

        /// <summary>
        /// The operation seconds at which the time was last set.
        /// </summary>
        public Int64    EpochSetOS        { get; init; }

        /// <summary>
        /// The state of the digital inputs.
        /// </summary>
        public Int64    DI                { get; init; }

        /// <summary>
        /// The state of the digital outputs.
        /// </summary>
        public Int64    DO                { get; init; }

        /// <summary>
        /// User metadata 1, which the charging station fills with the contract identification.
        /// </summary>
        public String   Meta1             { get; init; } = "";

        /// <summary>
        /// User metadata 2, which the charging station fills with the EVSE identification.
        /// </summary>
        public String   Meta2             { get; init; } = "";

        /// <summary>
        /// User metadata 3, which the charging station fills with its own software version.
        /// </summary>
        public String   Meta3             { get; init; } = "";

        /// <summary>
        /// The meter's event flags.
        /// </summary>
        public Int64    Evt               { get; init; }

        #endregion

        #region TypeName

        /// <summary>
        /// What kind of snapshot this is, in words.
        /// </summary>
        public String TypeName

            => BSMFormat.SnapshotTypeName(Type);

        #endregion

        #region Events

        /// <summary>
        /// What the meter's event flags report, in words.
        /// </summary>
        public IEnumerable<String> Events

            => BSMFormat.ParseEvents(Evt);

        #endregion


        #region (protected, override) AddFormatProperties(JSON)

        /// <summary>
        /// The snapshot fields of this reading, under the names ChargyCore.TS gives
        /// them, so that a record written out can be verified again: the signature
        /// covers exactly these fields.
        /// </summary>
        /// <param name="JSON">The JSON representation of this reading.</param>
        protected override void AddFormatProperties(JObject JSON)
        {

            JSON.Add(new JProperty("Typ",            Type));
            JSON.Add(new JProperty("RCR",            RCR));
            JSON.Add(new JProperty("RCR_SF",         RCRScale));
            JSON.Add(new JProperty("RCR_Unit",       RCRUnit));
            JSON.Add(new JProperty("TotWhImp",       TotWhImp));
            JSON.Add(new JProperty("TotWhImp_SF",    TotWhImpScale));
            JSON.Add(new JProperty("TotWhImp_Unit",  TotWhImpUnit));
            JSON.Add(new JProperty("W",              W));
            JSON.Add(new JProperty("W_SF",           WScale));
            JSON.Add(new JProperty("W_Unit",         WUnit));
            JSON.Add(new JProperty("MA1",            MA1));
            JSON.Add(new JProperty("RCnt",           RCnt));
            JSON.Add(new JProperty("OS",             OS));
            JSON.Add(new JProperty("Epoch",          Epoch));
            JSON.Add(new JProperty("TZO",            TZO));
            JSON.Add(new JProperty("EpochSetCnt",    EpochSetCnt));
            JSON.Add(new JProperty("EpochSetOS",     EpochSetOS));
            JSON.Add(new JProperty("DI",             DI));
            JSON.Add(new JProperty("DO",             DO));
            JSON.Add(new JProperty("Meta1",          Meta1));
            JSON.Add(new JProperty("Meta2",          Meta2));
            JSON.Add(new JProperty("Meta3",          Meta3));
            JSON.Add(new JProperty("Evt",            Evt));

            base.AddFormatProperties(JSON);

        }

        #endregion

        #region (static) TryParse(MeasurementValue, out Snapshot)

        /// <summary>
        /// The BSM snapshot a reading of a charge transparency record read as JSON
        /// states, so that its signature can be checked again. Only the snapshot
        /// fields are taken; a verdict the record states never is.
        /// </summary>
        /// <param name="MeasurementValue">A reading read from JSON.</param>
        /// <param name="Snapshot">The snapshot it states.</param>
        public static Boolean TryParse(MeasurementValue MeasurementValue, out BSMMeasurementValue? Snapshot)
        {

            Snapshot = null;

            var json = MeasurementValue.FormatProperties;

            if (json is null || json["Typ"] is null || json["RCR"] is null)
                return false;

            try
            {

                Snapshot = new BSMMeasurementValue(
                               MeasurementValue.Timestamp,
                               MeasurementValue.Value,
                               Integer(json, "Typ"),
                               MeasurementValue.Signatures,
                               MeasurementValue.ValueDisplayPrefix,
                               MeasurementValue.ValueDisplayPrecision
                           ) {
                               RCR            =           Integer(json, "RCR"),
                               RCRScale       = (Int32)   Integer(json, "RCR_SF"),
                               RCRUnit        = json["RCR_Unit"]?.     Value<String>() ?? "",
                               TotWhImp       =           Integer(json, "TotWhImp"),
                               TotWhImpScale  = (Int32)   Integer(json, "TotWhImp_SF"),
                               TotWhImpUnit   = json["TotWhImp_Unit"]?.Value<String>() ?? "",
                               W              =           Integer(json, "W"),
                               WScale         = (Int32)   Integer(json, "W_SF"),
                               WUnit          = json["W_Unit"]?.       Value<String>() ?? "",
                               MA1            = json["MA1"]?.          Value<String>() ?? "",
                               RCnt           =           Integer(json, "RCnt"),
                               OS             =           Integer(json, "OS"),
                               Epoch          =           Integer(json, "Epoch"),
                               TZO            =           Integer(json, "TZO"),
                               EpochSetCnt    =           Integer(json, "EpochSetCnt"),
                               EpochSetOS     =           Integer(json, "EpochSetOS"),
                               DI             =           Integer(json, "DI"),
                               DO             =           Integer(json, "DO"),
                               Meta1          = json["Meta1"]?.        Value<String>() ?? "",
                               Meta2          = json["Meta2"]?.        Value<String>() ?? "",
                               Meta3          = json["Meta3"]?.        Value<String>() ?? "",
                               Evt            =           Integer(json, "Evt")
                           };

                Snapshot.Measurement = MeasurementValue.Measurement;

                return true;

            }
            catch (Exception exception) when (exception is FormatException or InvalidCastException or OverflowException or ArgumentException)
            {
                return false;
            }

            static Int64 Integer(JObject JSON, String Name)

                => JSON[Name] is JValue { Type: JTokenType.Integer } value
                       ? value.Value<Int64>()
                       : throw new FormatException($"'{Name}' is not an integer!");

        }

        #endregion

    }

}
