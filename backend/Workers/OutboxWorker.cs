using System.Text.Json;
using BatamSg.Api.Contracts;
using BatamSg.Api.Data;
using BatamSg.Api.Domain;
using BatamSg.Api.Options;
using BatamSg.Api.Services.Chain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BatamSg.Api.Workers;

public sealed class OutboxWorker : BackgroundService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly OutboxOptions _options;
    private readonly ILogger<OutboxWorker> _logger;

    public OutboxWorker(
        IServiceScopeFactory scopeFactory,
        IOptions<OutboxOptions> options,
        ILogger<OutboxWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "OutboxWorker started (batchSize={BatchSize}, poll={Poll}s, maxAttempts={MaxAttempts})",
            _options.BatchSize,
            _options.PollIntervalSeconds,
            _options.MaxAttempts);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessPendingAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Outbox worker iteration failed");
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(_options.PollIntervalSeconds), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task ProcessPendingAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var chain = scope.ServiceProvider.GetRequiredService<IBatchRegistryClient>();

        var now = DateTimeOffset.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var events = await db.OutboxEvents
            .FromSqlInterpolated($"""
                SELECT * FROM outbox_events
                WHERE (status = 'PENDING' AND next_attempt_at <= {now})
                   OR (status = 'PROCESSING' AND locked_until < {now})
                ORDER BY created_at
                LIMIT {_options.BatchSize}
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);

        if (events.Count == 0)
        {
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        foreach (var outboxEvent in events)
        {
            outboxEvent.Status = OutboxStatus.PROCESSING;
            outboxEvent.LockedUntil = now.AddSeconds(_options.LockSeconds);
            outboxEvent.UpdatedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        foreach (var outboxEvent in events)
        {
            await ProcessEventAsync(db, chain, outboxEvent, cancellationToken);
        }
    }

    private async Task ProcessEventAsync(
        AppDbContext db,
        IBatchRegistryClient chain,
        OutboxEvent outboxEvent,
        CancellationToken cancellationToken)
    {
        try
        {
            var payload = JsonSerializer.Deserialize<OutboxCheckpointPayload>(
                outboxEvent.PayloadJson,
                JsonOptions);

            if (payload is null || string.IsNullOrWhiteSpace(payload.BatchId))
            {
                throw new InvalidOperationException("Outbox payload is invalid.");
            }

            var existing = await chain.GetCheckpointAsync(payload.BatchId, cancellationToken);
            ChainAnchorResult result;

            if (existing is not null
                && existing.Status >= payload.Status
                && string.Equals(existing.DocHash, payload.DocHash, StringComparison.OrdinalIgnoreCase)
                && string.Equals(existing.MerkleRoot, payload.MerkleRoot, StringComparison.OrdinalIgnoreCase))
            {
                result = new ChainAnchorResult("RECONCILED", true);
                _logger.LogInformation(
                    "Reconciled batch {BatchId} status={Status} without resubmission",
                    payload.BatchId,
                    payload.Status);
            }
            else
            {
                result = await chain.RecordCheckpointAsync(payload, cancellationToken);
                if (!result.Success)
                {
                    throw new InvalidOperationException("recordCheckpoint transaction reverted.");
                }
            }

            await MarkConfirmedAsync(db, outboxEvent, result.TxHash, cancellationToken);
            _logger.LogInformation(
                "Outbox {OutboxId} confirmed tx={TxHash} batch={BatchId} status={Status}",
                outboxEvent.Id,
                result.TxHash,
                payload.BatchId,
                payload.Status);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Outbox {OutboxId} attempt {Attempt} failed for {BatchId}",
                outboxEvent.Id,
                outboxEvent.Attempts + 1,
                outboxEvent.AggregateId);

            await MarkFailedAsync(db, outboxEvent, ex, cancellationToken);
        }
    }

    private async Task MarkConfirmedAsync(
        AppDbContext db,
        OutboxEvent outboxEvent,
        string txHash,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;

        outboxEvent.Status = OutboxStatus.CONFIRMED;
        outboxEvent.TxHash = txHash;
        outboxEvent.ProcessedAt = now;
        outboxEvent.LockedUntil = null;
        outboxEvent.LastError = null;
        outboxEvent.UpdatedAt = now;

        var batch = await db.Batches
            .SingleOrDefaultAsync(x => x.BatchId == outboxEvent.AggregateId, cancellationToken);

        if (batch is not null)
        {
            batch.AnchorStatus = AnchorStatus.CONFIRMED;
            batch.OnChainTxHash = txHash;
            batch.UpdatedAt = now;
        }

        if (outboxEvent.BatchCheckpointId is Guid checkpointId)
        {
            var checkpoint = await db.BatchCheckpoints
                .FindAsync(new object?[] { checkpointId }, cancellationToken);

            if (checkpoint is not null)
            {
                checkpoint.AnchorStatus = AnchorStatus.CONFIRMED;
                checkpoint.TxHash = txHash;
                checkpoint.UpdatedAt = now;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task MarkFailedAsync(
        AppDbContext db,
        OutboxEvent outboxEvent,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var attempts = outboxEvent.Attempts + 1;
        var terminal = attempts >= _options.MaxAttempts;

        outboxEvent.Attempts = attempts;
        outboxEvent.LastError = exception.Message.Length > 2000
            ? exception.Message[..2000]
            : exception.Message;
        outboxEvent.LockedUntil = null;
        outboxEvent.UpdatedAt = now;

        if (terminal)
        {
            outboxEvent.Status = OutboxStatus.FAILED;
            outboxEvent.ProcessedAt = now;
        }
        else
        {
            outboxEvent.Status = OutboxStatus.PENDING;
            outboxEvent.NextAttemptAt = now.AddSeconds(ComputeDelaySeconds(attempts));
        }

        var batch = await db.Batches
            .SingleOrDefaultAsync(x => x.BatchId == outboxEvent.AggregateId, cancellationToken);

        if (batch is not null)
        {
            batch.AnchorStatus = terminal ? AnchorStatus.FAILED : AnchorStatus.PENDING_ANCHOR;
            batch.UpdatedAt = now;
        }

        if (outboxEvent.BatchCheckpointId is Guid checkpointId)
        {
            var checkpoint = await db.BatchCheckpoints
                .FindAsync(new object?[] { checkpointId }, cancellationToken);

            if (checkpoint is not null)
            {
                checkpoint.AnchorStatus = terminal ? AnchorStatus.FAILED : AnchorStatus.PENDING_ANCHOR;
                checkpoint.UpdatedAt = now;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private double ComputeDelaySeconds(int attempts)
    {
        var exponent = Math.Max(0, attempts - 1);
        var delay = _options.BaseDelaySeconds * Math.Pow(2, exponent);
        return Math.Min(delay, _options.MaxDelaySeconds);
    }
}
