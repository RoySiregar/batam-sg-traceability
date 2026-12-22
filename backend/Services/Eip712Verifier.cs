using System.Numerics;
using BatamSg.Api.Domain;
using BatamSg.Api.Options;
using Microsoft.Extensions.Options;
using Nethereum.ABI.EIP712;
using Nethereum.ABI.FunctionEncoding.Attributes;
using Nethereum.Signer.EIP712;
using Eip712Domain = Nethereum.ABI.EIP712.Domain;

namespace BatamSg.Api.Services;

[Struct("Checkpoint")]
public sealed class CheckpointTypedData
{
    [Parameter("bytes32", "batchId", 1)]
    public string BatchId { get; set; } = string.Empty;

    [Parameter("bytes32", "merkleRoot", 2)]
    public string MerkleRoot { get; set; } = string.Empty;

    [Parameter("bytes32", "docHash", 3)]
    public string DocHash { get; set; } = string.Empty;

    [Parameter("uint8", "status", 4)]
    public int Status { get; set; }

    [Parameter("uint256", "nonce", 5)]
    public BigInteger Nonce { get; set; }

    [Parameter("uint256", "deadline", 6)]
    public BigInteger Deadline { get; set; }
}

public sealed class Eip712Verifier
{
    private readonly BlockchainOptions _options;
    private readonly ILogger<Eip712Verifier> _logger;

    public Eip712Verifier(IOptions<BlockchainOptions> options, ILogger<Eip712Verifier> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>Recovers the signer address, or null if the signature is invalid.</summary>
    public string? RecoverSigner(
        string batchId,
        string merkleRoot,
        string docHash,
        BatchStatus status,
        long nonce,
        long deadline,
        string signature)
    {
        try
        {
            var message = new CheckpointTypedData
            {
                BatchId = batchId,
                MerkleRoot = merkleRoot,
                DocHash = docHash,
                Status = (int)status,
                Nonce = new BigInteger(nonce),
                Deadline = new BigInteger(deadline)
            };

            var domain = new Eip712Domain
            {
                Name = _options.DomainName,
                Version = _options.DomainVersion,
                ChainId = _options.ChainId,
                VerifyingContract = _options.ContractAddress
            };

            var typedData = new TypedData<Eip712Domain>
            {
                Domain = domain,
                Types = MemberDescriptionFactory.GetTypesMemberDescription(
                    typeof(Eip712Domain),
                    typeof(CheckpointTypedData)),
                PrimaryType = "Checkpoint"
            };

            return Eip712TypedDataSigner.Current.RecoverFromSignatureV4(message, typedData, signature);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "EIP-712 signature recovery failed for batch {BatchId}", batchId);
            return null;
        }
    }
}

