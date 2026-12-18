using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using org.GraphDefined.Vanaheimr.Illias;
using org.GraphDefined.Vanaheimr.COSE;

namespace cloud.charging.open.chargy.Audit;

/// <summary>One independently authorized time authority: a pinned COSE key, or an exact RFC 3161 TSA leaf and policy.</summary>
public sealed record TimeAuthorityPin(String KeyId, String Holder, Byte[]? Certificate = null, String? PolicyOid = null);

/// <summary>How many distinct holders must agree on a time round, and how wide their intervals may be.</summary>
public sealed record TimeQuorumPolicy(Int32 Required, Int64 MaxUncertaintyMs, IReadOnlyList<TimeAuthorityPin> Authorities);

internal static class TimeQuorum
{
    internal sealed record Vote(String Format, String KeyId, String Holder, String Algorithm, String TokenSha512, String? Serial,
                                Int64 IssuedAt, Int64 UncertaintyMs);

    internal sealed record AssessedVote(Vote Vote, CryptoAssessment Earliest, CryptoAssessment ProtectedUntil, String HashAtIssue,
                                        String HashAtHandover, String? CmsHashAtIssue, String? CmsHashAtHandover, String Status)
    {
        internal JObject ToJSON() => new() {
            ["format"] = Vote.Format, ["keyId"] = Vote.KeyId, ["holder"] = Vote.Holder, ["algorithm"] = Vote.Algorithm,
            ["tokenSha512"] = Vote.TokenSha512, ["serial"] = Vote.Serial, ["issuedAt"] = Vote.IssuedAt, ["uncertaintyMs"] = Vote.UncertaintyMs,
            ["earliest"] = Earliest.ToJSON(), ["protectedUntil"] = ProtectedUntil.ToJSON(), ["hashAtIssue"] = HashAtIssue,
            ["hashAtHandover"] = HashAtHandover, ["cmsHashAtIssue"] = CmsHashAtIssue, ["cmsHashAtHandover"] = CmsHashAtHandover,
            ["status"] = Status
        };
    }

    internal sealed record RoundAssessment(String Hash, String RoundSha512, IReadOnlyList<TimeTarget> Targets, IReadOnlyList<AssessedVote> Votes,
                                           IReadOnlyList<String> Holders, Int64 Lower, Int64 Upper, String Status, String Reason)
    {
        internal JObject ToJSON() => new() {
            ["hash"] = Hash, ["roundSha512"] = RoundSha512, ["targets"] = new JArray(Targets.Select(t => t.ToJSON())),
            ["votes"] = new JArray(Votes.Select(v => v.ToJSON())), ["holders"] = new JArray(Holders), ["lower"] = Lower,
            ["upper"] = Upper, ["status"] = Status, ["reason"] = Reason
        };
    }

    internal sealed record Evidence(JObject TimePolicy, String TimePolicySha256, IReadOnlyList<RoundAssessment> TimeRounds);

    private static String Hash256(Byte[] value) => Convert.ToHexStringLower(SHA256.HashData(value));

    private static AssessedVote Assess(Vote vote, PolicyTimeline timeline, String hash, Int64 until)
    {
        var start = vote.IssuedAt - vote.UncertaintyMs;
        var earliest = timeline.Assess(vote.Algorithm, vote.KeyId, start);
        var protectedUntil = timeline.Assess(vote.Algorithm, vote.KeyId, until);
        var hashAtIssue = timeline.AlgorithmAt(hash, start);
        var hashAtHandover = timeline.AlgorithmAt(hash, until);
        var cmsAtIssue = vote.Format == "rfc3161" ? timeline.AlgorithmAt("SHA-256", start) : null;
        var cmsAtHandover = vote.Format == "rfc3161" ? timeline.AlgorithmAt("SHA-256", until) : null;
        String?[] algorithms = [earliest.Algorithm, protectedUntil.Algorithm, hashAtIssue, hashAtHandover, cmsAtIssue, cmsAtHandover];
        String[] keys = [earliest.Key, protectedUntil.Key];
        var status = algorithms.Contains("forbidden") || keys.Any(k => k is "revoked" or "expired" or "notYetValid") ? "broken"
                   : algorithms.Contains("unknown") || keys.Any(k => k != "valid") ? "unproven"
                   : algorithms.Contains("deprecated") ? "renewalRequired" : "preserved";
        return new(vote, earliest, protectedUntil, hashAtIssue, hashAtHandover, cmsAtIssue, cmsAtHandover, status);
    }

    private static String[] Count(IEnumerable<AssessedVote> votes)
        => votes.Select(v => v.Vote.Holder).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();

