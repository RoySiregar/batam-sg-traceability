# Batam–Singapore Batch & Compliance Traceability Portal

Production-grade MVP monorepo for cross-border batch and compliance traceability between Batam
and Singapore. Heavy files, raw metadata, and audit history stay **off-chain**; only cryptographic
integrity proofs and lifecycle state transitions are anchored **on-chain**.

> **Phase status:** Phase 1 (contracts), Phase 2 (backend), Phase 3 (frontend), and Phase 4
> (documentation) are complete for this MVP.

## 1. Architecture & data flow

```text
┌──────────────────────┐        multipart metadata + certificate        ┌──────────────────────────┐
│  Next.js frontend    │ ────────────────────────────────────────────▶ │  ASP.NET Core API        │
│  /batches            │                                               │  /api/batches            │
│  /approvals          │ ◀──────────── JSON / status / hashes ──────── │  /api/batches/{id}/...   │
│  /verify/[batchId]   │                                               │  /api/verify  /health    │
└──────────┬───────────┘                                               └───────┬────────┬─────────┘
           │ Wagmi/Viem read checkpointOf / nonces                             │        │
           │                                                                   │        │
           ▼                                                                   ▼        ▼
┌──────────────────────┐                                               ┌─────────────┐ ┌─────────────┐
│ BatchRegistry        │ ◀──── recordCheckpoint (relayer tx) ───────── │ OutboxWorker│ │ PostgreSQL  │
│ Base Sepolia/Anvil   │                                               │ retry/claim │ │ + Storage/  │
│ hashes + status only │                                               └─────────────┘ └─────────────┘
└──────────────────────┘
```

**Data flow**

1. Supplier submits metadata + certificate to `POST /api/batches`.
2. Backend canonicalizes JSON, computes `docHash` (SHA-256) and `merkleRoot` (batch items),
   stores metadata, certificate, and item hashes in PostgreSQL/local storage, and marks the batch
   `PENDING_ANCHOR`.
3. QC / customs-exporter / buyer sign an EIP-712 `Checkpoint` for the next status.
4. `POST /api/batches/{batchId}/signatures` verifies the signer/role, stores the checkpoint, and
   writes an outbox event in the same database transaction.
5. `OutboxWorker` claims pending events, reconciles against the chain, and sends
   `recordCheckpoint` via the configured relayer. On success it marks the batch/checkpoint
   `CONFIRMED`; on failure it retries with exponential backoff, then `FAILED`.
6. Anyone can verify a batch at `/verify/[batchId]` without a wallet: QR link, off-chain metadata,
   on-chain proof match, and drag-and-drop re-hash.

## 2. Monorepo layout

```text
batam-sg-traceability/
├── contracts/                  # Solidity + Foundry (BatchRegistry.sol, tests, deploy script)
├── backend/                    # ASP.NET Core Web API + EF Core + OutboxWorker
├── frontend/                   # Next.js App Router + Wagmi + Viem + Tailwind
└── docs/adr/                   # Architecture Decision Records
```

## 3. Tech stack

| Layer | Implementation |
|---|---|
| Contracts | Solidity `0.8.24`, Foundry, OpenZeppelin `AccessControl` + `EIP712` + `ECDSA` |
| Chain | Base Sepolia (`84532`) or Anvil (`31337`) |
| Backend | .NET 8 ASP.NET Core, EF Core 8, Npgsql, Nethereum 7.1 |
| Database | PostgreSQL |
| Frontend | Next.js 16 App Router, React 19, Tailwind CSS 4, Wagmi 3, Viem 2 |
| Storage | Local filesystem (`backend/Storage/`), replaceable by S3-like storage |

## 4. Integrity specification (must match byte-for-byte)

### 4.1 Canonical JSON

Implemented in `backend/Services/CanonicalJsonService.cs` and
`frontend/src/lib/canonicalJson.ts`.

Rules:

- Object keys sorted **ordinal** (case-sensitive).
- No insignificant whitespace; compact output.
- Arrays keep their submitted order.
- Strings are JSON-escaped.
- Numbers:
  - integers written as digits;
  - decimals without trailing zeros;
  - exponent notation is **not** part of the supported canonical subset.
- Duplicate object keys are rejected by the backend parser path.
- Use **integer quantities** in metadata (the API validates positive integers).

`docHash` is:

```text
docHash = "0x" + lowercase_hex(SHA-256(UTF-8(canonical metadata JSON)))
```

