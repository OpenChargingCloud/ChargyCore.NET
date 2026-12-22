using System.Text;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using org.GraphDefined.Vanaheimr.Illias;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;
using cloud.charging.open.chargy.EV;

namespace cloud.charging.open.chargy.Audit;

internal static class AuditEncoding
{
    internal static Byte[] Json(JToken value) => CanonicalJSON.ToUTF8Bytes(value);
    internal static String Digest(Byte[] value) => Convert.ToHexStringLower(SHA256.HashData(value));
    internal static JObject Parse(Byte[] bytes)
    {
        var json = ChargyLib.ParseJSONWithoutDuplicateKeys(new UTF8Encoding(false, true).GetString(bytes));
        if (!Json(json).SequenceEqual(bytes)) throw new InvalidDataException("Non-canonical JSON");
        return json;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<String,JObject> Schemas = new();
    internal static void Validate(String name, JObject value)
    {
        var schema = Schemas.GetOrAdd(name, key => {
            var assembly = typeof(AuditEncoding).Assembly;
            var path = assembly.GetManifestResourceNames().Single(p => p.EndsWith("." + key + ".schema.json", StringComparison.Ordinal));
            using var reader = new StreamReader(assembly.GetManifestResourceStream(path)!);
            return ChargyLib.ParseJSON(reader.ReadToEnd());
        });
        if (!Matches(value, schema)) throw new InvalidDataException("Schema mismatch: " + name);
    }

    // Only the vocabulary of the bundled schemas. No remote references.
    private static Boolean Matches(JToken value, JToken schema)
    {
        if (schema["const"] is { } constant) return JToken.DeepEquals(value, constant);
        if (schema["oneOf"] is JArray alternatives) return alternatives.Count(choice => Matches(value, choice)) == 1;
        if (schema["anyOf"] is JArray choices) return choices.Any(choice => Matches(value, choice));
        if (schema["enum"] is JArray options && !options.Any(v => JToken.DeepEquals(v, value))) return false;
        if (schema["type"] is null) return schema["enum"] is JArray;
        return (String?)schema["type"] switch {
            "object" => value is JObject obj && schema["properties"] is JObject props &&
                ((JArray)schema["required"]!).All(k => obj.Property((String)k!) is not null) &&
                obj.Properties().All(p => props[p.Name] is { } child && Matches(p.Value, child)),
            "array" => value is JArray list && list.All(item => Matches(item, schema["items"]!)),
            "string" => value.Type == JTokenType.String && (schema["pattern"] is null ||
                Regex.IsMatch((String)value!, ((String)schema["pattern"]!).Replace("$", @"\z"), RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))),
            "integer" => value.Type == JTokenType.Integer && Int64.TryParse(value.ToString(), out var n) &&
                n >= ((Int64?)schema["minimum"] ?? Int64.MinValue) && n <= ((Int64?)schema["maximum"] ?? Int64.MaxValue),
            "null" => value.Type == JTokenType.Null,
            "boolean" => value.Type == JTokenType.Boolean,
            _ => false
        };
    }

    internal static Byte[] Mcbor(JObject document) => Encode(document, "").ToByteArray(CBORWriterOptions.Canonical);

    // The report permits normalized joules only. System.Decimal cannot represent
    // every 34-digit uncertainty. Preserve the integer mantissa in both directions.
    internal static JToken Decode(CBORValue value)
    {
        if (value.Kind == CBORValueKind.Map)
        {
            var obj = new JObject();
            foreach (var pair in value.AsMap()) obj.Add(pair.Key.AsText(),Decode(pair.Value));
            return obj;
        }
        if (value.Kind == CBORValueKind.Array) return new JArray(value.AsArray().Select(Decode));
        if (value.HasTag(CBORTag.MetrologicalValue))
        {
            var pair = value.UntaggedValue.AsArray();
            if (pair.Count != 2 || pair[1].AsInt64() != 20) throw new InvalidDataException("Expected joules");
            var magnitude = pair[0];
            var power = 0;
            if (magnitude.HasTag(CBORTag.DecimalFraction))
            {
                var parts = magnitude.UntaggedValue.AsArray();
                if (parts.Count != 2 || parts[0].AsInt64() is < -4096 or >= 0)
                    throw new InvalidDataException("Invalid decimal exponent");
                power = (Int32)parts[0].AsInt64();
                magnitude = parts[1];
            }
            return new JValue(new ExactDecimal(magnitude.AsBigInteger(),power).ToFixed()+" J");
        }
        return CBORJSON.ToJSON(value) ?? JValue.CreateNull();
    }

    private static CBORValue Encode(JToken value, String path)
    {
        if (value is JObject obj)
            return CBORValue.FromMap(obj.Properties().Select(p => new KeyValuePair<CBORValue,CBORValue>(
                CBORValue.FromText(p.Name), Encode(p.Value, path + "/" + p.Name))).ToList());
        if (value is JArray array)
            return CBORValue.FromArray(array.Select(v => Encode(v, path + "/*")).ToList());
        if (value.Type == JTokenType.String && Regex.IsMatch(path,
            @"^/sessions/\*/(measurements/\*/(energyDelta|readings/\*/energy)|energyBalances/(charge|discharge)/budget/(residual|combinedStandardUncertainty|expandedUncertainty|terms/\*/(energy|standardUncertainty)))$"))
        {
            var text = (String)value!;
            if (!text.EndsWith(" J",StringComparison.Ordinal) || !ExactDecimal.TryParse(text[..^2],out var number) ||
                number.Exponent is < -4096 or > 4096 || number.ToFixed()+" J" != text)
                throw new InvalidDataException("Unrepresentable quantity " + path);
            var magnitude = number.Exponent >= 0
                ? CBORValue.FromBigInteger(number.Mantissa * System.Numerics.BigInteger.Pow(10,number.Exponent))
                : CBORValue.Tagged(CBORTag.DecimalFraction, CBORValue.FromArray(new CBORValue[] {
                      CBORValue.FromBigInteger(number.Exponent), CBORValue.FromBigInteger(number.Mantissa)
                  }));
            return CBORValue.Tagged(CBORTag.MetrologicalValue, CBORValue.FromArray(new CBORValue[] {
                magnitude,CBORValue.FromBigInteger(20)
            }));
        }
        return value.Type switch {
            JTokenType.Null => CBORValue.Null,
            JTokenType.String => CBORValue.FromText((String)value!),
            JTokenType.Boolean => CBORValue.FromBoolean((Boolean)value),
            JTokenType.Integer => CBORValue.FromBigInteger(new System.Numerics.BigInteger((Int64)value)),
            _ => throw new InvalidDataException("Unsupported CBOR scalar")
        };
    }
}
