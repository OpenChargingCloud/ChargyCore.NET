using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using cloud.charging.open.chargy.EV;
using static cloud.charging.open.chargy.Audit.AuditEncoding;

namespace cloud.charging.open.chargy.Audit;

/// <summary>
/// What a checking application states about itself, recorded as <c>software/application.json</c>
/// in a manifest v2 evidence package, and in replayed endorsements. Every field is a claim of that
/// application. Port of ChargyCore.TS <c>ApplicationIdentity.ts</c>: the same normalization, the same
/// limits in UTF-16 code units and the same canonical JSON.
/// </summary>
public static class ApplicationIdentity
{
    /// <summary>The JSON-LD context of an application identity.</summary>
    public const String Context = "https://open.charging.cloud/contexts/ChargyApplicationIdentity/v1";
    /// <summary>Allowed runtime kinds.</summary>
    public static readonly IReadOnlyList<String> RuntimeKinds = ["browser", "electron", "node", "android", "ios", "other"];
    /// <summary>At most this many artifacts.</summary>
    public const Int32 MaxArtifacts = 1000;
    /// <summary>At most this many components.</summary>
    public const Int32 MaxComponents = 100;
    /// <summary>Hash algorithms a build digest may use.</summary>
    public static readonly IReadOnlyList<String> BuildDigestAlgorithms = ["SHA-256", "SHA-384", "SHA-512"];

    private const Int32 MaxText = 256;
    private const Int32 MaxLongText = 2048;

    private static Exception Fail(String message) => new InvalidDataException("Invalid application identity: " + message);

    #region Shared text rules (also used by the endorsement format)

    // ECMAScript WhiteSpace and LineTerminator, what String.prototype.trim removes.
    private static Boolean JSWhiteSpace(Char c) => c is '\t' or '\n' or '\v' or '\f' or '\r' or ' ' or '\u00A0' or '\u1680'
        or (>= '\u2000' and <= '\u200A') or '\u2028' or '\u2029' or '\u202F' or '\u205F' or '\u3000' or '\uFEFF';

