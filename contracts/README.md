# BatchRegistry (Phase 1)

Solidity contract + Foundry tests for anchoring batch checkpoints on-chain.

## What is on-chain
- `merkleRoot` and `docHash` (integrity proofs only)
- `status` lifecycle: `Created → QCPassed → ExportCleared → Delivered`
- `actor`, `timestamp`, `nonce`
- Events: `CheckpointRecorded`, `SettlementEligible`

Heavy files and raw metadata stay off-chain (Phase 2 backend/DB).

## Roles (MVP)
| Status | Required signer role |
|---|---|
| `Created` | `SUPPLIER_ROLE` |
| `QCPassed` | `QC_ROLE` |
| `ExportCleared` | `SUPPLIER_ROLE` (exporter clears export) |
| `Delivered` | `BUYER_ROLE` |

`DEFAULT_ADMIN_ROLE` is granted to the deployer and can grant/revoke the roles.

## EIP-712 checkpoint
Typed data:

```text
Checkpoint(bytes32 batchId,bytes32 merkleRoot,bytes32 docHash,uint8 status,uint256 nonce,uint256 deadline)
```

Domain: `name="BatchRegistry"`, `version="1"`, `chainId`, `verifyingContract`.

> Important: `recordCheckpoint` takes explicit `nonce` and `deadline` in addition to the
> signature. They are required to reconstruct the EIP-712 digest; the original short signature
> sketch omitted them and could not verify nonce/deadline.

The caller can be a relayer. Authorization comes from the recovered signer's role.

## Setup (Foundry)
Windows: use WSL2 or Git Bash; Foundry does not run natively in cmd/PowerShell for all tools.

```bash
# Install Foundry
curl -L https://foundry.paradigm.xyz | bash
foundryup

cd contracts
forge install --no-commit foundry-rs/forge-std
forge install --no-commit OpenZeppelin/openzeppelin-contracts

forge test -vvv
```

If GitHub is blocked, install dependencies later on an unrestricted network. `lib/` is required.

## Test coverage
- valid sequential lifecycle
- invalid state skips
- unauthorized signer
- expired deadline
- replayed signature / nonce mismatch
- missing batch, zero batch id, zero proof, invalid status, duplicate creation
- `CheckpointRecorded` + `SettlementEligible` events

## Deploy (Base Sepolia)
```bash
cp .env.example .env
# fill PRIVATE_KEY, RPC, role addresses (never commit .env)

forge script script/Deploy.s.sol:Deploy \
  --rpc-url "$BASE_SEPOLIA_RPC_URL" \
  --broadcast
```

PowerShell equivalent:
```powershell
forge script script/Deploy.s.sol:Deploy --rpc-url $env:BASE_SEPOLIA_RPC_URL --broadcast
```

## Trust assumptions (Phase 1)
- Signers are EOAs; EIP-1271 smart-contract wallets are not supported yet.
- A valid signature can be submitted by any relayer. It authorizes exactly one transition/nonce.
- On-chain code enforces role + sequence; off-chain metadata integrity depends on `docHash`/`merkleRoot`
  being computed correctly by backend/frontend (Phase 2/3).
- Admin key can grant/revoke roles; protect it with a multisig in production.
