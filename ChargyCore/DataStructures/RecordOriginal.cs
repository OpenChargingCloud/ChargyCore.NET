using cloud.charging.open.chargy.Crypto;
using cloud.charging.open.chargy.Formats;

namespace cloud.charging.open.chargy;

/// <summary>One input file and its local verification context before aggregation.</summary>
public sealed class RecordOriginal
{
    private readonly Byte[] bytes;

    internal RecordOriginal(FileInfo file, ChargeTransparencyRecord record, IReadOnlyList<DocumentPublicKey>? keys)
    {
        bytes = file.Data.ToArray();
        Name = file.Name;
        MeterIndex = EnergyMeterIndex.Of(record);
        Sessions = record.ChargingSessions.ToArray();
        if (record.SourceJSON is { } json)
        {
            Pipeline = DocumentSignatures.DocumentKeyIdGeneration(json);
            Keys = DocumentSignatures.CollectDocumentPublicKeys(json);
            Signatures = keys is null ? DocumentSignatures.VerifyDocumentSignatures(json)
                                      : DocumentSignatures.VerifyDocumentSignaturesWithKeys(json, keys);
        }
    }

    /// <summary>Expanded input name.</summary>
    public String Name { get; }
    /// <summary>Exact file bytes, including whitespace and BOM.</summary>
    public Byte[] GetBytes() => bytes.ToArray();
    /// <summary>Original sessions in document order.</summary>
    public IReadOnlyList<ChargingSession> Sessions { get; }
    /// <summary>Local meter declarations and conflicts.</summary>
    public EnergyMeterIndex MeterIndex { get; }
    /// <summary>Effective key ID derivation for JSON records.</summary>
    public IReadOnlyList<String>? Pipeline { get; }
    /// <summary>Embedded claims with original source locations.</summary>
    public IReadOnlyList<DocumentPublicKey> Keys { get; } = [];
    /// <summary>Whole-document verification, when a native CTR was supplied.</summary>
    public DocumentSignaturesResult? Signatures { get; }
}
