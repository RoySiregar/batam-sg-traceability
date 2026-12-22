using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BatamSg.Api.Contracts;
using BatamSg.Api.Data;
using BatamSg.Api.Domain;
using BatamSg.Api.Options;
using BatamSg.Api.Services.Chain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BatamSg.Api.Services;

public sealed class BatchService
{
    private static readonly JsonSerializerOptions OutboxJsonOptions = new(JsonSerializerDefaults.Web);

    private readonly AppDbContext _db;
    private readonly CanonicalJsonService _canonical;
    private readonly MerkleService _merkle;
    private readonly IFileStorage _storage;
    private readonly Eip712Verifier _eip712;
    private readonly IBatchRegistryClient _chain;
    private readonly BlockchainOptions _blockchain;
    private readonly ILogger<BatchService> _logger;

    public BatchService(
        AppDbContext db,
        CanonicalJsonService canonical,
        MerkleService merkle,
        IFileStorage storage,
        Eip712Verifier eip712,
        IBatchRegistryClient chain,
        IOptions<BlockchainOptions> blockchain,
        ILogger<BatchService> logger)
    {
        _db = db;
        _canonical = canonical;
        _merkle = merkle;
        _storage = storage;
        _eip712 = eip712;
        _chain = chain;
        _blockchain = blockchain.Value;
        _logger = logger;
    }

    public async Task<BatchDetailDto> CreateAsync(CreateBatchForm form, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(form.Metadata))
        {
            throw new ApiException(400, "metadata is required.");
        }

        if (form.Certificate is null || form.Certificate.Length == 0)
        {
            throw new ApiException(400, "certificate file is required.");
        }