The server does **not** add `batchId` or `batchCode` to the submitted canonical metadata; the
canonical document is exactly what the caller submits.

### 4.2 Merkle tree of batch items

Every item is canonicalized independently (`canonical item JSON`), then:

```text
leafHash = SHA-256(0x00 || UTF-8(canonical item JSON))
nodeHash = SHA-256(0x01 || left || right)
```

- If a level has an odd number of nodes, the last node is duplicated.
- If there is exactly one item, the root is its leaf hash.
- Empty item lists are rejected.
- `itemHash` stored per item is the leaf hash.
- `merkleRoot` is the final 32-byte root, `0x`-prefixed lowercase hex.

### 4.3 Certificate

The uploaded certificate is stored off-chain. Its separate SHA-256 is stored as
`certificateHash`; it is not the on-chain `docHash`. JSON uploads to `/api/verify` are
canonicalized and compared to `docHash`; non-JSON files are hashed as-is and compared to
`certificateHash`.

### 4.4 Batch identifiers

- `batchId`: server-generated random 32-byte value, serialized as `0x` + 64 hex. This is the
  on-chain `bytes32` key used by the contract and EIP-712.
- `batchCode`: human-readable code such as `BATCH-2026-0001` (optional input; generated when
  omitted). It is not used as the on-chain key.

## 5. EIP-712 specification

### 5.1 Domain

```text
name              = "BatchRegistry"
version           = "1"
chainId           = configured target chain id (84532 Base Sepolia / 31337 Anvil)
verifyingContract = deployed BatchRegistry address
```

### 5.2 Typed data

```text
Checkpoint(
  bytes32 batchId,
  bytes32 merkleRoot,
  bytes32 docHash,
  uint8   status,
  uint256 nonce,
  uint256 deadline
)
```

Field order matters. `status` is the numeric enum:

| Value | Status |
|---:|---|
| 0 | `Created` |
| 1 | `QCPassed` |
| 2 | `ExportCleared` |
| 3 | `Delivered` |

### 5.3 Contract call and replay protection

The contract entry point is:

```solidity
recordCheckpoint(
  bytes32 batchId,
  bytes32 merkleRoot,
  bytes32 docHash,
  uint8   status,
  uint256 nonce,
  uint256 deadline,
  bytes   signature
)
```

`nonce` and `deadline` are explicit parameters in addition to the signature. They are required
to rebuild the EIP-712 digest and enforce replay/expiry checks (the earlier short signature sketch
omitted them and could not verify those values).

- `nonces(address)` is a sequential per-signer nonce.
- The signature nonce must equal the signer's current nonce; it increments after a successful
  transition. A replay of the same signature fails with `InvalidNonce`.
- `deadline` is a Unix timestamp; expired signatures fail with `SignatureExpired`.
- The relayer (`msg.sender`) may be any account; authorization comes from the recovered signer's
  role. The contract validates role and sequential status.
- `CheckpointRecorded` is emitted for every transition; `SettlementEligible(batchId, buyer)` is
  emitted when status reaches `Delivered`.

### 5.4 Role mapping (MVP)

| Transition | Required signer role | Contract role |
|---|---|---|
| `Created` | Supplier | `SUPPLIER_ROLE` |
| `QCPassed` | QC | `QC_ROLE` |
| `ExportCleared` | Exporter / customs sign-off | `SUPPLIER_ROLE` |
| `Delivered` | Buyer | `BUYER_ROLE` |

`DEFAULT_ADMIN_ROLE` is granted to the deployer and can grant/revoke roles. For production use a
multisig as admin and separate role signers.

## 6. Lifecycle and outbox

### 6.1 Batch lifecycle

```text
Created ──▶ QCPassed ──▶ ExportCleared ──▶ Delivered
```

The backend accepts only the **next** status based on the latest checkpoint
(`BatchService.SubmitSignatureAsync`). The contract enforces the same sequence independently.

### 6.2 Statuses

Batch/checkpoint anchor status (`AnchorStatus`):

```text
PENDING_ANCHOR ──▶ CONFIRMED
        └────────▶ FAILED
```

Outbox event status (`OutboxStatus`):

```text
PENDING ──▶ PROCESSING ──▶ CONFIRMED
                    └────▶ FAILED
```

### 6.3 Transactional outbox

`BatchService` writes the checkpoint and outbox event in the same EF Core save. The unique
`IdempotencyKey` is:

```text
{batchId}:{statusNumber}:{nonce}
```

