using BatamSg.Api.Domain;
using Microsoft.AspNetCore.Http;

namespace BatamSg.Api.Contracts;

public sealed class CreateBatchForm
{
    public string Metadata { get; set; } = string.Empty;
    public IFormFile? Certificate { get; set; }
}

public sealed class BatchItemDto
{
    public int ItemIndex { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public string Unit { get; set; } = string.Empty;
    public string CanonicalJson { get; set; } = string.Empty;
    public string ItemHash { get; set; } = string.Empty;
}

public sealed class BatchCheckpointDto
{
    public Guid Id { get; set; }
    public BatchStatus Status { get; set; }
    public string MerkleRoot { get; set; } = string.Empty;
    public string DocHash { get; set; } = string.Empty;
    public string Actor { get; set; } = string.Empty;
    public long Nonce { get; set; }
    public long Deadline { get; set; }
    public string Signature { get; set; } = string.Empty;
    public AnchorStatus AnchorStatus { get; set; }
    public string? TxHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class BatchSummaryDto
{
    public Guid Id { get; set; }
    public string BatchId { get; set; } = string.Empty;
    public string BatchCode { get; set; } = string.Empty;
    public string SupplierName { get; set; } = string.Empty;
    public string BuyerName { get; set; } = string.Empty;
    public string Origin { get; set; } = string.Empty;
    public string Destination { get; set; } = string.Empty;
    public string Product { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public string DocHash { get; set; } = string.Empty;
    public string MerkleRoot { get; set; } = string.Empty;
    public BatchStatus Status { get; set; }
    public AnchorStatus AnchorStatus { get; set; }
    public string? OnChainTxHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class BatchDetailDto : BatchSummaryDto
{
    public string MetadataJson { get; set; } = string.Empty;
    public string? CertificateFileName { get; set; }
    public string CertificateHash { get; set; } = string.Empty;
    public List<BatchItemDto> Items { get; set; } = new();
    public List<BatchCheckpointDto> Checkpoints { get; set; } = new();
}

public sealed class SignatureRequest
{
    public BatchStatus Status { get; set; }
    public string MerkleRoot { get; set; } = string.Empty;
    public string DocHash { get; set; } = string.Empty;
    public long Nonce { get; set; }
    public long Deadline { get; set; }
    public string Signature { get; set; } = string.Empty;
}

public sealed class SignatureAcceptedDto
{
    public string BatchId { get; set; } = string.Empty;
    public BatchStatus Status { get; set; }
    public Guid OutboxEventId { get; set; }
    public string IdempotencyKey { get; set; } = string.Empty;
    public AnchorStatus AnchorStatus { get; set; }
    public bool AlreadyQueued { get; set; }
}

public sealed class VerifyRequest
{
    public string BatchId { get; set; } = string.Empty;
    public string? MetadataJson { get; set; }
    public IFormFile? File { get; set; }
}

public sealed class VerifyResponse
{
    public string BatchId { get; set; } = string.Empty;
    public string BatchCode { get; set; } = string.Empty;
    public bool DbDocHashMatch { get; set; }
    public bool? DbCertificateMatch { get; set; }
    public bool? OnChainMatch { get; set; }
    public string DbDocHash { get; set; } = string.Empty;
    public string DbMerkleRoot { get; set; } = string.Empty;
    public string? OnChainDocHash { get; set; }
    public string? OnChainMerkleRoot { get; set; }
    public int? OnChainStatus { get; set; }
    public string? OnChainActor { get; set; }
    public ulong? OnChainTimestamp { get; set; }
    public string? OnChainError { get; set; }
    public DateTimeOffset VerifiedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class OutboxCheckpointPayload
{
    public string BatchId { get; set; } = string.Empty;
    public string MerkleRoot { get; set; } = string.Empty;
    public string DocHash { get; set; } = string.Empty;
    public int Status { get; set; }
    public long Nonce { get; set; }
    public long Deadline { get; set; }
    public string Signature { get; set; } = string.Empty;
    public Guid CheckpointId { get; set; }
}