        if (form.Certificate.Length > 20_000_000)
        {
            throw new ApiException(400, "certificate file must be <= 20 MB.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(form.Metadata);
        }
        catch (JsonException ex)
        {
            throw new ApiException(400, $"metadata is not valid JSON: {ex.Message}");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new ApiException(400, "metadata must be a JSON object.");
            }

            var supplierName = RequiredString(root, "supplierName");
            var buyerName = RequiredString(root, "buyerName");
            var product = RequiredString(root, "product");
            var quantity = RequiredInt(root, "quantity");
            var origin = OptionalString(root, "origin") ?? "Batam";
            var destination = OptionalString(root, "destination") ?? "Singapore";

            if (!TryGetProperty(root, "items", out var itemsElement) || itemsElement.ValueKind != JsonValueKind.Array)
            {
                throw new ApiException(400, "metadata.items must be an array.");
            }

            if (itemsElement.GetArrayLength() == 0)
            {
                throw new ApiException(400, "metadata.items must contain at least one item.");
            }

            var canonicalMetadata = _canonical.Canonicalize(root);
            var docHash = HashingService.Sha256Hex(canonicalMetadata);

            var itemCanonicals = new List<string>();
            var itemValues = new List<JsonElement>();
            foreach (var item in itemsElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                {
                    throw new ApiException(400, "Each batch item must be a JSON object.");
                }

                itemCanonicals.Add(_canonical.Canonicalize(item));
                itemValues.Add(item);
            }

            var merkle = _merkle.Compute(itemCanonicals);

            var batchId = "0x" + Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
            var batchCode = OptionalString(root, "batchCode")
                ?? $"BATCH-{DateTime.UtcNow:yyyyMMdd}-{RandomNumberGenerator.GetInt32(1000, 9999)}";

            var certificateBytes = await ReadFileAsync(form.Certificate, cancellationToken);
            var certificateHash = HashingService.Sha256Hex(certificateBytes);
            var storedFile = await _storage.SaveAsync(
                batchId,
                form.Certificate.FileName,
                certificateBytes,
                cancellationToken);

            var now = DateTimeOffset.UtcNow;
            var batch = new Batch
            {
                BatchId = batchId,
                BatchCode = batchCode,
                SupplierName = supplierName,
                BuyerName = buyerName,
                Origin = origin,
                Destination = destination,
                Product = product,
                Quantity = quantity,
                MetadataJson = canonicalMetadata,
                DocHash = docHash,
                MerkleRoot = merkle.Root,
                CertificateFileName = storedFile.FileName,
                CertificateHash = certificateHash,
                CertificateStoragePath = storedFile.RelativePath,
                Status = BatchStatus.Created,
                AnchorStatus = AnchorStatus.PENDING_ANCHOR,
                CreatedAt = now,
                UpdatedAt = now
            };

            for (var i = 0; i < itemValues.Count; i++)
            {
                var item = itemValues[i];
                batch.Items.Add(new BatchItem
                {
                    BatchRecordId = batch.Id,
                    ItemIndex = i,
                    Sku = RequiredString(item, "sku"),
                    Description = OptionalString(item, "description") ?? string.Empty,
                    Quantity = RequiredInt(item, "quantity"),
                    Unit = OptionalString(item, "unit") ?? "pcs",
                    CanonicalJson = itemCanonicals[i],
                    ItemHash = merkle.Leaves[i]
                });
            }

            _db.Batches.Add(batch);
            await _db.SaveChangesAsync(cancellationToken);

            _logger.LogInformation(
                "Created batch {BatchCode} ({BatchId}) docHash={DocHash} merkleRoot={MerkleRoot} pendingAnchor",
                batch.BatchCode,
                batch.BatchId,
                batch.DocHash,
                batch.MerkleRoot);

            return MapDetail(batch);
        }
    }

    public async Task<List<BatchSummaryDto>> GetListAsync(CancellationToken cancellationToken)
    {
        var batches = await _db.Batches
            .AsNoTracking()
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

        return batches.Select(MapSummary).ToList();
    }

    public async Task<BatchDetailDto> GetDetailAsync(string batchId, CancellationToken cancellationToken)
    {
        var normalized = NormalizeBatchId(batchId);
        var batch = await _db.Batches
            .AsNoTracking()
            .Include(x => x.Items)
            .Include(x => x.Checkpoints)
            .SingleOrDefaultAsync(x => x.BatchId == normalized, cancellationToken);

        if (batch is null)
        {
            throw new ApiException(404, $"Batch {normalized} was not found.");
        }

        return MapDetail(batch);
    }

    public async Task<SignatureAcceptedDto> SubmitSignatureAsync(
        string batchId,
        SignatureRequest request,
        CancellationToken cancellationToken)
    {
        var normalizedBatchId = NormalizeBatchId(batchId);
        var batch = await _db.Batches
            .Include(x => x.Checkpoints)
            .SingleOrDefaultAsync(x => x.BatchId == normalizedBatchId, cancellationToken);

        if (batch is null)
        {
            throw new ApiException(404, $"Batch {normalizedBatchId} was not found.");
        }

        var docHash = NormalizeHash(request.DocHash, "docHash");
        var merkleRoot = NormalizeHash(request.MerkleRoot, "merkleRoot");

        if (!string.Equals(batch.DocHash, docHash, StringComparison.OrdinalIgnoreCase))
        {
            throw new ApiException(400, "docHash does not match the stored batch.");
        }

        if (!string.Equals(batch.MerkleRoot, merkleRoot, StringComparison.OrdinalIgnoreCase))
        {
            throw new ApiException(400, "merkleRoot does not match the stored batch.");
        }

        var lastCheckpoint = batch.Checkpoints
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .LastOrDefault();

        var expectedStatus = lastCheckpoint is null
            ? BatchStatus.Created
            : (BatchStatus)((int)lastCheckpoint.Status + 1);

        if ((int)request.Status > (int)BatchStatus.Delivered || request.Status != expectedStatus)
        {
            throw new ApiException(
                400,
                $"Invalid status transition. Expected {expectedStatus}, received {request.Status}.");
        }

        var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (request.Deadline <= nowUnix)
        {
            throw new ApiException(400, "Signature deadline has expired.");
        }

        if (request.Nonce < 0 || string.IsNullOrWhiteSpace(request.Signature))
        {
            throw new ApiException(400, "nonce and signature are required.");
        }

        var signer = _eip712.RecoverSigner(
            batch.BatchId,
            merkleRoot,
            docHash,
            request.Status,
            request.Nonce,
            request.Deadline,
            request.Signature);

        if (string.IsNullOrWhiteSpace(signer))
        {
            throw new ApiException(400, "Invalid EIP-712 signature.");
        }

        var expectedActor = request.Status switch
        {
            BatchStatus.QCPassed => _blockchain.QcAddress,
            BatchStatus.Delivered => _blockchain.BuyerAddress,
            _ => _blockchain.SupplierAddress
        };

        if (string.IsNullOrWhiteSpace(expectedActor))
        {
            throw new ApiException(500, $"Role address for {request.Status} is not configured.");
        }

        if (!string.Equals(signer, expectedActor, StringComparison.OrdinalIgnoreCase))
        {
            throw new ApiException(
                400,
                $"Signer {signer} is not authorized for {request.Status}. Expected {expectedActor}.");
        }

        var idempotencyKey = $"{batch.BatchId}:{(int)request.Status}:{request.Nonce}";
        var existing = await _db.OutboxEvents
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.IdempotencyKey == idempotencyKey, cancellationToken);

        if (existing is not null)
        {
            return new SignatureAcceptedDto
            {
                BatchId = batch.BatchId,
                Status = request.Status,
                OutboxEventId = existing.Id,
                IdempotencyKey = idempotencyKey,
                AnchorStatus = batch.AnchorStatus,
                AlreadyQueued = true
            };
        }

        var checkpoint = new BatchCheckpoint
        {
            BatchRecordId = batch.Id,
            Status = request.Status,
            MerkleRoot = merkleRoot,
            DocHash = docHash,
            Actor = signer,
            Nonce = request.Nonce,
            Deadline = request.Deadline,
            Signature = request.Signature,
            AnchorStatus = AnchorStatus.PENDING_ANCHOR,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };

        var payload = new OutboxCheckpointPayload
        {
            BatchId = batch.BatchId,
            MerkleRoot = merkleRoot,
            DocHash = docHash,
            Status = (int)request.Status,
            Nonce = request.Nonce,
            Deadline = request.Deadline,
            Signature = request.Signature,
            CheckpointId = checkpoint.Id
        };

        var outbox = new OutboxEvent
        {
            AggregateId = batch.BatchId,
            EventType = "RecordCheckpoint",
            PayloadJson = JsonSerializer.Serialize(payload, OutboxJsonOptions),
            Status = OutboxStatus.PENDING,
            Attempts = 0,
            NextAttemptAt = DateTimeOffset.UtcNow,
            BatchCheckpointId = checkpoint.Id,
            IdempotencyKey = idempotencyKey,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };

        batch.Status = request.Status;
        batch.AnchorStatus = AnchorStatus.PENDING_ANCHOR;
        batch.UpdatedAt = DateTimeOffset.UtcNow;

        _db.BatchCheckpoints.Add(checkpoint);
        _db.OutboxEvents.Add(outbox);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            var queued = await _db.OutboxEvents
                .AsNoTracking()
                .SingleOrDefaultAsync(x => x.IdempotencyKey == idempotencyKey, cancellationToken);

            if (queued is null)
            {
                throw;
            }

            return new SignatureAcceptedDto
            {
                BatchId = batch.BatchId,
                Status = request.Status,
                OutboxEventId = queued.Id,
                IdempotencyKey = idempotencyKey,
                AnchorStatus = batch.AnchorStatus,
                AlreadyQueued = true
            };
        }

        _logger.LogInformation(
            "Queued checkpoint {Status} for {BatchId} signer={Signer} nonce={Nonce}",
            request.Status,
            batch.BatchId,
            signer,
            request.Nonce);

        return new SignatureAcceptedDto
        {
            BatchId = batch.BatchId,
            Status = request.Status,
            OutboxEventId = outbox.Id,
            IdempotencyKey = idempotencyKey,
            AnchorStatus = batch.AnchorStatus,
            AlreadyQueued = false
        };
    }

    public async Task<VerifyResponse> VerifyAsync(VerifyRequest request, CancellationToken cancellationToken)
    {
        var batchId = NormalizeBatchId(request.BatchId);
        var batch = await _db.Batches
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.BatchId == batchId, cancellationToken);

        if (batch is null)
        {
            throw new ApiException(404, $"Batch {batchId} was not found.");
        }

        var response = new VerifyResponse
        {
            BatchId = batch.BatchId,
            BatchCode = batch.BatchCode,
            DbDocHash = batch.DocHash,
            DbMerkleRoot = batch.MerkleRoot
        };

        var verifiedInput = false;
        bool? docHashMatch = null;
        bool? certificateMatch = null;

        if (!string.IsNullOrWhiteSpace(request.MetadataJson))
        {
            string canonical;
            try
            {
                canonical = _canonical.Canonicalize(request.MetadataJson);
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException)
            {
                throw new ApiException(400, $"metadataJson is not valid canonical JSON: {ex.Message}");
            }

            var hash = HashingService.Sha256Hex(canonical);
            docHashMatch = string.Equals(hash, batch.DocHash, StringComparison.OrdinalIgnoreCase);
            verifiedInput = true;
        }

        if (request.File is not null)
        {
            if (request.File.Length == 0)
            {
                throw new ApiException(400, "file is empty.");
            }

            var bytes = await ReadFileAsync(request.File, cancellationToken);
            var isJson = request.File.FileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                || (request.File.ContentType?.Contains("json", StringComparison.OrdinalIgnoreCase) ?? false);

            if (isJson)
            {
                string text;
                try
                {
                    text = Encoding.UTF8.GetString(bytes);
                }
                catch (Exception ex)
                {
                    throw new ApiException(400, $"Unable to read JSON file: {ex.Message}");
                }

                string canonical;
                try
                {
                    canonical = _canonical.Canonicalize(text);
                }
                catch (Exception ex) when (ex is JsonException or InvalidOperationException)
                {
                    throw new ApiException(400, $"Uploaded JSON is not valid canonical JSON: {ex.Message}");
                }

                var hash = HashingService.Sha256Hex(canonical);
                var match = string.Equals(hash, batch.DocHash, StringComparison.OrdinalIgnoreCase);
                docHashMatch = docHashMatch is null ? match : docHashMatch.Value && match;
            }
            else
            {
                certificateMatch = string.Equals(
                    HashingService.Sha256Hex(bytes),
                    batch.CertificateHash,
                    StringComparison.OrdinalIgnoreCase);
            }

            verifiedInput = true;
        }

        if (!verifiedInput)
        {
            throw new ApiException(400, "Provide metadataJson or file to verify.");
        }

        response.DbDocHashMatch = docHashMatch ?? false;
        response.DbCertificateMatch = certificateMatch;

        try
        {
            var chainCheckpoint = await _chain.GetCheckpointAsync(batch.BatchId, cancellationToken);
            if (chainCheckpoint is null)
            {
                response.OnChainMatch = false;
            }
            else
            {
                response.OnChainDocHash = chainCheckpoint.DocHash;
                response.OnChainMerkleRoot = chainCheckpoint.MerkleRoot;
                response.OnChainStatus = chainCheckpoint.Status;
                response.OnChainActor = chainCheckpoint.Actor;
                response.OnChainTimestamp = chainCheckpoint.Timestamp;
                response.OnChainMatch =
                    string.Equals(chainCheckpoint.DocHash, batch.DocHash, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(chainCheckpoint.MerkleRoot, batch.MerkleRoot, StringComparison.OrdinalIgnoreCase);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "On-chain verification failed for {BatchId}", batch.BatchId);
            response.OnChainError = ex.Message;
            response.OnChainMatch = null;
        }

        return response;
    }

    private static async Task<byte[]> ReadFileAsync(IFormFile file, CancellationToken cancellationToken)
    {
        await using var stream = file.OpenReadStream();
        using var memory = new MemoryStream();
        await stream.CopyToAsync(memory, cancellationToken);
        return memory.ToArray();
    }

    private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static string RequiredString(JsonElement element, string name)
    {
        if (!TryGetProperty(element, name, out var value)
            || value.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(value.GetString()))
        {
            throw new ApiException(400, $"{name} is required.");
        }

        return value.GetString()!.Trim();
    }

    private static string? OptionalString(JsonElement element, string name)
    {
        if (!TryGetProperty(element, name, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var text = value.GetString();
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    private static int RequiredInt(JsonElement element, string name)
    {
        if (!TryGetProperty(element, name, out var value)
            || value.ValueKind != JsonValueKind.Number
            || !value.TryGetInt32(out var number)
            || number <= 0)
        {
            throw new ApiException(400, $"{name} must be a positive integer.");
        }

        return number;
    }

    private static string NormalizeBatchId(string value)
    {
        var normalized = NormalizeHash(value, "batchId");
        return normalized;
    }

    private static string NormalizeHash(string value, string name)
    {
        var text = value.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            text = text[2..];
        }

        if (text.Length != 64 || !text.All(char.IsAsciiHexDigit))
        {
            throw new ApiException(400, $"{name} must be a 32-byte hex value.");
        }

        return "0x" + text.ToLowerInvariant();
    }

    private static BatchSummaryDto MapSummary(Batch batch) => new()
    {
        Id = batch.Id,
        BatchId = batch.BatchId,
        BatchCode = batch.BatchCode,
        SupplierName = batch.SupplierName,
        BuyerName = batch.BuyerName,
        Origin = batch.Origin,
        Destination = batch.Destination,
        Product = batch.Product,
        Quantity = batch.Quantity,
        DocHash = batch.DocHash,
        MerkleRoot = batch.MerkleRoot,
        Status = batch.Status,
        AnchorStatus = batch.AnchorStatus,
        OnChainTxHash = batch.OnChainTxHash,
        CreatedAt = batch.CreatedAt,
        UpdatedAt = batch.UpdatedAt
    };

    private static BatchDetailDto MapDetail(Batch batch) => new()
    {
        Id = batch.Id,
        BatchId = batch.BatchId,
        BatchCode = batch.BatchCode,
        SupplierName = batch.SupplierName,
        BuyerName = batch.BuyerName,
        Origin = batch.Origin,
        Destination = batch.Destination,
        Product = batch.Product,
        Quantity = batch.Quantity,
        DocHash = batch.DocHash,
        MerkleRoot = batch.MerkleRoot,
        Status = batch.Status,
        AnchorStatus = batch.AnchorStatus,
        OnChainTxHash = batch.OnChainTxHash,
        CreatedAt = batch.CreatedAt,
        UpdatedAt = batch.UpdatedAt,
        MetadataJson = batch.MetadataJson,
        CertificateFileName = batch.CertificateFileName,
        CertificateHash = batch.CertificateHash,
        Items = batch.Items
            .OrderBy(x => x.ItemIndex)
            .Select(x => new BatchItemDto
            {
                ItemIndex = x.ItemIndex,
                Sku = x.Sku,
                Description = x.Description,
                Quantity = x.Quantity,
                Unit = x.Unit,
                CanonicalJson = x.CanonicalJson,
                ItemHash = x.ItemHash
            })
            .ToList(),
        Checkpoints = batch.Checkpoints
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .Select(x => new BatchCheckpointDto
            {
                Id = x.Id,
                Status = x.Status,
                MerkleRoot = x.MerkleRoot,
                DocHash = x.DocHash,
                Actor = x.Actor,
                Nonce = x.Nonce,
                Deadline = x.Deadline,
                Signature = x.Signature,
                AnchorStatus = x.AnchorStatus,
                TxHash = x.TxHash,
                CreatedAt = x.CreatedAt
            })
            .ToList()
    };
}
