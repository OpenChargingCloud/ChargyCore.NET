using System.Text;
using System.Text.Json;
using System.Globalization;
using Newtonsoft.Json.Linq;
using cloud.charging.open.chargy.Formats.OCMF;
using static cloud.charging.open.chargy.Audit.AuditEncoding;

namespace cloud.charging.open.chargy.Audit;

/// <summary>Externally approved meter association. Select direct bindings or a pinned historical PTB verifier.</summary>
public sealed record MeterTrustPolicy(MeterKeyAssociation Association, DateTimeOffset EvaluatedAt,
    IReadOnlyList<MeterKeyBinding>? Bindings = null, PublicationPolicy? Verifier = null, Int32 MinimumOperators = 1)
{
    private const String Historical = "historical-attestation";
    private const String Current = "current-snapshot";
    private const String WWCPVerifier = "wwcp-poi/v1";
    private const String EvidenceContext = "https://open.charging.cloud/contexts/chargy/poiEvidence/v1";
    private const String ProofContext = "https://open.charging.cloud/contexts/wwcp/historicalMeterEvidence/v1";
    private String Kind => Association == MeterKeyAssociation.CurrentSnapshot ? Current : Historical;
    private static Int64 Ms(DateTimeOffset t) => t.ToUnixTimeMilliseconds();

    internal MeterTrustPolicy Snapshot()
    {
        if (!Enum.IsDefined(Association) || Ms(EvaluatedAt) < 0 || MinimumOperators < 1 ||
            (Verifier is null) == (Bindings is null) || (Verifier is not null && Kind != Historical))
            throw new ArgumentException("Choose direct bindings or a historical proof verifier");
        if (PortableVerifier is not null)
        {
            var canonical = HistoricalWWCP(ChargyLib.ParseJSONWithoutDuplicateKeys(PortableVerifier), EvaluatedAt).Verifier!;
            if (Verifier is null || !JToken.DeepEquals(EV.MeasurementUncertainty.Json(Verifier), EV.MeasurementUncertainty.Json(canonical)))
                throw new ArgumentException("Modified WWCP verifier");
        }
        foreach (var b in Bindings ?? [])
        {
            var e = b.Evidence;
            String[] ids = [e.RoamingNetworkId,e.RoamingNetworkOperatorId,e.CommitId,e.TreeRoot,e.KeyStatementDigest,
                            b.EVSEId,b.MeterId,b.MeterSerialNumber,b.ChargingStationId,b.Key.Id];
            if (e.Association != Association || ids.Any(id => String.IsNullOrWhiteSpace(id) || id != id.Trim()) ||
                Ms(e.VerifiedAt) < 0 || Ms(e.ValidUntil) < 0 || (Kind == Historical && e.MeasurementTimes is not { Count: > 0 }) ||
                (e.AttestationValidUntil is { } until && Ms(until) < 0))
                throw new ArgumentException("Malformed meter binding");
        }
        return this with {
            Bindings = Bindings?.Select(b => b with {
                Key = b.Key with { Encodings = b.Key.Encodings.ToArray() },
                Evidence = b.Evidence with { MeasurementTimes = b.Evidence.MeasurementTimes?.ToArray() }
            }).ToArray(),
            Verifier = Verifier is null ? null : Verifier with {
                IdentityKeyIds = Verifier.IdentityKeyIds.ToArray(), Witnesses = Verifier.Witnesses.ToArray()
            }
        };
    }

    private JObject Evidence(MeterKeyBindingEvidence e) => new() {
        ["association"] = Kind, ["verifiedAt"] = Ms(e.VerifiedAt), ["validUntil"] = Ms(e.ValidUntil),
        ["roamingNetworkId"] = e.RoamingNetworkId, ["roamingNetworkOperatorId"] = e.RoamingNetworkOperatorId,
        ["commitId"] = e.CommitId, ["revision"] = checked((Int64)e.Revision), ["treeRoot"] = e.TreeRoot,
        ["keyStatementDigest"] = e.KeyStatementDigest
    };

    private JObject Binding(MeterKeyBinding b)
    {
        var e = Evidence(b.Evidence);
        if (b.Evidence.MeasurementTimes is { } times) e["measurementTimes"] = new JArray(times.Select(Ms));
        if (b.Evidence.HistoricalStatementDigest is { } digest) e["historicalStatementDigest"] = digest;
        if (b.Evidence.AttestationValidUntil is { } until) e["attestationValidUntil"] = Ms(until);
        return new JObject {
            ["evseId"] = b.EVSEId, ["meterSerialNumber"] = b.MeterSerialNumber, ["chargingStationId"] = b.ChargingStationId,
            ["meterId"] = b.MeterId, ["key"] = EV.MeasurementUncertainty.Json(b.Key), ["evidence"] = e
        };
    }

    private string? PortableVerifier { get; init; }

    /// <summary>Local WWCP historical verifier. Verify an operator-signed checkpoint and optional witness quorum.
    /// No authorizations are obtained from the supplied charging record.</summary>
    public static MeterTrustPolicy HistoricalWWCP(JObject configuration, DateTimeOffset evaluatedAt)
    {
        var policy = ChargyLib.ParseJSONWithoutDuplicateKeys(Encoding.UTF8.GetString(Json(configuration)));
        if (policy.Properties().Any(p => p.Name is not ("trustAnchor" or "trustedIdentityKeyIds" or "historical" or "keyAlgorithm")) ||
            policy["trustAnchor"]?.Type != JTokenType.String || policy["trustedIdentityKeyIds"] is not JArray { Count: > 0 } ids ||
            ids.Any(i => i.Type != JTokenType.String || string.IsNullOrWhiteSpace((string?)i)) ||
            policy["keyAlgorithm"] is { Type: not JTokenType.String })
            throw new ArgumentException("Unsupported or incomplete WWCP policy");
        var history = policy["historical"] as JObject;
        if (policy.ContainsKey("historical") && (history is null ||
            history.Properties().Any(p => p.Name is not ("requirePublication" or "requiredWitnesses" or "trustedWitnessesJSON")) ||
            history["requirePublication"]?.Type != JTokenType.Boolean || !(bool)history["requirePublication"]! ||
            history["requiredWitnesses"] is { Type: not JTokenType.Integer }))
            throw new ArgumentException("Unsupported WWCP publication rules");
        var count = (int?)history?["requiredWitnesses"] ?? 0;
        var list = ChargyLib.ParseJSONWithoutDuplicateKeys("{\"items\":" + ((string?)history?["trustedWitnessesJSON"] ?? "[]") + "}");
        if (list.Count != 1 || list["items"] is not JArray entries || count < 0 || count > entries.Count)
            throw new ArgumentException("Invalid WWCP witness quorum");
        var witnesses = entries.Select(w => {
            var key = w["key"]!;
            return new CheckpointWitness((string)w["witness"]!, (string)key["@id"]!, (string)key["key"]!,
                key["notBefore"]!.ToObject<DateTimeOffset>(), key["notAfter"]!.ToObject<DateTimeOffset>());
        }).ToArray();
        var publication = new PublicationPolicy((string)policy["trustAnchor"]!, ids.ToObject<string[]>()!,
            "", "", count, witnesses);
        return new MeterTrustPolicy(MeterKeyAssociation.HistoricalAttestation, evaluatedAt, Verifier: publication) {
            PortableVerifier = Encoding.UTF8.GetString(Json(policy))
        };
    }

    private String VerifierHash
    {
        get
        {
            if (PortableVerifier is not null)
                return Digest(Json(new JObject { ["verifier"] = WWCPVerifier,
                    ["policy"] = ChargyLib.ParseJSONWithoutDuplicateKeys(PortableVerifier) }));
            // Convert witness dates to their wire strings before canonicalization.
            var pins = EV.MeasurementUncertainty.Json(Verifier!).ToString(Newtonsoft.Json.Formatting.None);
            return Digest(Json(ChargyLib.ParseJSON(pins)));
        }
    }

    /// <summary>
    /// The policy exactly as ChargyCore.TS received it, when read by <see cref="FromJSON"/>. Archived and hashed
    /// unchanged, as upstream archives and hashes the caller's policy object, fields this port does not model included.
    /// </summary>
    internal JObject? Archived { get; init; }

    /// <summary>
    /// Read a ChargyCore.TS <c>IMeterKeyTrustPolicy</c> with direct bindings, e.g. a fixture, or the archived form of a policy
    /// in an evidence package, which may also hold one WWCP verifier. Revocation lists have no counterpart in this port
    /// and are refused, as is any other proof verifier.
    /// </summary>
    public static MeterTrustPolicy FromJSON(JObject policy)
    {
        static Exception Invalid(String message) => new ArgumentException(message);
        static MeterKeyAssociation Association(JToken? value) => (String?)value switch {
            Historical => MeterKeyAssociation.HistoricalAttestation,
            Current => MeterKeyAssociation.CurrentSnapshot,
            _ => throw Invalid("Invalid meter-key evaluation time, association or quorum")
        };
        static Int64 Instant(JToken? value, String message)
            => value?.Type == JTokenType.Integer && (Int64)value is var t && PolicyTimeline.Instant(t) ? t : throw Invalid(message);
        if (policy["verifiers"] is { } verifiers)
        {
            if (verifiers is not JArray { Count: 1 } || verifiers[0] is not JObject { Count: 2 } archived || (String?)archived["verifier"] != WWCPVerifier ||
                archived["policy"] is not JObject configuration || policy.Properties().Any(p => p.Name is not ("association" or "evaluatedAt" or "verifiers")) ||
                (String?)policy["association"] != Historical)
                throw new NotSupportedException("This port reads no other meter-key proof verifier from JSON than one archived WWCP verifier");
            return HistoricalWWCP(configuration, DateTimeOffset.FromUnixTimeMilliseconds(
                       Instant(policy["evaluatedAt"], "Invalid meter-key evaluation time, association or quorum"))).Snapshot();
        }
        if (policy["revocations"] is JArray { Count: > 0 }) throw new NotSupportedException("Meter-key revocations have no counterpart in this port");
        var association = Association(policy["association"]);
        var evaluatedAt = Instant(policy["evaluatedAt"], "Invalid meter-key evaluation time, association or quorum");
        var minimum = policy["minimumOperators"];
        if (minimum is not null && (minimum.Type != JTokenType.Integer || (Int64)minimum < 1 || (Int64)minimum > Int32.MaxValue))
            throw Invalid("Invalid meter-key evaluation time, association or quorum");
        const String binding = "Invalid meter-key binding or mismatched association";
        static String Text(JToken? value) => value?.Type == JTokenType.String ? (String)value! : throw Invalid(binding);
        var bindings = (policy["bindings"] as JArray ?? throw Invalid(binding)).Select(entry => {
            var key = entry["key"] ?? throw Invalid(binding);
            var e = entry["evidence"] ?? throw Invalid(binding);
            if (Association(e["association"]) != association || e["revision"]?.Type != JTokenType.Integer || (Int64)e["revision"]! < 0)
                throw Invalid(binding);
            var attestationValidUntil = e["attestationValidUntil"] is { } until ? Instant(until, binding) : (Int64?)null;
            var times = e["measurementTimes"] is JArray list ? list.Select(t => DateTimeOffset.FromUnixTimeMilliseconds(Instant(t, binding))).ToArray() : null;
            var digest = e["historicalStatementDigest"];
            return new MeterKeyBinding(Text(entry["evseId"]), Text(entry["chargingStationId"]), Text(entry["meterId"]), Text(entry["meterSerialNumber"]),
                new AuthorizedMeterKey(Text(key["id"]), Text(key["idScheme"]), Text(key["canonicalId"]), Text(key["value"]),
                    (key["encodings"] as JArray ?? throw Invalid(binding)).Select(Text).ToArray(), Text(key["algorithm"])),
                new MeterKeyBindingEvidence(DateTimeOffset.FromUnixTimeMilliseconds(Instant(e["verifiedAt"], binding)),
                    DateTimeOffset.FromUnixTimeMilliseconds(Instant(e["validUntil"], binding)), association,
                    Text(e["roamingNetworkId"]), Text(e["roamingNetworkOperatorId"]), Text(e["commitId"]), (UInt64)(Int64)e["revision"]!,
                    Text(e["treeRoot"]), Text(e["keyStatementDigest"]), times,
                    digest is null || digest.Type == JTokenType.Null ? null : Text(digest),
                    attestationValidUntil is null ? null : DateTimeOffset.FromUnixTimeMilliseconds(attestationValidUntil.Value)));
        }).ToArray();
        var result = new MeterTrustPolicy(association, DateTimeOffset.FromUnixTimeMilliseconds(evaluatedAt), bindings,
                                          MinimumOperators: minimum is null ? 1 : (Int32)minimum) {
            Archived = ChargyLib.ParseJSONWithoutDuplicateKeys(policy.ToString(Newtonsoft.Json.Formatting.None))
        };
        return result.Snapshot();
    }

    internal JObject Policy()
    {
        if (Archived is not null) return (JObject)Archived.DeepClone();
        var policy = new JObject { ["association"] = Kind, ["evaluatedAt"] = Ms(EvaluatedAt), ["minimumOperators"] = MinimumOperators };
        if (PortableVerifier is not null)
        {
            if (MinimumOperators == 1) policy.Remove("minimumOperators");
            policy["verifiers"] = new JArray(new JObject {
                ["supportedContexts"] = new JArray("https://open.charging.cloud/contexts/wwcp/roamingNetwork/proof/v1",ProofContext),
                ["policySha256"] = VerifierHash
            });
            return policy;
        }
        if (Bindings is not null) policy["bindings"] = new JArray(Bindings.Select(Binding));
        else policy["verifiers"] = new JArray(new JObject {
            ["supportedContexts"] = new JArray(ProofContext), ["policySha256"] = VerifierHash
        });
        return policy;
    }

    /// <summary>
    /// The archived form of this policy, as ChargyCore.TS writes it: a WWCP verifier is archived with its whole
    /// configuration, so that it can be restored, whereas <see cref="Policy"/> only names its digest.
    /// </summary>
    internal JObject ArchiveJSON()
    {
        var policy = Policy();
        if (PortableVerifier is not null)
            policy["verifiers"] = new JArray(new JObject {
                ["verifier"] = WWCPVerifier, ["policy"] = ChargyLib.ParseJSONWithoutDuplicateKeys(PortableVerifier)
            });
        return policy;
    }

    /// <summary>What a v7 report fingerprints as the trust anchors of this policy.</summary>
    internal IEnumerable<(String Kind, JToken Value)> Anchors()
    {
        if (Bindings is not null) return Policy()["bindings"]!.Select(b => ("meter-key", b["key"]!));
        if (PortableVerifier is null)
            throw new NotSupportedException("A v7 report requires a serializable WWCP verifier, see HistoricalWWCP");
        var verifier = ChargyLib.ParseJSONWithoutDuplicateKeys(PortableVerifier);
        return [("wwcp-root", verifier["trustAnchor"]!), .. verifier["trustedIdentityKeyIds"]!.Select(id => ("wwcp-identity", id))];
    }

    private JObject Source(MeterKeyBinding b, Int64[] covered)
    {
        var key = OCMFKeyProfiles.Resolve(b.Key.Algorithm,b.Key.Value,b.Key.Encodings);
        var source = Evidence(b.Evidence);
        source.Remove("association");
        source["historicalStatementDigest"] = b.Evidence.HistoricalStatementDigest;
        source["attestationValidUntil"] = b.Evidence.AttestationValidUntil is { } until ? Ms(until) : null;
        source["chargingStationId"] = b.ChargingStationId;
        source["meterId"] = b.MeterId;
        source["keyId"] = b.Key.Id;
        source["spkiSha256"] = key is null ? null : Digest(Convert.FromHexString(key.Spki));
        source["revokedFrom"] = null;
        source["measurementTimes"] = new JArray(covered);
        return source;
    }

    private static String? Failure(JToken evidence, Int64[] times, JArray sources)
    {
        if (times.Length == 0) return "missing";
        if (times.Distinct().Count() != times.Length) return "ambiguous";
        var votes = times.ToDictionary(t => t,_ => new HashSet<String>());
        var now = (Int64)evidence["evaluatedAt"]!;
        var historical = (String?)evidence["association"] == Historical;
        foreach (var s in sources)
        {
            var op = (String)s["roamingNetworkOperatorId"]!;
            if (String.IsNullOrWhiteSpace(op) || (String?)s["spkiSha256"] is null) return "unsupported";
            if ((Int64)s["verifiedAt"]! > now || (Int64)s["validUntil"]! < now) return "evidence-expired";
            if ((String?)s["spkiSha256"] != (String?)sources[0]["spkiSha256"]) return "key-conflict";
            if (!s["measurementTimes"]!.Any()) return "missing";
            foreach (var time in s["measurementTimes"]!.Values<Int64>())
            {
                if ((Int64?)s["revokedFrom"] is { } revoked && (historical ? time : now) >= revoked) return "revoked";
                if (historical && (Int64?)s["attestationValidUntil"] is { } until && time > until) return "evidence-expired";
                if (!votes.TryGetValue(time,out var voters)) return "record-conflict";
                if (!voters.Add(op)) return "ambiguous";
            }
        }
        return votes.Values.Any(v => v.Count == 0) ? "missing" :
               votes.Values.Any(v => v.Count < (Int32)evidence["minimumOperators"]!) ? "insufficient-quorum" : null;
    }

    private static String? Member(JsonElement json, String name)
        => json.TryGetProperty(name,out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private MeterKeyBinding[] Resolve(RecordOriginal? original, JArray proofs, ISet<String> used)
    {
        if (Bindings is not null) return Bindings.ToArray();
        if (original is null) return [];
        used.Add(VerifierSource.PublishedMeterEvidence);
        used.Add(VerifierSource.TrustAnchor);
        var bytes = original.GetBytes();
        var portable = PortableVerifier is null ? null : ChargyLib.ParseJSONWithoutDuplicateKeys(PortableVerifier);
        var result = PublishedMeterEvidence.VerifyPublication(bytes,Verifier!,EvaluatedAt,portable is not null,(string?)portable?["keyAlgorithm"]);
        var binding = result.Binding;
        var check = new JObject {
            ["location"] = "record", ["context"] = null, ["evidenceSha256"] = null, ["verifierPolicySha256"] = null,
            ["status"] = "invalid", ["reason"] = result.Reason, ["commitIds"] = new JArray(), ["publications"] = new JArray()
        };
        var ofThisSession = true;
        try
        {
            using var json = JsonDocument.Parse(bytes);
            if (json.RootElement.ValueKind != JsonValueKind.Object || !json.RootElement.TryGetProperty("poiEvidence",out var wrapper))
                return [];
            if (wrapper.ValueKind == JsonValueKind.Object && wrapper.TryGetProperty("historicalEvidence",out var proof))
            {
                check["evidenceSha256"] = Digest(Encoding.UTF8.GetBytes(proof.GetRawText()));
                if (proof.ValueKind == JsonValueKind.Object && proof.TryGetProperty("@context",out var context) &&
                    context.ValueKind == JsonValueKind.String) check["context"] = context.GetString();
                // The proof covers the EVSE and the times. Which session it was added for is what the envelope says.
                ofThisSession = !wrapper.TryGetProperty("sessionId",out _) ||
                                original.Sessions.Count != 1 || Member(wrapper,"sessionId") == original.Sessions[0].Id;
            }
            // Evidence without a historical proof, e.g. only the current one of the charging station,
            // offers nothing to check: the key is then "missing", as it is for ChargyCore.TS.
            else if (wrapper.ValueKind == JsonValueKind.Object &&
                     original.Sessions.Count == 1 &&
                     Member(wrapper,"@context") == EvidenceContext &&
                     Member(wrapper,"EVSEId") is { } evse && evse == original.Sessions[0].EVSEId &&
                     (!wrapper.TryGetProperty("sessionId",out _) || Member(wrapper,"sessionId") == original.Sessions[0].Id) &&
                     (!wrapper.TryGetProperty("roamingNetworkId",out var network) || network.ValueKind == JsonValueKind.String))
                return [];
        }
        catch (JsonException) { return []; }
        proofs.Add(check);
        if ((String?)check["context"] != ProofContext)
        {
            check["status"] = "unsupported";
            check["reason"] = "unsupported-context";
            return [];
        }
        check["verifierPolicySha256"] = VerifierHash;
        if (binding is null) return [];
        if (original.Sessions.Count != 1) { check["reason"] = "ambiguous-session"; return []; }
        if (!ofThisSession) { check["reason"] = "wrapper-mismatch"; return []; }
        check["status"] = "verified";
        ReplayFacts.CarryCheckpointReader(result, check);
        check["reason"] = null;
        check["commitIds"] = new JArray(binding.Evidence.CommitId);
        check["publications"] = new JArray(new JObject {
            ["commitId"] = binding.Evidence.CommitId, ["checkpointId"] = result.Hashes["checkpoint"],
            ["publication"] = result.Witnesses.Count > 0 ? "witnessed-checkpoint" : "rno-checkpoint",
            ["witnessedBy"] = new JArray(result.Witnesses)
        });
        return [binding];
    }

    internal void Apply(ChargingSession session, JObject dimensions, RecordOriginal? original)
    {
        session.VerifiedBy.Add(VerifierSource.MeterTrust);
        // A measurement that names no meter, or that could not be read at all, is one of no known meter.
        var meters = session.Measurements.Select(m => m.SourceJSON?["energyMeterId"] is null && m.SourceJSON is not null ? null : m.EnergyMeterId).Distinct().ToArray();
        var meter = meters.Length == 1 && (session.SourceJSON?["measurements"] is not JArray stated || stated.Count == session.Measurements.Count) ? meters[0] : null;
        var documents = new JArray();
        var evidence = new JObject {
            ["association"] = Kind, ["evaluatedAt"] = Ms(EvaluatedAt), ["minimumOperators"] = MinimumOperators,
            ["evseId"] = session.EVSEId, ["meterSerialNumber"] = meter, ["documents"] = documents
        };
        dimensions["keyEvidence"] = evidence;
        var proofs = new JArray();
        if (Verifier is not null) dimensions["proofChecks"] = proofs;
        var bindings = Resolve(original,proofs,session.VerifiedBy).Where(b => b.EVSEId == session.EVSEId && b.MeterSerialNumber == meter).ToArray();
        session.VerifiedBy.Add(VerifierSource.MeterKeys);
        var readings = MeterKeyVerification.ReadingsOf(session);
        if (session.JSONLDContext is not [ OCMFFormat.SessionContext ] || meter is null || readings.Any(r => r.Raw is null || r.Instant is null))
        {
            dimensions["keyTrust"] = Summary(evidence,proofs);
            return;
        }
        foreach (var group in readings.GroupBy(r => r.Raw!))
        {
            var instants = group.Select(r => r.Instant!.Value).Distinct().ToArray();
            var times = instants.Select(Ms).ToArray();
            var sources = new JArray();
            MeterKeyBinding? selected = null;
            foreach (var b in bindings)
            {
                var covered = instants.Where(t => Kind == Current || b.Evidence.MeasurementTimes?.Contains(t) == true).Select(Ms).ToArray();
                if (covered.Length == 0) continue;
                sources.Add(Source(b,covered));
                selected ??= b;
            }
            var status = (String?)dimensions["publicKey"] == "conflict" ? "key-conflict" : Failure(evidence,times,sources);
            Boolean? valid = null;
            if (status is null && selected is not null)
            {
                var binding = selected with { Evidence = selected.Evidence with { MeasurementTimes = instants } };
                var result = MeterKeyVerification.Verify(session.EVSEId,group.ToArray(),binding,() => EvaluatedAt,I18NDictionary.Default(),default);
                status = result.Status switch {
                    MeterKeyVerificationStatus.Verified => Kind == Current ? "current-only" : "verified",
                    MeterKeyVerificationStatus.KeyConflict => "key-conflict",
                    MeterKeyVerificationStatus.IdentityConflict => "identity-conflict",
                    MeterKeyVerificationStatus.RecordConflict => "record-conflict",
                    MeterKeyVerificationStatus.InvalidSignature => "invalid-signature",
                    MeterKeyVerificationStatus.EvidenceExpired => "evidence-expired",
                    _ => "unsupported"
                };
                if (result.SignatureCount > 0) valid = result.SignaturesValid;
            }
            documents.Add(new JObject {
                ["documentSha256"] = Digest(Encoding.UTF8.GetBytes(group.Key)), ["measurementTimes"] = new JArray(times),
                ["status"] = status ?? "missing", ["signaturesValid"] = valid, ["sources"] = sources
            });
        }
        dimensions["keyTrust"] = Summary(evidence,proofs);
    }

    private static String Summary(JToken evidence,JArray? proofs)
    {
        if (proofs?.Any(p => (String?)p["status"] == "invalid") == true) return "invalid-evidence";
        if (proofs?.Any(p => (String?)p["status"] == "unsupported") == true) return "unsupported";
        var expected = (String?)evidence["association"] == Current ? "current-only" : "verified";
        var documents = evidence["documents"]!;
        if (!documents.Any()) return "unsupported";
        return documents.Select(d => (String?)d["status"]).FirstOrDefault(s => s != expected) ?? expected;
    }

    internal static void ValidateSession(JToken session)
    {
        var d = session["dimensions"]!;
        if (d["keyEvidence"] is not JObject evidence) return;
        var proofs = d["proofChecks"] as JArray;
        var commits = new HashSet<String>();
        var failed = false;
        foreach (var proof in proofs ?? new JArray())
        {
            var ids = proof["commitIds"]!.Values<String>().OfType<String>().ToArray();
            if ((String?)proof["status"] != "verified")
            {
                failed = true;
                if (String.IsNullOrEmpty((String?)proof["reason"]) || ids.Length != 0 || proof["publications"]!.Any())
                    throw new InvalidDataException("Unexpected rejected proof");
                continue;
            }
            if (String.IsNullOrEmpty((String?)proof["context"]) || (String?)proof["evidenceSha256"] is null ||
                (String?)proof["verifierPolicySha256"] is null || (String?)proof["reason"] is not null || ids.Length == 0)
                throw new InvalidDataException("Incomplete proof");
            commits.UnionWith(ids);
            foreach (var p in proof["publications"]!)
                if (!ids.Contains((String?)p["commitId"]) || ((String?)p["publication"] == "missing") != ((String?)p["checkpointId"] is null) ||
                    ((String?)p["publication"] == "witnessed-checkpoint") != p["witnessedBy"]!.Any())
                    throw new InvalidDataException("Invalid publication");
        }
        var summary = Summary(evidence,proofs);
        if (summary != (String?)d["keyTrust"] || (String?)session["evseId"] != (String?)evidence["evseId"])
            throw new InvalidDataException("Inconsistent key trust");
        var expected = (String?)evidence["association"] == Current ? "current-only" : "verified";
        var covered = new Dictionary<String,Int64[]>();
        foreach (var doc in evidence["documents"]!)
        {
            var times = doc["measurementTimes"]!.Values<Int64>().ToArray();
            var sources = (JArray)doc["sources"]!;
            if (!covered.TryAdd((String)doc["documentSha256"]!,times) ||
                (String?)session["context"] != "https://open.charging.cloud/contexts/SessionSignatureFormats/OCMFv1.0+json" ||
                (proofs is not null && sources.Any(s => failed || !commits.Contains((String)s["commitId"]!))))
                throw new InvalidDataException("Unexpected meter-key document");
            if ((String?)doc["status"] is "verified" or "current-only" &&
                ((String?)doc["status"] != expected || (Boolean?)doc["signaturesValid"] != true ||
                 (String?)d["publicKey"] == "conflict" || Failure(evidence,times,sources) is not null))
                throw new InvalidDataException("Incomplete authorization");
        }
        if (summary != expected) return;
        var meter = (String?)evidence["meterSerialNumber"];
        if (String.IsNullOrWhiteSpace((String?)session["evseId"]) || String.IsNullOrWhiteSpace(meter) ||
            (Int32)d["readings"]!["invalid"]! > 0 || !session["measurements"]!.Any(m => m["readings"]!.Any()))
            throw new InvalidDataException("Missing authorized measurement");
        foreach (var series in session["measurements"]!)
        {
            if ((String?)series["meterId"] != meter) throw new InvalidDataException("Meter mismatch");
            foreach (var r in series["readings"]!)
            {
                if (!DateTimeOffset.TryParse((String?)r["timestamp"],CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var t) ||
                    !covered.Values.Any(a => a.Contains(Ms(t))) || (r["ocmf"] is JObject o &&
                    (!covered.TryGetValue((String)o["documentSha256"]!,out var matches) || !matches.Contains(Ms(t)))))
                    throw new InvalidDataException("Missing authorized timestamp");
            }
        }
    }
}
