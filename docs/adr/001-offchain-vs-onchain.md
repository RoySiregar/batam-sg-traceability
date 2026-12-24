# ADR-001: Keep heavy files, metadata, and audit logs off-chain

- **Status:** Accepted
- **Date:** 2026-12-22
- **Context:** Batam–Singapore cross-border batch traceability MVP
- **Related:** `contracts/src/BatchRegistry.sol`, `backend/Services/CanonicalJsonService.cs`, `backend/Services/MerkleService.cs`, `backend/Data/AppDbContext.cs`

## Context

The portal must preserve evidence for manufacturing, QC, export clearance, and delivery while
remaining affordable and practical to operate. A single batch can include:

- certificate documents and future images;
- product/consignment metadata;
- item-level details;
- multiple operator sign-offs and audit events;
- anchors and retry history.

Writing these directly to an EVM chain would be expensive, immutable in ways that conflict with
privacy/retention requirements, and unnecessary for verification if the integrity proof is
anchored.

## Decision

Keep the following **off-chain** in PostgreSQL and local/S3-compatible storage:

- raw metadata and canonical metadata JSON;
- certificate files and any future images/documents;
- item rows and their canonical JSON;
- checkpoint history (actor, signature, nonce, deadline, status);
- outbox events, retry errors, and operational audit logs.

Anchor only the minimum **on-chain** in `BatchRegistry`:

- `docHash` — SHA-256 of canonical metadata JSON;
- `merkleRoot` — Merkle root of canonical batch items;
- current `BatchStatus` (sequential `Created → QCPassed → ExportCleared → Delivered`);
- signer `actor`, `nonce`, `timestamp`;
- integrity events (`CheckpointRecorded`, `SettlementEligible`).

The backend computes the hashes before the first anchoring. The frontend recomputes the same
canonical JSON/hash for the public verifier. The contract stores only the latest checkpoint per
`batchId`; the full checkpoint/audit history remains off-chain.

## Alternatives considered

1. **Put documents and metadata fully on-chain**
   - Rejected: cost, size limits, PII/retention issues, and irreversible disclosure.
2. **Store encrypted blobs on-chain**
   - Rejected for MVP: still expensive, key management complexity, and metadata leakage.
3. **IPFS/Arweave for documents, no database**
   - Rejected: operational dependence, mutable/availability concerns, and harder compliance
     workflow. Storage can still be swapped later behind `IFileStorage`.
4. **No blockchain; database-only trust**
   - Rejected: no independent integrity/state anchor and no portable proof of operator sign-off.
5. **Hybrid hash anchoring (selected)**
   - Off-chain data + on-chain integrity proofs and signed state transitions.

## Consequences

### Positive

- Low on-chain gas/storage cost.
- PII and heavy files never go on-chain.
- Public verifiers can recompute `docHash`/`merkleRoot` and compare with the chain without a wallet.
- Off-chain history supports audits, retries, and corrections.
- Storage backend can later move from local disk to S3 without changing the chain contract.

### Negative / risks

- The backend and database remain trusted for availability, retention, and what is submitted.
- On-chain verification proves the **hash**, not that a human inspected the physical goods.
- The contract stores only the latest checkpoint; historical checkpoints rely on the off-chain
  database and events/logs.
- Canonicalization must remain identical across backend and frontend; any drift causes false
  mismatches.
- A compromised backend can withhold data; hashes can expose tampering but cannot restore lost
  files.

## Mitigations

- Persist canonical metadata, item hashes, certificate hash, and checkpoint history.
- Enforce sequential state transitions and role signatures on-chain.
- Use `POST /api/verify` and the public verifier to compare DB and on-chain proofs.
- Back up PostgreSQL and certificate storage; monitor `FAILED` anchors.
- Keep role signer keys and the relayer/admin keys in separate custody.
- For production, use a multisig admin and consider erasure/retention procedures that do not
  require deleting on-chain hashes.
