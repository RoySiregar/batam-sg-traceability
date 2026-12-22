namespace BatamSg.Api.Domain;

public class OutboxEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>On-chain bytes32 batchId (0x-prefixed hex).</summary>
    public string AggregateId { get; set; } = string.Empty;

    public string EventType { get; set; } = "RecordCheckpoint";
    public string PayloadJson { get; set; } = "{}";

    public OutboxStatus Status { get; set; } = OutboxStatus.PENDING;
    public int Attempts { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LockedUntil { get; set; }
    public string? LastError { get; set; }
    public string? TxHash { get; set; }

    public Guid? BatchCheckpointId { get; set; }

    public string IdempotencyKey { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ProcessedAt { get; set; }
}
