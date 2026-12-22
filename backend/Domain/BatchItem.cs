namespace BatamSg.Api.Domain;

public class BatchItem
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid BatchRecordId { get; set; }
    public Batch BatchRecord { get; set; } = null!;

    /// <summary>Zero-based position in the submitted items array.</summary>
    public int ItemIndex { get; set; }

    public string Sku { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public string Unit { get; set; } = string.Empty;

    /// <summary>Canonical JSON for this item (exact bytes used for hashing).</summary>
    public string CanonicalJson { get; set; } = string.Empty;

    /// <summary>Merkle leaf hash (hex, 0x-prefixed).</summary>
    public string ItemHash { get; set; } = string.Empty;
}