`OutboxWorker` (`backend/Workers/OutboxWorker.cs`):

1. Opens a transaction and claims due events with:

   ```sql
   SELECT * FROM outbox_events
   WHERE (status = 'PENDING' AND next_attempt_at <= now())
      OR (status = 'PROCESSING' AND locked_until < now())
   ORDER BY created_at
   LIMIT @batchSize
   FOR UPDATE SKIP LOCKED
   ```

2. Marks claimed events `PROCESSING` with `locked_until = now + LockSeconds`.
3. Reconciles before sending: reads `checkpointOf(batchId)`; if the on-chain status is at least
   the requested status and `docHash`/`merkleRoot` match, it marks the event confirmed without
   resubmitting.
4. Otherwise sends `recordCheckpoint` through the configured chain client (500,000 gas limit,
   confirmation timeout).
5. Success: event `CONFIRMED`, batch/checkpoint `CONFIRMED`, stores tx hash.
6. Failure: increments attempts and computes backoff:

   ```text
   delay = min(BaseDelaySeconds * 2^(attempts-1), MaxDelaySeconds)
   ```

   Until `MaxAttempts`, the event returns to `PENDING` and the batch remains `PENDING_ANCHOR`;
   at/after `MaxAttempts`, event/batch/checkpoint become `FAILED`.
7. Reconciliation on retry handles RPC timeouts where a transaction was accepted but the receipt
   was not observed.

**Reorg note:** the current MVP confirms on a single transaction receipt. It does not wait for a
configurable confirmation depth. For production, add a confirmation-depth policy and re-check
`checkpointOf` before treating an anchor as final.

## 7. API reference

Base URL: `http://localhost:5080` (development). Swagger: `/swagger`.

| Method | Path | Purpose | Success |
|---|---|---|---|
| POST | `/api/batches` | Create batch from multipart metadata + certificate | `201` |
| GET | `/api/batches` | List batches (summary) | `200` |
| GET | `/api/batches/{batchId}` | Full batch, items, checkpoints | `200` |
| POST | `/api/batches/{batchId}/signatures` | Verify EIP-712 signature and enqueue checkpoint | `202` (or `200` idempotent) |
| POST | `/api/verify` | Re-hash JSON/file and compare DB + on-chain | `200` |
| GET | `/health` | Service/DB health | `200`/`503` |

### 7.1 `POST /api/batches` (`multipart/form-data`)

Fields:

| Field | Type | Required | Notes |
|---|---|---|---|
| `metadata` | text/JSON string | yes | Batch metadata object |
| `certificate` | file | yes | ≤ 20 MB dummy certificate |

Metadata required fields:

| Field | Type | Required | Notes |
|---|---|---|---|
| `supplierName` | string | yes | |
| `buyerName` | string | yes | |
| `product` | string | yes | |
| `quantity` | positive integer | yes | |
| `items` | array | yes | at least one item |
| `batchCode` | string | no | generated if omitted |
| `origin` | string | no | default `Batam` |
| `destination` | string | no | default `Singapore` |

Each item requires `sku`, `quantity`; `description` optional; `unit` defaults to `pcs`.

Response `201` contains batch summary/detail including `batchId`, `batchCode`, `docHash`,
`merkleRoot`, `certificateHash`, `status: "Created"`, `anchorStatus: "PENDING_ANCHOR"`.

### 7.2 `POST /api/batches/{batchId}/signatures`

JSON body:

```json
{
  "status": "QCPassed",
  "merkleRoot": "0x...",
  "docHash": "0x...",
  "nonce": 0,
  "deadline": 1797900000,
  "signature": "0x..."
}
```

- `status` accepts enum names or integer values (JSON converter).
- The backend verifies the EIP-712 signer, expects the next sequential status, checks
  `docHash`/`merkleRoot` against the stored batch, checks deadline, and enforces role address
  configuration.
- A duplicate `batchId:status:nonce` returns `200` with `alreadyQueued: true`.
- New event returns `202` with `outboxEventId`, `idempotencyKey`, and `anchorStatus`.

### 7.3 `POST /api/verify` (`multipart/form-data`)

Fields:

| Field | Type | Required |
|---|---|---|
| `batchId` | string | yes |
| `metadataJson` | JSON string | one of `metadataJson`/`file` |
| `file` | file | one of `metadataJson`/`file` |

Response includes `dbDocHashMatch`, `dbCertificateMatch` (certificate files), `onChainMatch`,
off-chain hashes, on-chain checkpoint fields when available, and `onChainError` if RPC fails.
The verifier remains usable off-chain when RPC is unavailable.

