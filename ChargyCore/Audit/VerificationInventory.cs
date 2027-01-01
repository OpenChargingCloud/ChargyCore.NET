using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using static cloud.charging.open.chargy.Audit.AuditEncoding;

namespace cloud.charging.open.chargy.Audit;

/// <summary>
/// The sources and packages a build consists of, as <c>verificationComponents</c> of a ChargyCore.TS build manifest.
/// A verification report v7 states the digests of this list and the verifier sources that decided its sessions.
/// </summary>
public sealed class VerificationInventory
{

    private static readonly Lazy<VerificationInventory> own = new(FromAssembly);
    private static readonly Regex SourceLine = new(@"\A(?<sha256>[0-9a-f]{64})  (?<path>[^\r\n]+)\z", RegexOptions.CultureInvariant);

    private readonly JObject                     inputs;
    private readonly JArray                      sources;
    private readonly Dictionary<String, String>  digests;

    private VerificationInventory(JArray sources, String packageLockSha256, JArray dependencies, String? sourceTreeSha256 = null)
    {
        this.sources = sources;
        digests      = new(StringComparer.Ordinal);
        foreach (var source in sources)
            if (!digests.TryAdd((String) source["path"]!, (String) source["sha256"]!))
                throw new InvalidDataException("Duplicate source in the build inventory: " + source["path"]);
        inputs = new JObject {
            ["sourceTreeSha256"]  = Digest(Json(sources)),
            ["packageLockSha256"] = packageLockSha256,
            ["dependencies"]      = dependencies
        };
        if (sourceTreeSha256 is not null && sourceTreeSha256 != (String?) inputs["sourceTreeSha256"])
            throw new InvalidDataException("The sources of the build inventory differ from their digest");
    }


    /// <summary>
    /// The inventory of this build, collected while it was compiled. It describes the running assembly in its own words:
    /// to check a report, use the inventory of a build you trust.
    /// </summary>
    public static VerificationInventory Build => own.Value;

    // Both resources come from the build, see VerificationInventory.targets. Nothing is read from the host.
    private static VerificationInventory FromAssembly()
    {

        static String Resource(String name)
        {
            using var stream = typeof(VerificationInventory).Assembly.GetManifestResourceStream(name)
                                   ?? throw new InvalidOperationException("This assembly was built without its inventory: " + name);
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            // As the sources: a checkout on Windows and one on Linux have the same digest.
            return Encoding.UTF8.GetString(bytes.ToArray()).Replace("\r\n", "\n", StringComparison.Ordinal);
        }

        var sources = new JArray(Resource("verifier-sources.txt").Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line =>
            SourceLine.Match(line) is { Success: true } match
                ? new JObject { ["path"] = match.Groups["path"].Value, ["sha256"] = match.Groups["sha256"].Value }
                : throw new InvalidDataException("Invalid source in the build inventory: " + line)));

        var packageLock = Resource("packages.lock.json");
        var packages    = new SortedDictionary<String, String>(StringComparer.Ordinal);
        foreach (var framework in ((JObject) ChargyLib.ParseJSONWithoutDuplicateKeys(packageLock)["dependencies"]!).Properties())
            foreach (var package in ((JObject) framework.Value).Properties())
            {
                // The sibling projects are listed, too. They are compiled from source and stated as such.
                if ((String?) package.Value["type"] == "Project") continue;
                var purl      = $"pkg:nuget/{package.Name}@{(String?) package.Value["resolved"]}";
                var integrity = "sha512-" + (String?) package.Value["contentHash"];
                if (!packages.TryAdd(purl, integrity) && packages[purl] != integrity)
                    throw new InvalidDataException("Conflicting package integrity for " + purl);
            }

