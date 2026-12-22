using BatamSg.Api.Contracts;

namespace BatamSg.Api.Services.Chain;

public sealed record ChainAnchorResult(string TxHash, bool Success);

public sealed record ChainCheckpoint(
    string MerkleRoot,
    string DocHash,
    int Status,
    string Actor,
    ulong Timestamp);

public interface IBatchRegistryClient
{
    Task<ChainAnchorResult> RecordCheckpointAsync(
        OutboxCheckpointPayload payload,
        CancellationToken cancellationToken);

    Task<ChainCheckpoint?> GetCheckpointAsync(
        string batchId,
        CancellationToken cancellationToken);
}
