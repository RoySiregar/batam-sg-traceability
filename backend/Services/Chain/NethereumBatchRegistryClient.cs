using System.Numerics;
using BatamSg.Api.Contracts;
using BatamSg.Api.Options;
using Microsoft.Extensions.Options;
using Nethereum.ABI.FunctionEncoding.Attributes;
using Nethereum.Contracts;
using Nethereum.Hex.HexTypes;
using Nethereum.RPC.Eth.DTOs;
using Nethereum.Web3;
using Nethereum.Web3.Accounts;

namespace BatamSg.Api.Services.Chain;

public sealed class NethereumBatchRegistryClient : IBatchRegistryClient
{
    private const string Abi = """
    [
      {
        "type": "function",
        "name": "recordCheckpoint",
        "stateMutability": "nonpayable",
        "inputs": [
          { "name": "batchId", "type": "bytes32" },
          { "name": "merkleRoot", "type": "bytes32" },
          { "name": "docHash", "type": "bytes32" },
          { "name": "status", "type": "uint8" },
          { "name": "nonce", "type": "uint256" },
          { "name": "deadline", "type": "uint256" },
          { "name": "signature", "type": "bytes" }
        ],
        "outputs": []
      },
      {
        "type": "function",
        "name": "checkpointOf",
        "stateMutability": "view",
        "inputs": [
          { "name": "batchId", "type": "bytes32" }
        ],
        "outputs": [
          {
            "name": "",
            "type": "tuple",
            "components": [
              { "name": "merkleRoot", "type": "bytes32" },
              { "name": "docHash", "type": "bytes32" },
              { "name": "status", "type": "uint8" },
              { "name": "actor", "type": "address" },
              { "name": "timestamp", "type": "uint64" }
            ]
          }
        ]
      }
    ]
    """;

    private readonly BlockchainOptions _options;
    private readonly ILogger<NethereumBatchRegistryClient> _logger;
    private readonly Account _account;
    private readonly Contract _contract;

    public NethereumBatchRegistryClient(
        IOptions<BlockchainOptions> options,
        ILogger<NethereumBatchRegistryClient> logger)
    {
        _options = options.Value;
        _logger = logger;

        if (string.IsNullOrWhiteSpace(_options.RpcUrl))
        {
            throw new InvalidOperationException("Blockchain:RpcUrl is required when Mode=Nethereum.");
        }

        if (string.IsNullOrWhiteSpace(_options.ContractAddress))
        {
            throw new InvalidOperationException("Blockchain:ContractAddress is required when Mode=Nethereum.");
        }

        if (string.IsNullOrWhiteSpace(_options.ExecutorPrivateKey))
        {
            throw new InvalidOperationException("Blockchain:ExecutorPrivateKey is required when Mode=Nethereum.");
        }

        _account = new Account(_options.ExecutorPrivateKey, _options.ChainId);
        var web3 = new Web3(_account, _options.RpcUrl);
        _contract = web3.Eth.GetContract(Abi, _options.ContractAddress);
    }

    public async Task<ChainAnchorResult> RecordCheckpointAsync(
        OutboxCheckpointPayload payload,
        CancellationToken cancellationToken)
    {
        var function = _contract.GetFunction("recordCheckpoint");
        var functionInput = new object[]
        {
            HashingService.HexToBytes(payload.BatchId),
            HashingService.HexToBytes(payload.MerkleRoot),
            HashingService.HexToBytes(payload.DocHash),
            (byte)payload.Status,
            new BigInteger(payload.Nonce),
            new BigInteger(payload.Deadline),
            HashingService.HexToBytes(payload.Signature)
        };

        var sendTask = function.SendTransactionAndWaitForReceiptAsync(
            _account.Address,
            new HexBigInteger(500_000),
            null,
            null,
            functionInput);

        var receipt = await sendTask.WaitAsync(
            TimeSpan.FromSeconds(_options.ConfirmationTimeoutSeconds),
            cancellationToken);

        var success = receipt.Status?.Value == 1;
        _logger.LogInformation(
            "recordCheckpoint tx {TxHash} for {BatchId} status={Status} success={Success}",
            receipt.TransactionHash,
            payload.BatchId,
            payload.Status,
            success);

        return new ChainAnchorResult(receipt.TransactionHash, success);
    }

    public async Task<ChainCheckpoint?> GetCheckpointAsync(
        string batchId,
        CancellationToken cancellationToken)
    {
        var function = _contract.GetFunction("checkpointOf");
        var callTask = function.CallDeserializingToObjectAsync<CheckpointOutput>(HashingService.HexToBytes(batchId));
        var result = await callTask.WaitAsync(
            TimeSpan.FromSeconds(_options.ConfirmationTimeoutSeconds),
            cancellationToken);

        if (result is null || result.Timestamp == 0)
        {
            return null;
        }

        return new ChainCheckpoint(
            HashingService.BytesToHex(result.MerkleRoot),
            HashingService.BytesToHex(result.DocHash),
            result.Status,
            result.Actor,
            (ulong)result.Timestamp);
    }

    [FunctionOutput]
    private sealed class CheckpointOutput
    {
        [Parameter("bytes32", "merkleRoot", 1)]
        public byte[] MerkleRoot { get; set; } = Array.Empty<byte>();

        [Parameter("bytes32", "docHash", 2)]
        public byte[] DocHash { get; set; } = Array.Empty<byte>();

        [Parameter("uint8", "status", 3)]
        public int Status { get; set; }

        [Parameter("address", "actor", 4)]
        public string Actor { get; set; } = string.Empty;

        [Parameter("uint64", "timestamp", 5)]
        public BigInteger Timestamp { get; set; }
    }
}