    private static RoundAssessment AssessRound(TimeRounds.Round round, List<Vote> input, PolicyTimeline timeline, Int32 required,
                                               Int64 maxUncertainty, Int64 now, RoundAssessment? next)
    {
        var request = round.Request;
        var votes = input.Select(v => Assess(v, timeline, request.Hash, next?.Upper ?? now)).ToArray();
        var eligible = votes.Where(v => v.Status is "preserved" or "renewalRequired").ToArray();
        var holders = Count(eligible);
        var considered = holders.Length >= required ? eligible : votes;
        var starts = considered.Select(v => v.Vote.IssuedAt - v.Vote.UncertaintyMs).ToArray();
        var ends = considered.Select(v => v.Vote.IssuedAt + v.Vote.UncertaintyMs).ToArray();
        // Intersection tests consistency only. Use the outer envelope for the
        // existence bound and handover, even when intervals overlap by just 1 ms.
        var lower = starts.Min();
        var upper = ends.Max();
        RoundAssessment Result(String status, String reason)
            => new(request.Hash, Convert.ToHexStringLower(SHA512.HashData(round.Raw)), request.Targets, votes, holders, lower, upper, status, reason);
        if (considered.Any(v => v.Vote.UncertaintyMs > maxUncertainty)) return Result("unproven", "EXCESSIVE_UNCERTAINTY");
        if (considered.Any(v => v.Vote.IssuedAt > now)) return Result("broken", "FUTURE_TIME");
        if (starts.Max() > ends.Min()) return Result("broken", "TIME_CONFLICT");
        if (next is not null && upper >= next.Lower) return Result("broken", "ROUND_ORDER");
        // Stamped before now, but its uncertainty has not passed yet: too fresh to prove anything, not wrong.
        if (upper > now) return Result("unproven", "NOT_YET_SETTLED");
        if (Count(votes).Length < required) return Result("unproven", "INSUFFICIENT_HOLDERS");
        if (Count(votes.Where(v => v.Status != "broken")).Length < required) return Result("broken", "PROTECTION_GAP");
        if (holders.Length < required) return Result("unproven", "INCOMPLETE_HISTORY");
        return Result(Count(eligible.Where(v => v.Status == "preserved")).Length < required ? "renewalRequired" : "preserved", "QUORUM_MET");
    }

    private static (JObject TimePolicy, Dictionary<String, COSEKey> Keys, Dictionary<String, TimeAuthorityPin> Pins)
        AuthorityPins(TimeQuorumPolicy quorum, IReadOnlyList<COSEKey> timeAuthorities, IEnumerable<COSEKey> producers)
    {
        if (quorum.Authorities is null || quorum.Required is < 1 or > 32 || !PolicyTimeline.Instant(quorum.MaxUncertaintyMs) ||
            quorum.MaxUncertaintyMs > 86400000 || quorum.Authorities.Count > 256) throw new ArgumentException("Invalid time quorum policy");
        var keys = new Dictionary<String, COSEKey>(StringComparer.Ordinal);
        foreach (var key in timeAuthorities) keys[EvidenceCose.KeyId(key)] = key;
        var pins = new Dictionary<String, TimeAuthorityPin>(StringComparer.Ordinal);
        var fingerprints = producers.Select(key => Hash256(EvidenceCose.PublicKeyBytes(key))).ToHashSet(StringComparer.Ordinal);
        var records = new JArray();
        var holders = new HashSet<String>(StringComparer.Ordinal);
        foreach (var pin in quorum.Authorities)
        {
            if (pin?.Holder is not { } holder || holder.Trim().Length == 0 || holder != holder.Trim() || holder.Length > 256 ||
                pin.KeyId is null || pins.ContainsKey(pin.KeyId))
                throw new ArgumentException("Invalid or ambiguous time authority");
            keys.TryGetValue(pin.KeyId, out var key);
            String fingerprint;
            if (pin.Certificate is not null)
            {
                if (key is not null || String.IsNullOrEmpty(pin.PolicyOid) || RFC3161.KeyId(pin.Certificate) != pin.KeyId)
                    throw new ArgumentException("Invalid TSA certificate pin");
                fingerprint = Hash256(RFC3161.TSAPublicKey(pin.Certificate));
            }
            else
            {
                if (key is null || pin.PolicyOid is not null) throw new ArgumentException("Missing pinned COSE time key");
                fingerprint = Hash256(EvidenceCose.PublicKeyBytes(key));
            }
            if (!fingerprints.Add(fingerprint)) throw new ArgumentException("Repeated or non-independent time key");
            pins.Add(pin.KeyId, pin with { Certificate = pin.Certificate?.ToArray() });
            holders.Add(holder);
            records.Add(new JObject { ["keyId"] = pin.KeyId, ["holder"] = holder,
                ["certificateSha256"] = pin.Certificate is null ? null : Hash256(pin.Certificate), ["policyOid"] = pin.PolicyOid });
        }
        if (holders.Count < quorum.Required) throw new ArgumentException("Unreachable time quorum");
        return (new JObject { ["required"] = quorum.Required, ["maxUncertaintyMs"] = quorum.MaxUncertaintyMs, ["authorities"] = records },
                keys, pins);
    }