### 7.4 Health

`GET /health` returns `200 {"status":"ok","db":"up"}` or `503` when the database cannot be
reached.

## 8. Full-stack setup

### Prerequisites

- .NET 8 SDK
- Node.js 22+ and npm
- PostgreSQL (local example: port `5433`)
- Foundry (`forge`, `anvil`, `cast`)
- Git

### 8.1 PostgreSQL

```bash
createdb -h localhost -p 5433 -U postgres batam_sg_traceability
# or: psql -h localhost -p 5433 -U postgres -c 'CREATE DATABASE batam_sg_traceability;'
```

Development connection string (already in `backend/appsettings.Development.json`):

```text
Host=localhost;Port=5433;Database=batam_sg_traceability;Username=postgres
```

### 8.2 Contracts

```bash
cd contracts
forge install --no-commit foundry-rs/forge-std
forge install --no-commit OpenZeppelin/openzeppelin-contracts
forge test -vvv
```

### 8.3 Backend

```bash
cd backend
dotnet restore
dotnet ef database update
dotnet run
# Swagger: http://localhost:5080/swagger
```

Development defaults to `Blockchain:Mode=Fake`, so no RPC is required. See
`backend/.env.example` for production/real-chain environment variables. The backend reads
standard ASP.NET Core environment variables (for example `ConnectionStrings__Default`,
`Blockchain__Mode`); the `.env.example` file is a reference — export variables in your shell or
hosting platform.

### 8.4 Frontend

```bash
cd frontend
npm install
cp .env.example .env.local
npm run dev
# http://localhost:3000/batches
```

`NEXT_PUBLIC_API_BASE_URL` defaults to `http://localhost:5080`. Set chain/RPC/contract in
`.env.local`. Without a contract, `/batches` and `/verify` still run with demo fallback data;
signing is disabled.

## 9. Full-stack E2E runbook (Anvil)

1. Start Anvil:

   ```bash
   anvil --port 8545
   ```

2. Deploy and grant roles (from `contracts/`; separate terminal):

   ```bash
   export PRIVATE_KEY=<anvil-or-test-deployer-key>
   export SUPPLIER_ADDRESS=<supplier-address>
   export QC_ADDRESS=<qc-address>
   export BUYER_ADDRESS=<buyer-address>
   forge script script/Deploy.s.sol:Deploy \
     --rpc-url http://127.0.0.1:8545 \
     --broadcast
   ```

   Record the deployed `BatchRegistry` address. The deploy script grants `SUPPLIER_ROLE`,
   `QC_ROLE`, and `BUYER_ROLE`.

3. Run the backend in real-chain mode (PowerShell example):

   ```powershell
   $env:ConnectionStrings__Default='Host=localhost;Port=5433;Database=batam_sg_traceability;Username=postgres'
   $env:Blockchain__Mode='Nethereum'
   $env:Blockchain__RpcUrl='http://127.0.0.1:8545'
   $env:Blockchain__ChainId='31337'
   $env:Blockchain__ContractAddress='<deployed-address>'
   $env:Blockchain__ExecutorPrivateKey='<relayer-private-key>'
   $env:Blockchain__SupplierAddress='<supplier-address>'
   $env:Blockchain__QcAddress='<qc-address>'
   $env:Blockchain__BuyerAddress='<buyer-address>'
   dotnet run
   ```

4. Configure `frontend/.env.local`:

   ```env
   NEXT_PUBLIC_API_BASE_URL=http://localhost:5080
   NEXT_PUBLIC_CHAIN_ID=31337
   NEXT_PUBLIC_RPC_URL=http://127.0.0.1:8545
   NEXT_PUBLIC_CONTRACT_ADDRESS=<deployed-address>
   NEXT_PUBLIC_SITE_URL=http://localhost:3000
   NEXT_PUBLIC_SUPPLIER_ADDRESS=<supplier-address>
   NEXT_PUBLIC_QC_ADDRESS=<qc-address>
   NEXT_PUBLIC_BUYER_ADDRESS=<buyer-address>
   ```

5. Start the frontend:

   ```bash
   cd frontend
   npm run dev
   ```

