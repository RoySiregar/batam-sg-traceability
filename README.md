# Batam–Singapore Batch & Compliance Traceability Portal

Production-grade MVP monorepo for cross-border batch traceability. Heavy data stays off-chain;
only cryptographic proofs and lifecycle state transitions are anchored on-chain.

## Monorepo layout

```text
batam-sg-traceability/
├── contracts/                  # Phase 1 (done): BatchRegistry.sol + Foundry tests
├── backend/                    # Phase 2: ASP.NET Core API + EF Core + OutboxWorker
├── frontend/                   # Phase 3: Next.js + Wagmi/Viem
└── docs/adr/                   # Phase 4: Architecture Decision Records
```

## Phase status
- [x] **Phase 1** — monorepo scaffold, contract, Foundry tests, deploy script
- [ ] Phase 2 — backend API, EF Core, hashing/Merkle, outbox worker
- [ ] Phase 3 — frontend dashboard, EIP-712 approvals, public verifier
- [ ] Phase 4 — README, ADRs, `.env.example`, trust assumptions

## Phase 1 quickstart (contracts)

```bash
cd contracts
# Install Foundry first: https://book.getfoundry.sh/getting-started/installation
forge install --no-commit foundry-rs/forge-std
forge install --no-commit OpenZeppelin/openzeppelin-contracts
forge test -vvv
```

See [`contracts/README.md`](contracts/README.md) for roles, EIP-712 payload, deploy commands,
and current trust assumptions.

## Core principle
- **Off-chain:** raw documents, images, metadata, audit logs, outbox events (PostgreSQL + storage)
- **On-chain:** `docHash`, `merkleRoot`, status transitions, actor, nonce, timestamp

Do not put PII or heavy files on-chain.