    internal static Evidence VerifyRounds(TimeRounds.Archive archive, PolicyTimeline timeline, TimeQuorumPolicy quorum,
                                          IReadOnlyList<COSEKey> timeAuthorities, Int64 now, IEnumerable<COSEKey> producers)
    {
        var (timePolicy, keys, pins) = AuthorityPins(quorum, timeAuthorities, producers);
        var rounds = new List<RoundAssessment>();
        // Work backwards. The next independently evidenced upper bound is the
        // last instant through which this round must still protect the archive.
        foreach (var round in archive.Rounds.AsEnumerable().Reverse())
        {
            var votes = new List<Vote>();
            foreach (var token in round.Tokens)
            {
                if (!pins.TryGetValue(token.KeyId, out var pin)) throw new InvalidDataException("Unknown time authority");
                var sha512 = Convert.ToHexStringLower(SHA512.HashData(token.Bytes));
                if (token.Format == "rfc3161")
                {
                    if (pin.Certificate is null || pin.PolicyOid is null) throw new InvalidDataException("Unpinned TSA");
                    var stamp = RFC3161.VerifyToken(token.Bytes, TimeRounds.RequestBytes(round.Request), pin.Certificate, pin.PolicyOid);
                    if (stamp.Hash != round.Request.Hash) throw new InvalidDataException("Wrong TSA digest");
                    votes.Add(new(token.Format, token.KeyId, pin.Holder, stamp.Algorithm, sha512, stamp.Serial, stamp.IssuedAt, stamp.UncertaintyMs));
                }
                else
                {
                    if (!keys.TryGetValue(token.KeyId, out var key)) throw new InvalidDataException("Missing COSE key");
                    var (issuedAt, uncertainty, algorithm) = TimeRounds.VerifyCOSE(round.Request, token, key);
                    votes.Add(new(token.Format, token.KeyId, pin.Holder, algorithm, sha512, null, issuedAt, uncertainty));
                }
            }
            rounds.Insert(0, AssessRound(round, votes, timeline, quorum.Required, quorum.MaxUncertaintyMs, now, rounds.FirstOrDefault()));
        }
        return new(timePolicy, Hash256(CanonicalJSON.ToUTF8Bytes(timePolicy)), rounds);
    }

    internal static JArray Decisions(IReadOnlyList<RoundAssessment> rounds, String preservation, JObject replay)
    {
        var times = new Dictionary<String, Int64?>(StringComparer.Ordinal);
        foreach (var row in replay["signatures"]!)
            times["/sessions/" + (Int64)row["session"]! + (String)row["path"]!] = (Int64?)row["atEvent"]?["at"];
        foreach (var row in replay["measurements"]!)
            times[(String)row["pointer"]!] = (Int64?)row["atMeasurement"]?["at"];
        var valid = TimeRounds.TargetsOf(replay).Select(t => t.Key).ToHashSet(StringComparer.Ordinal);
        var decisions = new JArray();
        var supported = preservation is "preserved" or "renewalRequired";
        for (var i = 0; i < rounds.Count; i++)
        {
            var round = rounds[i];
            var pointer = "/timeRounds/" + i;
            decisions.Add(new JObject { ["ruleId"] = "Time.Quorum", ["ruleVersion"] = 1, ["evidence"] = pointer,
                                        ["result"] = round.Status, ["reason"] = round.Reason });
            for (var j = 0; j < round.Targets.Count; j++)
            {
                var target = round.Targets[j];
                if (!valid.Contains(target.Key)) throw new InvalidDataException("Unknown or substituted time target");
                var claimedAt = times.GetValueOrDefault("/sessions/" + target.Session + target.Path);
                var conflict = supported && claimedAt is { } claimed && claimed > rounds[0].Upper;
                decisions.Add(new JObject { ["ruleId"] = "Time.Target", ["ruleVersion"] = 1, ["evidence"] = pointer + "/targets/" + j,
                    ["claimedAt"] = claimedAt,
                    ["result"] = conflict ? "chronologyConflict" : supported ? "supported" : "unproven",
                    ["reason"] = conflict ? "EVENT_AFTER_PROOF" : supported ? "REPLAY_MATCH" : "NO_CONTINUITY" });
            }
        }
        decisions.Add(new JObject { ["ruleId"] = "Time.Continuity", ["ruleVersion"] = 1, ["evidence"] = "/preservation",
            ["result"] = preservation, ["reason"] = rounds.Count == 0 ? "NO_QUORUM_PROOF" : supported ? "CONTINUOUS" : "NO_CONTINUITY" });
        return decisions;
    }
}
