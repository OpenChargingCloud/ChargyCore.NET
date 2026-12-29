using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;
using org.GraphDefined.Vanaheimr.Illias;
using org.GraphDefined.Vanaheimr.MetrologicalCBOR;
using cloud.charging.open.chargy.Crypto;

namespace cloud.charging.open.chargy.Formats.OCMF;

/// <summary>One externally authorized checkpoint witness and its Ed25519 COSE key.</summary>
public sealed record CheckpointWitness(String Name, String KeyId, String Key, DateTimeOffset NotBefore, DateTimeOffset NotAfter);

/// <summary>Independent pins for the published historical proof. None are inferred from the PTB file.</summary>
public sealed record PublicationPolicy(String TrustAnchor, IReadOnlyList<String> IdentityKeyIds,
    String EffectiveTree, String CheckpointId, Int32 RequiredWitnesses, IReadOnlyList<CheckpointWitness> Witnesses);

/// <summary>Trace of a historical meter association and the separate mathematical verification.</summary>
public sealed record PublicationResult(String Status, String Reason, IReadOnlyDictionary<String,String> Hashes,
    IReadOnlyList<String> Witnesses, IReadOnlyList<VerificationResult> Signatures)
{
    /// <summary>Association established by this proof, restricted to this evaluation instant.</summary>
    public MeterKeyBinding? Binding { get; internal init; }
}

