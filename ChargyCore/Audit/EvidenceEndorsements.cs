using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using org.GraphDefined.Vanaheimr.COSE;

namespace cloud.charging.open.chargy.Audit;

/// <summary>
/// The outcome of comparing the application identity claimed in a package with a reference of published releases.
/// With knownRelease, <paramref name="Release"/> names the matching release as the reference lists it.
/// <paramref name="Document"/> is the reference itself: the endorsement records its SHA-512 beside <paramref name="Uri"/>.
/// </summary>
public sealed record ApplicationCheckInput(String Result, JObject? Release, String Uri, Byte[] Document);

/// <summary>What to endorse. A replayed endorsement needs the object a local replay of exactly this package returned.</summary>
public sealed record EvidenceEndorsementInput(String Role, String Statement)
{
    /// <summary>The result of <see cref="VerificationEvidencePackage.Reproduce"/> for exactly this package, also a negative one.</summary>
    public EvidenceReproduction? Reproduction { get; init; }
    /// <summary>Self-description of the application that performed the replay (an identity input).</summary>
    public JObject? Application { get; init; }
    /// <summary>e.g. the calibration authority.</summary>
    public String? Authority { get; init; }
    /// <summary>e.g. a file number.</summary>
    public String? Reference { get; init; }
    /// <summary>Signing time claimed by the signer, UTC Unix milliseconds. Not independent evidence of time.</summary>
    public Int64? ClaimedAt { get; init; }
    /// <summary>Only for a package with an application identity.</summary>
    public ApplicationCheckInput? ApplicationCheck { get; init; }
}

/// <summary>A locally selected endorser key for one role. Never taken from the archive or the endorsement.</summary>
public sealed record EndorserTrust(String Role, COSEKey Key);

/// <summary>The assessment of one endorsement.</summary>
/// <param name="Position">Zero-based position among all entries of the timestamp chain.</param>
/// <param name="KeyId">The COSE key thumbprint named by the envelope, unauthenticated.</param>
/// <param name="Signature">verified only if a locally trusted key for the claimed role signed it; else unknownSigner, invalidSignature or roleMismatch.</param>
/// <param name="Algorithm">The verified signature algorithm, or null.</param>
/// <param name="Claim">Claims of the signer. Authenticated only when the signature is verified.</param>
/// <param name="Report">The replayed report stored with a replayed endorsement, or null.</param>
/// <param name="CoveringTimestamps">Indices into the serial timestamps that come after this endorsement.</param>
/// <param name="CoveringTimeRounds">Indices into the parallel time rounds that come after this endorsement.</param>
public sealed record EndorsementAssessment(Int32 Position, String KeyId, String Signature, String? Algorithm, JObject Claim,
                                           VerificationReport? Report, IReadOnlyList<Int32> CoveringTimestamps, IReadOnlyList<Int32> CoveringTimeRounds);

/// <summary>Every endorsement of one package.</summary>
public sealed record EndorsementsAssessment(String PackageSha512, IReadOnlyList<EndorsementAssessment> Endorsements);

/// <summary>
/// Endorsements of Verification Evidence Packages, as ChargyCore.TS <c>EvidenceEndorsements.ts</c>. An endorsement
/// never makes a package more valid: authenticate and replay the package, and check its time evidence, separately.
/// </summary>
public static class EvidenceEndorsements
{
    private static Byte[] OriginalOf(Byte[] evidence) => TimeRounds.Read(evidence).Chain.Original;

    private static JObject EndorsementOf(Byte[] evidence, EvidenceEndorsementInput input)
    {
        var original = OriginalOf(evidence);
        JToken replay = JValue.CreateNull();
        if (input.Statement == "replayed")
        {
            var record = input.Reproduction is null ? null : VerificationEvidencePackage.ReplayRecordOf(input.Reproduction);
            if (record?.PackageSha512 != Convert.ToHexStringLower(SHA512.HashData(original)))
                throw new InvalidOperationException("Replay this exact evidence package locally before endorsing it as replayed");
            replay = new JObject {
                ["reproduced"] = record.Reproduced, ["reportMatches"] = record.ReportMatches, ["policyMatches"] = record.PolicyMatches,
                ["findingsMatch"] = record.FindingsMatch,
                ["originalReportDigest"] = "SHA-256:" + record.OriginalReportSha256, ["actualReportDigest"] = "SHA-256:" + record.ActualReportSha256,
                ["archivedPolicyDigest"] = "SHA-256:" + record.PolicySha256, ["manifestSignature"] = record.ManifestSignature,
                ["implementation"] = new JObject { ["name"] = VerificationReport.SoftwareName, ["version"] = VerificationReport.SoftwareVersion },
                ["application"] = input.Application is null ? JValue.CreateNull()
                                  : ApplicationIdentity.Normalize(input.Application, VerificationReport.SoftwareVersion)
            };
        }
        else if (input.Statement != "acknowledged" || input.Reproduction is not null || input.Application is not null)
            throw EvidenceEndorsementFormat.Fail("only replayed endorsements carry a reproduction");
        var check = input.ApplicationCheck;
        if (check is not null && check.Document is null)
            throw EvidenceEndorsementFormat.Fail("applicationCheck.reference.document must be the bytes of the reference document");
        JToken release = JValue.CreateNull();
        if (check?.Release is { } given)
        {
            var copy = (JObject)given.DeepClone();
            if (copy["commit"] is null) copy["commit"] = null;
            if (copy["artifacts"] is null) copy["artifacts"] = new JArray();
            release = copy;
        }
        var endorsement = EvidenceEndorsementFormat.Check(new JObject {
            ["@context"] = EvidenceEndorsementFormat.Context, ["packageDigest"] = EvidenceEndorsementFormat.Digest("SHA-512", original),
            ["role"] = input.Role, ["statement"] = input.Statement, ["replay"] = replay,
            ["applicationCheck"] = check is null ? JValue.CreateNull() : new JObject {
                ["result"] = check.Result, ["release"] = release,
                ["reference"] = new JObject { ["uri"] = check.Uri, ["digest"] = EvidenceEndorsementFormat.Digest("SHA-512", check.Document!) } },
            ["authority"] = input.Authority is null ? JValue.CreateNull() : new JValue(input.Authority),
            ["reference"] = input.Reference is null ? JValue.CreateNull() : new JValue(input.Reference),
            ["claimedAt"] = input.ClaimedAt is { } at ? new JValue(at) : JValue.CreateNull()
        });
        EvidenceEndorsementFormat.CheckBinding(endorsement, new EvidenceEndorsementFormat.PackageBinding(original));
        return endorsement;
    }

