namespace BatamSg.Api.Options;

public sealed class BlockchainOptions
{
    /// <summary>Fake (local dev) or Nethereum (real RPC).</summary>
    public string Mode { get; set; } = "Fake";

    public string RpcUrl { get; set; } = string.Empty;

    /// <summary>Base Sepolia = 84532.</summary>
    public long ChainId { get; set; } = 84532;

    public string ContractAddress { get; set; } = string.Empty;

    /// <summary>Relayer key. MUST come from env/secret store; never commit it.</summary>
    public string ExecutorPrivateKey { get; set; } = string.Empty;

    public string SupplierAddress { get; set; } = string.Empty;
    public string QcAddress { get; set; } = string.Empty;
    public string BuyerAddress { get; set; } = string.Empty;

    public string DomainName { get; set; } = "BatchRegistry";
    public string DomainVersion { get; set; } = "1";

    public int ConfirmationTimeoutSeconds { get; set; } = 120;
}