/// <summary>Offline verifier for single-version WWCP proofs with pinned checkpoint and Ed25519 operator keys.</summary>
public static class PublishedMeterEvidence
{
    private const String Prefix = "https://open.charging.cloud/contexts/wwcp/roamingNetwork/";
    private static String Hash(Byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static String Leaf(JToken json) => Hash([0, ..CanonicalJSON.ToUTF8Bytes(json)]);
    private static JObject Head(String hash, Int32 size = 1) => new() { ["@merkleRoot"] = hash, ["@size"] = size };
    private static JObject With(JObject source, String field, JToken? value = null)
    {
        var copy = (JObject) source.DeepClone();
        if (value is null) copy.Remove(field);
        else copy[field] = value;
        return copy;
    }
    private static void Require(Boolean condition, String reason)
    {
        if (!condition) throw new InvalidDataException(reason);
    }
    private static JObject Obj(JToken? value) => value as JObject ?? throw new InvalidDataException("object-required");
    private static String Text(JToken? value) => value?.Type == JTokenType.String && value.Value<String>() is { Length: > 0 } text
        ? text : throw new InvalidDataException("string-required");
    private static JArray Items(JToken? value) => value as JArray ?? throw new InvalidDataException("array-required");
    private static JObject One(JToken? value) => Items(value) is { Count: 1 } a ? Obj(a[0]) : throw new InvalidDataException("unsupported-cardinality");
    private static DateTimeOffset Time(JToken? value) => DateTimeOffset.ParseExact(Text(value), "yyyy-MM-dd'T'HH:mm:ss.fff'Z'",
        CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
    private static Boolean Current(JObject key, DateTimeOffset time) => Time(key["notBefore"]) <= time && time <= Time(key["notAfter"]);

    private static (String Network, Int32 Minimum, HashSet<String> Keys) Anchor(String input)
    {
        const String alphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:";
        Require(input.StartsWith("WWCP/TA-2:", StringComparison.Ordinal) && input.Length <= 16384, "anchor-format");
        var bytes = new List<Byte>();
        for (var i = 10; i < input.Length; i += 3)
        {
            var n = Math.Min(3, input.Length - i);
            var value = 0;
            for (var j = n - 1; j >= 0; j--)
            {
                var digit = alphabet.IndexOf(input[i + j]);
                Require(digit >= 0, "anchor-base45");
                value = value * 45 + digit;
            }
            Require(n == 3 ? value <= 65535 : n == 2 && value <= 255, "anchor-base45");
            if (n == 3) bytes.Add((Byte)(value >> 8));
            bytes.Add((Byte)(value & 255));
        }
        var anchor = CBORValue.Parse(bytes.ToArray()).AsMap().ToDictionary(p => p.Key.AsText(), p => p.Value);
        Require(anchor["@context"].AsText() == Prefix + "trustAnchor/v2", "anchor-context");
        var keys = anchor["keys"].AsArray().Select(k => Convert.ToHexStringLower(k.AsBytes())).ToHashSet();
        var minimum = anchor.TryGetValue("minConsensus", out var m) ? checked((Int32)m.AsInt64()) : 1;
        Require(minimum >= 1 && minimum <= keys.Count, "anchor-threshold");
        return (anchor["@id"].AsText(), minimum, keys);
    }

    private static Boolean Verify(JObject message, JObject signature, String cose, String id)
    {
        if (Text(signature["algorithm"]) != "Ed25519" || Text(signature["keyId"]) != id) return false;
        var key = Convert.FromBase64String(cose);
        return key.Length == 40 && key.AsSpan(0, 8).SequenceEqual(Convert.FromHexString("A301012006215820")) &&
               Hash(key) == id && SignatureSuites.Get("Ed25519").Verify(CanonicalJSON.ToUTF8Bytes(message),
                   Convert.FromBase64String(Text(signature["value"])), key.AsSpan(8));
    }

    private static JObject Message(JObject signature, String context)
        => With(With(signature, "value"), "@context", Prefix + context);

    private static Dictionary<String, JObject> OperatorKeys(JObject op, String network, HashSet<String> pins,
                                                            Int32 minimum, DateTimeOffset at)
    {
        var statement = Obj(op["keyStatement"]);
        Require(Text(statement["roamingNetworkId"]) == network && Text(statement["roamingNetworkOperatorId"]) == Text(op["@id"]) &&
                JToken.DeepEquals(statement["identityKeys"], op["identityKeys"]) &&
                (Int32)statement["minConsensus"]! == minimum && (Int32)op["minConsensus"]! == minimum &&
                Time(statement["signedAt"]) <= at && at <= Time(statement["validUntil"]), "statement-binding");
        var identities = Items(op["identityKeys"]).Select(Obj).ToDictionary(k => Text(k["@id"]));
        var holders = new HashSet<String>();
        foreach (var sig in Items(statement["signatures"]).Select(Obj))
        {
            var id = Text(sig["keyId"]);
            Require(pins.Contains(id), "untrusted-identity");
            var key = identities[id];
            var content = With(With(statement, "signatures"), "@context", Prefix + "keyStatement/v3");
            content["algorithm"] = Text(sig["algorithm"]);
            content["keyId"] = id;
            Require(Current(key, Time(statement["signedAt"])) && Current(key, at) && Verify(content, sig, Text(key["key"]), id),
                    "statement-signature");
            holders.Add(Text(key["holder"]));
        }
        Require(holders.Count >= minimum, "identity-quorum");
        var result = new Dictionary<String, JObject>();
        foreach (var certificate in Items(op["signingKeyCertificates"]).Select(Obj))
        {
            var id = Text(certificate["keyId"]);
            var identity = identities[id];
            var signing = Obj(certificate["signingKey"]);
            var issued = Time(certificate["signedAt"]);
            Require(pins.Contains(id) && issued <= at && Current(identity, issued) && Current(signing, at) &&
                    Text(certificate["roamingNetworkOperatorId"]) == Text(op["@id"]) &&
                    Text(identity["holder"]) == Text(signing["holder"]) &&
                    Verify(Message(certificate, "signingKeyCertificate/v2"), certificate, Text(identity["key"]), id),
                    "signing-certificate");
            result.Add(Text(signing["@id"]), signing);
        }
        return result;
    }

    private static String PathHash(String leaf, JObject path)
    {
        var index = (Int32)path["@index"]!;
        var last = (Int32)path["@size"]! - 1;
        Require(index >= 0 && index <= last, "path-index");
        foreach (var sibling in Items(path["@auditPath"]))
        {
            var hash = Text(sibling);
            Require(last > 0 && hash.Length == 64, "path-size");
            var left = (index & 1) != 0 || index == last;
            leaf = Hash(Convert.FromHexString("01" + (left ? hash + leaf : leaf + hash)));
            if (left)
                while (index > 0 && (index & 1) == 0) { index >>= 1; last >>= 1; }
            index >>= 1;
            last >>= 1;
        }
        Require(last == 0, "path-incomplete");
        return leaf;
    }

    /// <summary>Reparse original PTB bytes, recompute paths and check the external pins at the supplied time.</summary>
    public static PublicationResult Evaluate(ReadOnlyMemory<Byte> original, PublicationPolicy policy, DateTimeOffset evaluatedAt)
        => VerifyPublication(original, policy, evaluatedAt, false, null);

    // In the portable WWCP profile the authenticated checkpoint commits to the tree.
    // The existing native API additionally requires the caller's exact checkpoint and tree.
    internal static PublicationResult VerifyPublication(ReadOnlyMemory<Byte> original, PublicationPolicy policy,
        DateTimeOffset evaluatedAt, bool signedCheckpoint, string? keyAlgorithm)
    {
        var hashes = new Dictionary<String,String>();
        var witnesses = new HashSet<String>();
        var signatures = new List<VerificationResult>();
        PublicationResult Result(String status, String reason) => new(status, reason, hashes, witnesses.Order().ToArray(), signatures);
        try
        {
            Require(original.Length <= 16 * 1024 * 1024, "input-limit");
            var data = ChargyLib.ParseJSONWithoutDuplicateKeys(new UTF8Encoding(false, true).GetString(original.Span));
            var evidence = Obj(data["poiEvidence"]);
            Require(Text(evidence["@context"]) == "https://open.charging.cloud/contexts/chargy/poiEvidence/v1", "evidence-context");
            var history = Obj(evidence["historicalEvidence"]);
            var version = One(history["versions"]);
            var proof = Obj(version["chargingStationProof"]);
            var network = Obj(proof["roamingNetwork"]);
            var stationOperator = One(network["chargingStationOperators"]);
            var pool = One(stationOperator["chargingPools"]);
            var stations = Obj(pool["chargingStations"]);
            var entry = One(stations["@leaves"]);
            var station = Obj(entry["@entity"]);
            var evse = One(station["EVSEs"]);
            var meter = Obj(evse["energyMeter"]);
            var key = One(meter["publicKeys"]);
            var keyText = Text(data["publicKey"]);
            var id = Text(evse["@id"]);
            Require(Text(data["format"]) == "ptb" && Text(history["@context"]) == "https://open.charging.cloud/contexts/wwcp/historicalMeterEvidence/v1" &&
                    Text(proof["@context"]) == Prefix + "proof/v1" && Text(proof["hashAlgorithm"]) == "sha256", "proof-profile");
            Require(Text(data["chargeboxIdentifier"]) == id && Text(history["EVSEId"]) == id && Text(evidence["EVSEId"]) == id, "evse");
            hashes["spki"] = Hash(Convert.FromBase64String(keyText));
            Require(Text(key["key"]) == keyText && Text(key["@id"]) == hashes["spki"] &&
                    Text(meter["role"]) == "evse" && Items(meter["signatureMethods"]).Values<String>().Contains("OCMF"), "meter-key");
            var times = new List<DateTimeOffset>();
            var validator = new OCMFSignatureValidator(I18NDictionary.Default());
            foreach (var field in new[] { "ocmfBegin", "ocmfEnd" })
            {
                var raw = Text(data[field]);
                var doc = new OCMFDocumentScanner().Scan([raw]).Documents.Single();
                Require(doc.Raw == raw && Text(doc.Payload["CI"]) == id && Text(doc.Payload["CT"]) == "EVSEID" &&
                        Text(doc.Payload["MS"]) == Text(meter["serialNumber"]), "signed-identity");
                foreach (var row in Items(doc.Payload["RD"]))
                    times.Add(DateTimeOffset.Parse(Text(row["TM"]).Split(' ')[0].Replace(',', '.'), CultureInfo.InvariantCulture));
                signatures.Add(validator.Validate(doc, keyText, "base64"));
            }
            Require(times.Count >= 2 && times.SequenceEqual(times.Order()) && times[^1] <= evaluatedAt, "measurement-time");
            hashes["evse"] = Leaf(evse);
            hashes["station"] = Leaf(With(station, "EVSEs", Head(hashes["evse"])));
            var branch = With(entry, "@size", stations["@size"]);
            hashes["stationRoot"] = PathHash(hashes["station"], branch);
            hashes["pool"] = Leaf(With(pool, "chargingStations", Head(hashes["stationRoot"], (Int32)stations["@size"]!)));
            hashes["tariff"] = Leaf(One(stationOperator["chargingTariffs"]));
            hashes["operator"] = Leaf(With(With(stationOperator, "chargingPools", Head(hashes["pool"])), "chargingTariffs", Head(hashes["tariff"])));
            hashes["effectiveTree"] = Leaf(With(network, "chargingStationOperators", Head(hashes["operator"])));
            Require(signedCheckpoint || hashes["effectiveTree"] == policy.EffectiveTree, "effective-tree");

            var commit = Obj(version["commitProof"]);
            var leaf = Obj(commit["leaf"]);
            hashes["commitLeaf"] = Leaf(leaf);
            hashes["commitRoot"] = PathHash(hashes["commitLeaf"], commit);
            Require(version["checkpoints"] is JArray { Count: > 0 }, "publication-missing");
            var published = One(version["checkpoints"]);
            var signed = Obj(published["checkpoint"]);
            var checkpoint = With(signed, "signatures");
            hashes["checkpoint"] = Hash(CanonicalJSON.ToUTF8Bytes(With(checkpoint, "@id")));
            var publicationTime = Time(checkpoint["createdAt"]);
            Require(Text(checkpoint["@context"]) == Prefix + "checkpoint/v1" && Text(commit["@context"]) == Prefix + "checkpointProof/v1" &&
                    (signedCheckpoint || hashes["checkpoint"] == policy.CheckpointId) && Text(checkpoint["@id"]) == hashes["checkpoint"] &&
                    Text(commit["checkpointId"]) == hashes["checkpoint"] && publicationTime <= evaluatedAt &&
                    Text(checkpoint["commitId"]) == Text(leaf["commitId"]) && Text(proof["commitId"]) == Text(leaf["commitId"]) &&
                    JToken.DeepEquals(proof["revision"], leaf["revision"]) && JToken.DeepEquals(checkpoint["revision"], leaf["revision"]) &&
                    JToken.DeepEquals(checkpoint["commits"], Head(hashes["commitRoot"], (Int32)commit["@size"]!)) &&
                    JToken.DeepEquals(checkpoint["eTags"], leaf["eTags"]), "checkpoint-binding");
            var tag = new JArray("effectiveTree", "sha256", "hex", hashes["effectiveTree"]);
            Require(Items(leaf["eTags"]).Count(t => JToken.DeepEquals(t, tag)) == 1, "commit-tree");
            var anchor = Anchor(policy.TrustAnchor);
            Require(anchor.Network == Text(network["@id"]) && anchor.Network == Text(evidence["roamingNetworkId"]) &&
                    anchor.Network == Text(checkpoint["roamingNetworkId"]) && anchor.Keys.SetEquals(policy.IdentityKeyIds) &&
                    policy.RequiredWitnesses >= 0, "trust-anchor");
            var op = Obj(network["operator"]);
            var later = Obj(published["operator"]);
            Require(Text(op["@id"]) == Text(later["@id"]), "operator");
            var holders = new HashSet<String>();
            var attestationUntil = Time(op["keyStatement"]!["validUntil"]);
            foreach (var sig in Items(proof["attestations"]).Select(Obj))
            {
                var time = Time(sig["signedAt"]);
                var keys = OperatorKeys(op, anchor.Network, anchor.Keys, anchor.Minimum, time);
                var kid = Text(sig["keyId"]);
                var signing = keys[kid];
                Require(time <= times[0] && times[^1] <= Time(sig["validUntil"]) && time <= publicationTime &&
                        Text(sig["role"]) == "roamingNetworkOperator" && Text(sig["signer"]) == Text(op["@id"]) &&
                        Text(sig["roamingNetworkId"]) == anchor.Network && Text(sig["commitId"]) == Text(leaf["commitId"]) &&
                        JToken.DeepEquals(sig["revision"], leaf["revision"]) && JToken.DeepEquals(sig["eTag"], tag) &&
                        Verify(Message(sig, "attestation/v1"), sig, Text(signing["key"]), kid), "attestation");
                attestationUntil = new[] { attestationUntil, Time(sig["validUntil"]), Time(signing["notAfter"]) }.Min();
                holders.Add(Text(signing["holder"]));
            }
            Require(holders.Count >= anchor.Minimum && times[^1] <= attestationUntil, "attestation-quorum");
            holders.Clear();
            var witnessKeys = new HashSet<String>();
            foreach (var sig in Items(signed["signatures"]).Select(Obj))
            {
                var time = Time(sig["signedAt"]);
                var kid = Text(sig["keyId"]);
                var signer = Text(sig["signer"]);
                var content = With(Message(sig, "checkpointSignature/v1"), "checkpoint", checkpoint);
                Require(time >= publicationTime && time <= evaluatedAt, "checkpoint-time");
                if (Text(sig["role"]) == "witness")
                {
                    var witness = policy.Witnesses.SingleOrDefault(w => w.Name == signer && w.KeyId == kid);
                    if (witness is not null && witness.NotBefore <= time && time <= witness.NotAfter &&
                        Verify(content, sig, witness.Key, kid) && witnessKeys.Add(kid))
                        witnesses.Add(signer);
                    continue;
                }
                var signing = OperatorKeys(later, anchor.Network, anchor.Keys, anchor.Minimum, time)[kid];
                Require(Text(sig["role"]) == "roamingNetworkOperator" && signer == Text(later["@id"]) &&
                        Verify(content, sig, Text(signing["key"]), kid), "checkpoint-signature");
                holders.Add(Text(signing["holder"]));
            }
            Require(holders.Count >= anchor.Minimum, "operator-quorum");
            Require(witnesses.Count >= policy.RequiredWitnesses, "witness-quorum");
            String[] encodings = ["SubjectPublicKeyInfo","DER","base64"];
            var algorithm = OCMFKeyProfiles.Names.Concat(["ECDSA-secp192k1","ECDSA-secp192r1","ECDSA-secp256k1","ECDSA-secp256r1","ECDSA-secp384r1","ECDSA-secp521r1",
                "EdDSA-Ed25519","EdDSA-Ed448","ML-DSA-44","ML-DSA-65","ML-DSA-87"])
                .Single(name => OCMFKeyProfiles.Resolve(name,keyText,encodings) is not null);
            Require(keyAlgorithm is null || keyAlgorithm == algorithm, "meter-key-algorithm");
            static string StatementDigest(JObject descriptor)
                => Hash(CanonicalJSON.ToUTF8Bytes(With(With(Obj(descriptor["keyStatement"]), "signatures"),
                    "@context", Prefix + "keyStatement/v3")));
            if (signedCheckpoint) _ = OperatorKeys(later, anchor.Network, anchor.Keys, anchor.Minimum, evaluatedAt);
            var binding = new MeterKeyBinding(id,Text(station["@id"]),Text(meter["@id"]),Text(meter["serialNumber"]),
                new AuthorizedMeterKey(hashes["spki"],"sha256-spki",hashes["spki"],keyText,encodings,algorithm),
                new MeterKeyBindingEvidence(evaluatedAt,Time(later["keyStatement"]!["validUntil"]),MeterKeyAssociation.HistoricalAttestation,
                    anchor.Network,Text(op["@id"]),Text(leaf["commitId"]),(UInt64)leaf["revision"]!,
                    "effectiveTree:sha256:hex:"+hashes["effectiveTree"],StatementDigest(later),times,StatementDigest(op),attestationUntil));
            var outcome = signatures.All(s => s == VerificationResult.ValidSignature)
                ? Result("verified", "published") : Result("invalid-signature", "meter-signature");
            var accepted = outcome with { Binding = binding };
            // Only this verifier can supply the replay capability. Never infer
            // successful signatures from the checkpoint's untrusted list.
            var candidates = Items(signed["signatures"]).Select(Obj).ToArray();
            Audit.ReplayFacts.CheckpointReaders.AddOrUpdate(accepted, index => index != 0 ? null :
                new Audit.ReplayFacts.CheckpointReplay(
                    candidates.Select(sig => new Audit.ReplayFacts.CheckpointCandidate(
                        (String?)sig["role"] ?? "", (String?)sig["signer"], Time(sig["signedAt"]).ToUnixTimeMilliseconds(),
                        (String?)sig["keyId"] ?? "", (String?)sig["algorithm"] ?? "", null)).ToArray(),
                    policy.RequiredWitnesses,
                    indices => {
                        try
                        {
                            var holders = new HashSet<String>();
                            var witnesses = new HashSet<String>();
                            var witnessKeys = new HashSet<String>();
                            for (var i = 0; i < candidates.Length; i++)
                            {
                                if (!indices.Contains(i)) continue;
                                var sig = candidates[i];
                                var time = Time(sig["signedAt"]);
                                var kid = Text(sig["keyId"]);
                                var signer = Text(sig["signer"]);
                                var content = With(Message(sig, "checkpointSignature/v1"), "checkpoint", checkpoint);
                                Require(time >= publicationTime && time <= evaluatedAt, "checkpoint-time");
                                if (Text(sig["role"]) == "witness")
                                {
                                    var witness = policy.Witnesses.SingleOrDefault(w => w.Name == signer && w.KeyId == kid);
                                    // As above: an unpinned or invalid witness is not counted.
                                    if (witness is not null && witness.NotBefore <= time && time <= witness.NotAfter &&
                                        Verify(content, sig, witness.Key, kid) && witnessKeys.Add(kid))
                                        witnesses.Add(signer);
                                    continue;
                                }
                                var signing = OperatorKeys(later, anchor.Network, anchor.Keys, anchor.Minimum, time)[kid];
                                Require(Text(sig["role"]) == "roamingNetworkOperator" && signer == Text(later["@id"]) &&
                                        Verify(content, sig, Text(signing["key"]), kid), "checkpoint-signature");
                                holders.Add(Text(signing["holder"]));
                            }
                            Require(holders.Count >= anchor.Minimum, "operator-quorum");
                            Require(witnesses.Count >= policy.RequiredWitnesses, "witness-quorum");
                            return (holders.Order(StringComparer.Ordinal).ToArray(), witnesses.Order(StringComparer.Ordinal).ToArray());
                        }
                        catch (Exception) { return null; }
                    }));
            return accepted;
        }
        catch (InvalidDataException ex) { return Result("invalid-evidence", ex.Message); }
        catch (Exception ex) when (ex is FormatException or ArgumentException or InvalidOperationException or
                                      KeyNotFoundException or OverflowException or InvalidCastException or Newtonsoft.Json.JsonException)
        {
            return Result("invalid-evidence", ex.GetType().Name);
        }
    }
}
