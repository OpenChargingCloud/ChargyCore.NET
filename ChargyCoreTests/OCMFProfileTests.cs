using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;
using cloud.charging.open.chargy.Formats.OCMF;

namespace cloud.charging.open.chargy.tests;

[TestFixture]
public class OCMFProfileTests : AChargyTests
{
    [TestCase("MLDSA44-Ed25519-SHA512")]
    [TestCase("MLDSA65-Ed25519-SHA512")]
    [TestCase("MLDSA87-Ed448-SHAKE256")]
    [TestCase("MLDSA65-ECDSA-P384-SHA512")]
    [TestCase("MLDSA87-ECDSA-P384-SHA512")]
    public async Task BothComponentsAreMandatory(String name)
    {
        var path = $"POISession/composite/{name}.chargy";
        var data = ChargyLib.ParseJSON(ReadTextFixture(path));
        var key = data.Value<String>("publicKey")!;
        var doc = new OCMFDocumentScanner().Scan([data.Value<String>("ocmfBegin")!]).Documents.Single();
        var validator = new OCMFSignatureValidator(I18NDictionary.Default());
        Assert.That(validator.Validate(doc, key, "base64"), Is.EqualTo(VerificationResult.ValidSignature), doc.Composite?.ToString());
        var record = (ChargeTransparencyRecord) await VerifyFixtures([path]);
        Assert.That(record.ChargingSessions.Single().Dimensions!.Signature, Is.EqualTo("valid"));
        var signature = doc.SignatureBytes!;
        signature[0] ^= 1;
        Assert.That(validator.Validate(doc, key, "base64"), Is.EqualTo(VerificationResult.InvalidSignature));
        Assert.That(doc.Composite!.PostQuantum, Is.EqualTo(ComponentStatus.Invalid));
        Assert.That(doc.Composite.Classical, Is.EqualTo(ComponentStatus.Valid));
        signature[0] ^= 1;
        signature[^1] ^= 1;
        Assert.That(validator.Validate(doc, key, "base64"), Is.EqualTo(VerificationResult.InvalidSignature));
        Assert.That(doc.Composite!.PostQuantum, Is.EqualTo(ComponentStatus.Valid));
        Assert.That(doc.Composite.Classical, Is.EqualTo(ComponentStatus.Invalid));
        var spki = Convert.FromBase64String(key);
        spki[15] ^= 1;
        Assert.That(OCMFKeyProfiles.Resolve(name, Convert.ToHexString(spki), []), Is.Null);
        Assert.That(OCMFKeyProfiles.Resolve(name, Convert.ToHexString(spki[..^1]), []), Is.Null);
    }

    [Test]
    public void P521RequiresItsOwnSpkiAndSha512()
    {
        using var key = ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP521);
        var spki = key.ExportSubjectPublicKeyInfo();
        var profile = OCMFKeyProfiles.Resolve("ECDSA-secp521r1", Convert.ToHexString(spki), ["SubjectPublicKeyInfo","DER","hex"]);
        Assert.That(profile?.SignatureAlgorithm, Is.EqualTo("ECDSA-secp521r1-SHA512"));
        const String payload = """{"FV":"1.0","MS":"meter","RD":[]}""";
        var sig = key.SignData(Encoding.UTF8.GetBytes(payload), HashAlgorithmName.SHA512, DSASignatureFormat.Rfc3279DerSequence);
        var text = "OCMF|" + payload + "|" + new JObject { ["SA"] = profile!.SignatureAlgorithm, ["SD"] = Convert.ToHexString(sig) }.ToString(Newtonsoft.Json.Formatting.None);
        var doc = new OCMFDocumentScanner().Scan([text]).Documents.Single();
        var validator = new OCMFSignatureValidator(I18NDictionary.Default());
        Assert.That(validator.Validate(doc, profile.Spki, "hex"), Is.EqualTo(VerificationResult.ValidSignature));
        spki[20] ^= 1;
        Assert.That(OCMFKeyProfiles.Resolve("ECDSA-secp521r1", Convert.ToHexString(spki), []), Is.Null);
        Assert.That(validator.Validate(doc, Convert.ToHexString(spki), "hex"), Is.Not.EqualTo(VerificationResult.ValidSignature));
    }
}
