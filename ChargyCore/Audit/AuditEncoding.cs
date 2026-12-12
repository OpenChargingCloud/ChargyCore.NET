using System.Text;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using org.GraphDefined.Vanaheimr.Illias;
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
            if (!EVMetrologicalCBOR.TryParseMetrologicalValue((String)value!, out var quantity))
                throw new InvalidDataException("Unrepresentable quantity " + path);
            return quantity.ToCBOR();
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
