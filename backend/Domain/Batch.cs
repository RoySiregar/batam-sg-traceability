namespace BatamSg.Api.Domain;

public class Batch
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>0x-prefixed 32-byte identifier used as the on-chain bytes32 batchId.</summary>
    public string BatchId { get; set; } = string.Empty;

    /// <summary>Human-readable code, e.g. BATCH-2026-0001.</summary>
    public string BatchCode { get; set; } = string.Empty;

    public string SupplierName { get; set; } = string.Empty;
    public string BuyerName { get; set; } = string.Empty;
    public string Origin { get; set; } = "Batam";
    public string Destination { get; set; } = "Singapore";
    public string Product { get; set; } = string.Empty;
    public int Quantity { get; set; }

    /// <summary>Canonical JSON metadata (sorted keys, normalized numbers).</summary>
    public string MetadataJson { get; set; } = "{}";

    /// <summary>SHA-256 of the canonical metadata JSON.</summary>
    public string DocHash { get; set; } = string.Empty;

    /// <summary>Merkle root of canonical batch items.</summary>
    public string MerkleRoot { get; set; } = string.Empty;

    public string? CertificateFileName { get; set; }

    /// <summary>SHA-256 of the uploaded certificate bytes.</summary>
    public string CertificateHash { get; set; } = string.Empty;

    public string? CertificateStoragePath { get; set; }

    public BatchStatus Status { get; set; } = BatchStatus.Created;
    public AnchorStatus AnchorStatus { get; set; } = AnchorStatus.PENDING_ANCHOR;
    public string? OnChainTxHash { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<BatchItem> Items { get; set; } = new();
    public List<BatchCheckpoint> Checkpoints { get; set; } = new();
}
