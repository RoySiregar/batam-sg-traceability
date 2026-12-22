namespace BatamSg.Api.Domain;

public class BatchCheckpoint
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid BatchRecordId { get; set; }
    public Batch BatchRecord { get; set; } = null!;

    public BatchStatus Status { get; set; }
    public string MerkleRoot { get; set; } = string.Empty;
    public string DocHash { get; set; } = string.Empty;

    /// <summary>Address recovered from the EIP-712 signature.</summary>
    public string Actor { get; set; } = string.Empty;

    public long Nonce { get; set; }
    public long Deadline { get; set; }
    public string Signature { get; set; } = string.Empty;

    public AnchorStatus AnchorStatus { get; set; } = AnchorStatus.PENDING_ANCHOR;
    public string? TxHash { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