6. Browser E2E:

   - Open `/batches`, create/prepare a batch via API or use seeded/demo data.
   - Add the Anvil network to the injected wallet (`RPC http://127.0.0.1:8545`, chain id `31337`).
   - Use the supplier/QC/buyer key for the relevant step in `/approvals`.
   - Sign `Created → QCPassed → ExportCleared → Delivered` sequentially. Each signer must match
     the configured role address, and the nonce must equal the on-chain `nonces(signer)`.
   - Watch the checkpoint move `PENDING_ANCHOR → CONFIRMED` after the outbox worker sends the tx.
   - Open `/verify/{batchId}` without a wallet: QR link, on-chain `docHash`/`merkleRoot` match,
     and drag-and-drop JSON/certificate re-hash.

> Fund the relayer account with test ETH for gas. For Base Sepolia use chain id `84532` and a
> funded relayer key.

## 10. Base Sepolia deployment checklist

- [ ] Contracts compiled and tested (`forge test -vvv`).
- [ ] Deploy with `forge script script/Deploy.s.sol:Deploy --rpc-url $BASE_SEPOLIA_RPC_URL --broadcast`.
- [ ] Grant `SUPPLIER_ROLE`, `QC_ROLE`, `BUYER_ROLE` to the intended addresses (deploy script does this).
- [ ] Optionally verify the contract on Basescan.
- [ ] Configure backend environment (DB, RPC, contract, relayer key, roles, CORS).
- [ ] Apply EF migrations (`dotnet ef database update`) against the production database.
- [ ] Configure frontend env (`NEXT_PUBLIC_API_BASE_URL`, chain `84532`, RPC, contract, site URL).
- [ ] HTTPS + CORS restricted to the frontend origin.
- [ ] Executor private key stored in a secret manager, never in git.
- [ ] Smoke test: create batch → signature → outbox confirmed → on-chain checkpoint → `/verify`.
- [ ] Add confirmation-depth/reorg policy and monitoring before high-value production use.

## 11. Trust assumptions

- **Operator input:** QC, exporter/customs, and buyer decisions are authorized by their EIP-712
  signatures. The system does not verify the physical truth of the inspection or shipment; it
  records who attested what.
- **Signer key custody:** role signers must protect their keys. A compromised signer can authorize
  a valid transition for its role.
- **Backend/DB:** the backend controls the database, file storage, role-address configuration, and
  relayer key. A compromised backend can withhold or alter off-chain data; on-chain hashes detect
  tampering after the fact, but the backend still controls availability and what it submits.
- **RPC/oracle:** the relayer trusts the configured RPC endpoint for receipt/status. A malicious or
  faulty RPC can delay/falsify reads; use a reputable provider and reconciliation.
- **Relayer:** `msg.sender` is not the role signer; any relayer with a valid signature can submit.
  The signature and role check authorize the transition.
- **EOA only:** the MVP uses ECDSA EOA signatures. EIP-1271 smart-contract wallets are not
  supported yet.
- **Admin key:** `DEFAULT_ADMIN_ROLE` can grant/revoke roles. Use a multisig and protect it.
- **No PII on-chain:** only hashes, status, actor address, nonce, and timestamp are anchored.
  Documents and metadata stay off-chain and are subject to your privacy policy.
- **Public ingestion:** `POST /api/batches` currently has no API key/rate limit; deploy behind a
  trusted network or add authentication/rate limiting for production.

## 12. Verification evidence (from implementation)

- Contracts: `forge test -vvv` → **12 passed / 0 failed**.
- Backend: `dotnet build` → **0 warnings / 0 errors**.
- Frontend: `npm run lint` → **0 errors**; `npm run build` → **success**; routes `/`, `/batches`,
  `/approvals`, `/verify/[batchId]` returned `200`.
- Real-chain Anvil run: full lifecycle `Created → QCPassed → ExportCleared → Delivered` anchored
  with confirmed transactions; `/api/verify` returned `onChainMatch: true`.

## 13. Environment examples & ADRs

- [`contracts/.env.example`](contracts/.env.example)
- [`backend/.env.example`](backend/.env.example)
- [`frontend/.env.example`](frontend/.env.example)
- [`docs/adr/001-offchain-vs-onchain.md`](docs/adr/001-offchain-vs-onchain.md)
- [`docs/adr/002-outbox-retry-idempotency.md`](docs/adr/002-outbox-retry-idempotency.md)

## 14. Core principle

- **Off-chain:** raw documents, images, metadata, audit logs, outbox events (PostgreSQL + storage).
- **On-chain:** `docHash`, `merkleRoot`, status transitions, actor, nonce, timestamp.

Do not put PII or heavy files on-chain.