    /// <summary>No control characters and no unpaired surrogates.</summary>
    internal static Boolean HasForbiddenCharacters(String value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (c <= '\u001F' || c is >= '\u007F' and <= '\u009F') return true;
            if (Char.IsHighSurrogate(c))
            {
                if (i + 1 >= value.Length || !Char.IsLowSurrogate(value[i + 1])) return true;
                i++;
            }
            else if (Char.IsLowSurrogate(c)) return true;
        }
        return false;
    }

    /// <summary>A non-empty string of at most <paramref name="max"/> UTF-16 code units, trimmed, without forbidden characters.</summary>
    internal static Boolean IsText(JToken? value, Int32 max, out String text)
    {
        text = "";
        if (value is null || value.Type != JTokenType.String) return false;
        text = (String)value!;
        return text.Length > 0 && text.Length <= max && !JSWhiteSpace(text[0]) && !JSWhiteSpace(text[^1]) && !HasForbiddenCharacters(text);
    }

    internal static Int32 Ordinal(String a, String b) => String.CompareOrdinal(a, b);

    #endregion

    private static String TextField(JToken? value, String where, Int32 max = MaxText)
        => IsText(value, max, out var text) ? text
           : throw Fail(where + " must be a non-empty trimmed string of at most " + max + " characters without control characters");

    private static String HexField(JToken? value, Int32[] lengths, String where)
    {
        if (value?.Type != JTokenType.String || !lengths.Contains(((String)value!).Length) || !Regex.IsMatch((String)value!, @"\A[0-9a-f]+\z"))
            throw Fail(where + " must be lowercase hexadecimal with " + String.Join(" or ", lengths) + " digits");
        return (String)value!;
    }

    private static void OnlyKeys(JObject value, String[] allowed, String where)
    {
        foreach (var property in value.Properties())
            if (!allowed.Contains(property.Name)) throw Fail("unexpected field " + where + "." + property.Name);
    }

    private static String ArtifactPath(JToken? value, String where)
    {
        var path = TextField(value, where, MaxLongText);
        if (path.Contains('\\') || path.StartsWith('/') || Regex.IsMatch(path, @"\A[a-zA-Z][a-zA-Z0-9+.\-]*:") ||
            path.Split('/').Any(segment => segment is "" or "." or ".."))
            throw Fail(where + " must be a relative path with forward slashes and without empty, '.' or '..' segments");
        return path;
    }

    private static JObject Component(JToken value, String where)
    {
        if (value is not JObject obj) throw Fail(where + " must be an object");
        OnlyKeys(obj, ["name", "version"], where);
        return new JObject { ["name"] = TextField(obj["name"], where + ".name"), ["version"] = TextField(obj["version"], where + ".version") };
    }

    private static JObject Artifact(JToken value, String where)
    {
        if (value is not JObject obj) throw Fail(where + " must be an object");
        OnlyKeys(obj, ["path", "bytes", "sha256", "sha512"], where);
        var bytes = obj["bytes"];
        if (bytes?.Type != JTokenType.Integer || !Int64.TryParse(bytes.ToString(Newtonsoft.Json.Formatting.None), out var length) ||
            length < 0 || length > 9007199254740991)
            throw Fail(where + ".bytes must be a non-negative safe integer");
        return new JObject {
            ["path"] = ArtifactPath(obj["path"], where + ".path"), ["bytes"] = length,
            ["sha256"] = HexField(obj["sha256"], [64], where + ".sha256"),
            ["sha512"] = HexField(obj["sha512"], [128], where + ".sha512")
        };
    }

    private static List<JObject> List(JToken? value, Int32 max, String where, Func<JToken, String, JObject> item, String key)
    {
        if (value is null) return [];
        if (value is not JArray array || array.Count > max) throw Fail(where + " must be an array of at most " + max + " entries");
        var items = array.Select((v, i) => item(v, where + "[" + i + "]")).ToList();
        items.Sort((a, b) => Ordinal((String)a[key]!, (String)b[key]!));
        for (var i = 1; i < items.Count; i++)
            if ((String)items[i - 1][key]! == (String)items[i][key]!) throw Fail("duplicate " + where + " entry " + (String)items[i][key]!);
        return items;
    }

    private static JToken? Present(JObject obj, String name) => obj.TryGetValue(name, out var value) ? value : null;

    /// <summary>
    /// Validate caller input and return the normalized identity of an application running this port. The
    /// ChargyCore.NET component is set to <paramref name="coreVersion"/>; a different claimed version of it is
    /// rejected instead of replaced.
    /// </summary>
    public static JObject Normalize(JObject input, String coreVersion)
        => NormalizeFor(input, VerificationReport.SoftwareName, coreVersion);

    /// <summary>Like <see cref="Normalize"/>, for any implementation that produced the report or performed the replay.</summary>
    public static JObject NormalizeFor(JObject input, String implementationName, String implementationVersion)
    {
        if (input is null) throw Fail("must be an object");
        OnlyKeys(input, ["@context", "application", "components", "artifacts", "runtime", "origin"], "identity");
        if (Present(input, "@context") is { } context && !(context.Type == JTokenType.String && (String)context! == Context))
            throw Fail("unknown @context");
        if (Present(input, "application") is not JObject app) throw Fail("application must be an object");
        OnlyKeys(app, ["name", "version", "commit"], "application");
        if (Present(input, "runtime") is not JObject runtime) throw Fail("runtime must be an object");
        OnlyKeys(runtime, ["kind", "description"], "runtime");
        if (runtime["kind"]?.Type != JTokenType.String || !RuntimeKinds.Contains((String)runtime["kind"]!))
            throw Fail("runtime['kind'] must be one of " + String.Join(", ", RuntimeKinds));
        var components = List(Present(input, "components"), MaxComponents, "components", Component, "name");
        var core = components.FirstOrDefault(c => (String)c["name"]! == implementationName);
        if (core is not null && (String)core["version"]! != implementationVersion)
            throw Fail("claims " + implementationName + " " + (String)core["version"]! + " but the report was produced by " + implementationVersion);
        if (core is null)
        {
            if (components.Count >= MaxComponents) throw Fail("too many components");
            components.Add(new JObject { ["name"] = TextField(implementationName, "implementation name"),
                                         ["version"] = TextField(implementationVersion, "core version") });
            components.Sort((a, b) => Ordinal((String)a["name"]!, (String)b["name"]!));
        }
        var commit = Present(app, "commit");
        var description = Present(runtime, "description");
        var origin = Present(input, "origin");
        return new JObject {
            ["@context"] = Context,
            ["application"] = new JObject {
                ["name"] = TextField(app["name"], "application.name"),
                ["version"] = TextField(app["version"], "application.version"),
                ["commit"] = commit is null || commit.Type == JTokenType.Null ? JValue.CreateNull() : HexField(commit, [40, 64], "application.commit")
            },
            ["components"] = new JArray(components),
            ["artifacts"] = new JArray(List(Present(input, "artifacts"), MaxArtifacts, "artifacts", Artifact, "path")),
            ["runtime"] = new JObject {
                ["kind"] = (String)runtime["kind"]!,
                ["description"] = description is null || description.Type == JTokenType.Null ? JValue.CreateNull()
                                  : TextField(description, "runtime['description']", MaxLongText)
            },
            ["origin"] = origin is null || origin.Type == JTokenType.Null ? JValue.CreateNull() : TextField(origin, "origin", MaxLongText)
        };
    }

    private static JToken TextField(String value, String where) => TextField(new JValue(value), where);

    /// <summary>Validate a published release (name, version, commit, artifacts) and return it normalized.</summary>
    public static JObject NormalizeRelease(JObject input)
    {
        if (input is null) throw Fail("release must be an object");
        OnlyKeys(input, ["name", "version", "commit", "artifacts"], "release");
        var commit = Present(input, "commit");
        return new JObject {
            ["name"] = TextField(input["name"], "release.name"),
            ["version"] = TextField(input["version"], "release.version"),
            ["commit"] = commit is null || commit.Type == JTokenType.Null ? JValue.CreateNull() : HexField(commit, [40, 64], "release.commit"),
            ["artifacts"] = new JArray(List(Present(input, "artifacts"), MaxArtifacts, "release.artifacts", Artifact, "path"))
        };
    }

    /// <summary>
    /// Whether <paramref name="identity"/> claims to be <paramref name="release"/>: the same name, version and
    /// commit, and every artifact of the identity is a file of the release with the same size and digests.
    /// </summary>
    public static Boolean MatchesRelease(JObject identity, JObject release)
    {
        var app = identity["application"]!;
        if (!JToken.DeepEquals(app["name"], release["name"]) || !JToken.DeepEquals(app["version"], release["version"]) ||
            !JToken.DeepEquals(app["commit"] ?? JValue.CreateNull(), release["commit"] ?? JValue.CreateNull()))
            return false;
        var files = new Dictionary<String, JToken>(StringComparer.Ordinal);
        foreach (var file in release["artifacts"] ?? new JArray()) files.TryAdd((String)file["path"]!, file);
        return (identity["artifacts"] ?? new JArray()).All(a =>
            a["path"]?.Type == JTokenType.String && files.TryGetValue((String)a["path"]!, out var file) && JToken.DeepEquals(file["bytes"], a["bytes"]) &&
            JToken.DeepEquals(file["sha256"], a["sha256"]) && JToken.DeepEquals(file["sha512"], a["sha512"]));
    }

    /// <summary>
    /// One digest over all delivered files of a build: <c>ALGORITHM:hex</c> over the canonical JSON of the
    /// artifact list, sorted by path. Null without files.
    /// </summary>
    public static String? BuildDigest(JArray artifacts, String algorithm = "SHA-512")
    {
        if (!BuildDigestAlgorithms.Contains(algorithm)) throw new ArgumentException("Unsupported build digest algorithm: " + algorithm);
        var files = List(artifacts, MaxArtifacts, "artifacts", Artifact, "path");
        return files.Count == 0 ? null : algorithm + ":" + Convert.ToHexStringLower(HashData(algorithm, Json(new JArray(files))));
    }

    internal static Byte[] HashData(String algorithm, Byte[] data) => algorithm switch {
        "SHA-256" => SHA256.HashData(data),
        "SHA-384" => SHA384.HashData(data),
        "SHA-512" => SHA512.HashData(data),
        _ => throw new ArgumentException("Unsupported digest algorithm: " + algorithm)
    };

    /// <summary>Canonical JSON bytes of a normalized identity.</summary>
    public static Byte[] Serialize(JObject identity) => Json(identity);

    /// <summary>
    /// Parse <c>software/application.json</c>. Requires the exact canonical, normalized form and the implementation
    /// that produced the report (its <c>software</c>) as a component with its version. Validates the format only;
    /// the content remains a claim of the producer.
    /// </summary>
    public static JObject Parse(Byte[] bytes, String implementationName, String implementationVersion)
    {
        String json;
        try { json = new UTF8Encoding(false, true).GetString(bytes); }
        catch (DecoderFallbackException) { throw Fail("not UTF-8"); }
        JObject parsed;
        try { parsed = ChargyLib.ParseJSONWithoutDuplicateKeys(json); }
        catch (Exception e) when (e is not InvalidDataException) { throw Fail("not JSON"); }
        if (!(parsed["@context"]?.Type == JTokenType.String && (String)parsed["@context"]! == Context)) throw Fail("unknown @context");
        if (parsed["application"] is not JObject app || !app.ContainsKey("commit")) throw Fail("application.commit must be present");
        if (parsed["runtime"] is not JObject runtime || !runtime.ContainsKey("description") || !parsed.ContainsKey("origin") ||
            !parsed.ContainsKey("components") || !parsed.ContainsKey("artifacts"))
            throw Fail("missing required field");
        var identity = NormalizeFor(parsed, implementationName, implementationVersion);
        if (!Json(identity).AsSpan().SequenceEqual(bytes)) throw Fail("not in canonical, normalized form");
        return identity;
    }

    /// <summary>Digest a delivered file for the artifacts of an identity, e.g. in a build script.</summary>
    public static JObject ArtifactOf(String path, Byte[] data)
        => Artifact(new JObject { ["path"] = path, ["bytes"] = data.LongLength,
                                  ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(data)),
                                  ["sha512"] = Convert.ToHexStringLower(SHA512.HashData(data)) }, "artifact");
}
