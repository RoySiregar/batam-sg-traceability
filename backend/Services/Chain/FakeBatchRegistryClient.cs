using System.Collections.Concurrent;
using System.Security.Cryptography;
using BatamSg.Api.Contracts;

namespace BatamSg.Api.Services.Chain;

/// <summary>Local-development chain simulator. Never use in production.</summary>
public sealed class FakeBatchRegistryClient : IBatchRegistryClient
{
    private readonly ConcurrentDictionary<string, ChainCheckpoint> _checkpoints =
        new(StringComparer.OrdinalIgnoreCase);

    public Task<ChainAnchorResult> RecordCheckpointAsync(
        OutboxCheckpointPayload payload,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var txHash = "0x" + Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        _checkpoints[payload.BatchId] = new ChainCheckpoint(
            payload.MerkleRoot,
            payload.DocHash,
            payload.Status,
            "0x0000000000000000000000000000000000000000",
            (ulong)DateTimeOffset.UtcNow.ToUnixTimeSeconds());

        return Task.FromResult(new ChainAnchorResult(txHash, true));
    }

    public Task<ChainCheckpoint?> GetCheckpointAsync(
        string batchId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _checkpoints.TryGetValue(batchId, out var checkpoint);
        return Task.FromResult(checkpoint);
    }
}