    /// <summary>
    /// The payload <see cref="Create"/> would sign for the same evidence and input, without signing it. Show it to
    /// the signer before signing. It applies the same checks and throws in the same cases.
    /// </summary>
    public static JObject Preview(Byte[] evidence, EvidenceEndorsementInput input) => EndorsementOf(evidence, input);

    /// <summary>
    /// Sign an endorsement of the unchanged evidence package contained in <paramref name="evidence"/>, a VEP, a
    /// timestamp chain or a time-round archive. Returns a detached COSE_Sign1 document. Add it with <see cref="Append"/>.
    /// </summary>
    public static Byte[] Create(Byte[] evidence, EvidenceEndorsementInput input, COSEKey key)
    {
        var signed = EvidenceCose.SignPayload(EvidenceEndorsementFormat.Encode(EndorsementOf(evidence, input)), key, EvidenceEndorsementFormat.ContentType);
        if (signed.Length > EvidenceEndorsementFormat.MaxBytes)
            throw new InvalidDataException("Evidence endorsement exceeds " + EvidenceEndorsementFormat.MaxBytes + " bytes; list fewer application artifacts");
        return signed;
    }

    /// <summary>
    /// Append a signed endorsement to a VEP, its serial timestamp chain or a time-round archive. Every later
    /// timestamp or time round covers it: before the first time round it joins the serial chain, after it the
    /// archive, so an officer or a second service can still sign a package a service answered.
    /// <paramref name="replayedReport"/> stores the
    /// report of a replayed endorsement beside it; its digest must equal the signed actualReportDigest, and a
    /// refusal requires it. Structural checks only, see <see cref="Verify"/>.
    /// </summary>
    public static Byte[] Append(Byte[] bytes, Byte[] endorsement, VerificationReport? replayedReport = null)
        => TimeRounds.AppendEndorsement(bytes, endorsement, replayedReport?.Serialize());

    private static VerificationReport StoredReport(Byte[] bytes)
    {
        try { return VerificationReport.Read(bytes); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            throw new InvalidDataException("Invalid replayed report: expected a canonical verification report");
        }
    }

    /// <summary>
    /// Check each endorsement separately against locally selected keys per role. Structurally invalid archives throw.
    /// </summary>
    public static EndorsementsAssessment Verify(Byte[] bytes, IEnumerable<EndorserTrust> endorsers)
    {
        var trusted = new Dictionary<String, (COSEKey Key, HashSet<String> Roles)>(StringComparer.Ordinal);
        foreach (var (role, key) in endorsers)
        {
            if (!EvidenceEndorsementFormat.Roles.Contains(role) || key?.Algorithm is null)
                throw new ArgumentException("Endorser trust requires a known role and an explicit COSE algorithm");
            var keyId = EvidenceCose.KeyId(key);
            if (!trusted.TryGetValue(keyId, out var entry)) trusted[keyId] = entry = (key.ToPublicCOSEKey(), new HashSet<String>(StringComparer.Ordinal));
            if (!entry.Roles.Add(role)) throw new ArgumentException("Repeated endorser trust entry");
        }
        var archive = TimeRounds.Read(bytes);
        var chain = archive.Chain;
        var serial = chain.Entries.Count;
        // Positions of the serial chain come first; every round lies after all of them.
        var all = chain.Endorsements.Select(e => (Entry: e, InArchive: false))
                       .Concat(archive.Endorsements.Select(e => (Entry: e, InArchive: true)));
        var endorsements = all.Select(item => {
            var (e, inArchive) = item;
            var position = inArchive ? serial + e.Position : e.Position;
            var (claim, keyId, envelope) = e.Envelope;
            var signature = "unknownSigner";
            String? algorithm = null;
            if (trusted.TryGetValue(keyId, out var entry))
            {
                var result = EvidenceCose.VerifyPayload(envelope, entry.Key, EvidenceEndorsementFormat.ContentType);
                if (!result.Verified) signature = "invalidSignature";
                else
                {
                    algorithm = result.Algorithm;
                    signature = entry.Roles.Contains((String)claim["role"]!) ? "verified" : "roleMismatch";
                }
            }
            var report = e.Report is null ? null : StoredReport(e.Report);
            return new EndorsementAssessment(position, keyId, signature, algorithm, (JObject)claim.DeepClone(), report,
                chain.Tokens.Select((token, i) => (token, i)).Where(t => !inArchive && t.token.Position > e.Position).Select(t => t.i).ToArray(),
                archive.Rounds.Select((round, i) => (round, i)).Where(r => !inArchive || r.round.Position > e.Position).Select(r => r.i).ToArray());
        }).ToArray();
        return new(Convert.ToHexStringLower(SHA512.HashData(chain.Original)), endorsements);
    }
}
