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
- [x] **Phase 2** — backend API, EF Core, canonical SHA-256/Merkle, outbox worker (Fake + Nethereum; verified on Anvil)
- [x] **Phase 3** — frontend dashboard, EIP-712 approvals, public verifier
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

## Phase 2 quickstart (backend)

Requirements: .NET 8, PostgreSQL, EF CLI.

```bash
cd backend
dotnet restore
dotnet ef database update
dotnet run
# Swagger: http://localhost:5080/swagger
```

Development uses `Blockchain:Mode=Fake` (no RPC needed). For Base Sepolia set env:
`Blockchain__Mode=Nethereum`, `Blockchain__RpcUrl`, `Blockchain__ChainId=84532`,
`Blockchain__ContractAddress`, `Blockchain__ExecutorPrivateKey`, and role addresses.
Never commit the executor private key.

## Phase 3 quickstart (frontend)

```bash
cd frontend
npm install
cp .env.example .env.local
npm run dev
# http://localhost:3000/batches
```

Set `NEXT_PUBLIC_API_BASE_URL` (default `http://localhost:5080`), target chain/RPC, and
`NEXT_PUBLIC_CONTRACT_ADDRESS`. For local Anvil use chain id `31337` and
`NEXT_PUBLIC_RPC_URL=http://127.0.0.1:8545`. Without a contract, `/batches` and `/verify`
work with demo data but signing is disabled.

## Core principle
- **Off-chain:** raw documents, images, metadata, audit logs, outbox events (PostgreSQL + storage)
- **On-chain:** `docHash`, `merkleRoot`, status transitions, actor, nonce, timestamp

Do not put PII or heavy files on-chain.