        return new(sources, Digest(Encoding.UTF8.GetBytes(packageLock)),
                   new JArray(packages.Select(package => new JObject { ["purl"] = package.Key, ["integrity"] = package.Value })));

    }

    /// <summary>
    /// Read the inventory of another build, <see cref="ToJSON"/> or <c>verificationComponents</c> of a ChargyCore.TS build
    /// manifest. Obtain and authenticate it independently of the report: this checks only that it is consistent.
    /// </summary>
    public static VerificationInventory Parse(JObject manifest)
    {
        static JArray List(JToken? value, String first, String second)
            => value is JArray items && items.All(item => item is JObject { Count: 2 } entry && entry[first]?.Type == JTokenType.String &&
                                                          entry[second]?.Type == JTokenType.String)
                   ? (JArray) items.DeepClone()
                   : throw new InvalidDataException("Invalid build inventory");
        static String Text(JToken? value)
            => value?.Type == JTokenType.String ? (String) value! : throw new InvalidDataException("Invalid build inventory");
        return new(List(manifest["sources"], "path", "sha256"), Text(manifest["packageLockSha256"]),
                   List(manifest["dependencies"], "purl", "integrity"), Text(manifest["sourceTreeSha256"]));
    }

    /// <summary>This inventory as JSON, to be published and signed together with a build.</summary>
    public JObject ToJSON()
    {
        var json = (JObject) inputs.DeepClone();
        json["sources"] = sources.DeepClone();
        return json;
    }

    /// <summary>
    /// Whether the report was computed by this build, as far as it says: every digest and every verifier source it states
    /// is one of this inventory. False for a report before v7. A report can claim any build. Only its signature
    /// says who claims it, and nothing in it proves which software ran.
    /// </summary>
    public Boolean Describes(VerificationReport report)
    {
        if (report.ToJSON()["software"]?["components"] is not JObject components) return false;
        var modules = components["modules"]!;
        // Reading the report has already compared the digest of the components with their contents.
        foreach (var name in new[] { "sha256", "modules", "bySession" }) components.Remove(name);
        return Json(components).AsSpan().SequenceEqual(Json(inputs)) &&
               modules.All(module => digests.TryGetValue((String) module["path"]!, out var sha256) && sha256 == (String?) module["sha256"]);
    }

    /// <summary>The <c>software.components</c> of a report on these sessions, given by the sources that decided each of them.</summary>
    internal JObject Components(IEnumerable<IEnumerable<String>> verifiedBy)
    {
        var bySession = verifiedBy.Select(paths => paths.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()).ToArray();
        var json      = (JObject) inputs.DeepClone();
        json["modules"]   = new JArray(bySession.SelectMany(paths => paths).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(path =>
            new JObject { ["path"] = path, ["sha256"] = digests.TryGetValue(path, out var sha256) ? sha256
                                                            : throw new InvalidOperationException("Missing in the build inventory: " + path) }));
        json["bySession"] = new JArray(bySession.Select(paths => new JArray(paths)));
        json["sha256"]    = Digest(Json(json));
        return json;
    }

}

/// <summary>
/// The sources a session names in a report v7 when they decided something about it, as ChargyCore.TS <c>track()</c>.
/// Recorded where they are called and never read from a record. OCMF and calibration certificates are verified by
/// several files, and a session names all that decide on the result. Helpers and the sibling repositories are not
/// listed session by session: the digest of the source tree covers them.
/// </summary>
internal static class VerifierSource
{
    private const String Core = "ChargyCore.NET/ChargyCore/";

    internal const String RecordProcessor         = Core + "Formats/ChargeTransparencyRecordProcessor.cs";
    internal const String Alfen                   = Core + "Formats/Alfen/AlfenCrypt01.cs";
    internal const String BSM                     = Core + "Formats/BSM/BSMCrypt01.cs";
    internal const String ChargePoint             = Core + "Formats/ChargePoint/ChargePointCrypt01.cs";
    internal const String EDL40                   = Core + "Formats/EDL40/EDL40Crypt01.cs";
    internal const String EMH                     = Core + "Formats/EMH/EMHCrypt01.cs";
    internal const String GDF                     = Core + "Formats/GDF/GDFCrypt01.cs";
    internal const String Mennekes                = Core + "Formats/Mennekes/MennekesCrypt01.cs";
    internal const String OCMF                    = Core + "Formats/OCMF/OCMFCrypt01.cs";
    internal const String OCMFAlgorithms          = Core + "Formats/OCMF/OCMFSignatureAlgorithm.cs";
    internal const String OCMFDocuments           = Core + "Formats/OCMF/OCMFDocumentScanner.cs";
    internal const String OCMFRecords             = Core + "Formats/OCMF/OCMFFormat.cs";
    internal const String OCMFSeries              = Core + "Formats/OCMF/OCMFSeries.cs";
    internal const String OCMFSignatures          = Core + "Formats/OCMF/OCMFSignatureValidator.cs";
    internal const String PCDF                    = Core + "Formats/PCDF/PCDFCrypt01.cs";
    internal const String EnergyQuantities        = Core + "EV/EnergyQuantities.cs";
    internal const String Certificates            = Core + "EV/DCCVerification.cs";
    internal const String CertificateProfiles     = Core + "EV/DCCMetrologicalProfile.cs";
    internal const String CertificateTrust        = Core + "EV/DCCTrustPolicy.cs";
    internal const String SessionCertificates     = Core + "EV/DCCSessionVerification.cs";
    internal const String EVMeasurements          = Core + "EV/EVMeasurementVerification.cs";
    internal const String SessionDimensions       = Core + "DataStructures/SessionDimensions.cs";
    internal const String MeterTrust              = Core + "Audit/MeterTrustPolicy.cs";
    internal const String MeterKeys               = Core + "Formats/OCMF/MeterKeyVerification.cs";
    internal const String PublishedMeterEvidence  = Core + "Formats/OCMF/PublishedMeterEvidence.cs";
    internal const String TrustAnchor             = Core + "Formats/OCMF/RoamingNetworkTrustAnchor.cs";

    /// <summary>What decides about an OCMF session, <c>ocmfSources</c> of ChargyCore.TS.</summary>
    internal static readonly IReadOnlyList<String> OCMFSession
        = [ OCMF, OCMFAlgorithms, OCMFDocuments, OCMFRecords, OCMFSeries, OCMFSignatures ];

    /// <summary>What decides about the calibration certificates of a session, <c>dccSources</c> of ChargyCore.TS.</summary>
    internal static readonly IReadOnlyList<String> CalibrationCertificates
        = [ Certificates, CertificateProfiles, CertificateTrust, SessionCertificates ];
}
