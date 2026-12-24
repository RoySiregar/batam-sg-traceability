# ADR-002: Transactional outbox, retries, idempotency, and reconciliation

- **Status:** Accepted
- **Date:** 2026-12-22
- **Context:** Reliable on-chain anchoring from an HTTP API
- **Related:** `backend/Workers/OutboxWorker.cs`, `backend/Domain/OutboxEvent.cs`, `backend/Services/BatchService.cs`, `backend/Services/Chain/NethereumBatchRegistryClient.cs`

## Context

`POST /api/batches/{batchId}/signatures` must accept an operator signature quickly while an EVM
transaction is slow, can time out, can revert, and can be retried. The API must not lose a
signature if the RPC is down, and it must not anchor the same transition twice if the response is
lost after the transaction was accepted.

A direct "signature request → RPC send" path has failure modes:

- RPC timeout after the transaction was broadcast;
- nonce reuse / duplicate submission;
- process crash between DB write and transaction;
- concurrent workers claiming the same work;
- on-chain reverts (bad role, expired deadline, wrong nonce, skipped status).

## Decision

Use a **transactional outbox** persisted in PostgreSQL.

### Write path

`BatchService.SubmitSignatureAsync` performs these writes atomically:

1. Validate the batch, next status, hashes, deadline, EIP-712 signer, and role.
2. Insert `BatchCheckpoint` and `OutboxEvent` in the same EF Core `SaveChanges`.
3. Use a unique idempotency key:

   ```text
   {batchId}:{statusNumber}:{nonce}
   ```

   A duplicate request returns the existing event (`alreadyQueued: true`, HTTP 200) instead of
   creating a second anchor.

The HTTP response is `202 Accepted` once the event is durable; anchoring happens asynchronously.

### Claim path

`OutboxWorker` claims due rows inside a transaction:

```sql
SELECT * FROM outbox_events
WHERE (status = 'PENDING' AND next_attempt_at <= now())
   OR (status = 'PROCESSING' AND locked_until < now())
ORDER BY created_at
LIMIT @batchSize
FOR UPDATE SKIP LOCKED
```

Claimed events become `PROCESSING` with `locked_until = now + Outbox:LockSeconds`. This prevents
two workers from processing the same event and recovers events abandoned by a crashed worker.

### Process path

For each event:

1. **Reconcile first** — call `checkpointOf(batchId)`.
   - If the on-chain status is at least the requested status and the on-chain `docHash`/
     `merkleRoot` match the event payload, mark the event confirmed without resubmitting.
   - This handles RPC timeouts where the transaction was accepted but the receipt was not observed.
2. Otherwise call `recordCheckpoint` through `IBatchRegistryClient`.
3. On success: mark `OutboxEvent` and the corresponding `BatchCheckpoint`/`Batch` as `CONFIRMED`;
   store the tx hash.
4. On failure: increment `Attempts`, limit the error text, and either:
   - return to `PENDING` with `next_attempt_at = now + min(BaseDelaySeconds * 2^(attempts-1), MaxDelaySeconds)`,
     leaving the batch `PENDING_ANCHOR`; or
   - after `MaxAttempts`, mark event/batch/checkpoint `FAILED`.

### Replay and nonce protection

The contract maintains `nonces(address)` per signer and requires the signed nonce to equal the
current value; a successful transition increments it. Replaying a signature therefore fails with
`InvalidNonce`. This is independent of outbox retries and is the final on-chain idempotency guard.

### Reorg / finality handling

The MVP waits for a transaction **receipt** but does not wait for a configurable confirmation depth.
A reorg could theoretically change the latest checkpoint. Reconciliation on retry and the public
verifier's fresh `checkpointOf` read reduce the impact, but production deployments should add:

- a required confirmation count before marking `CONFIRMED`;
- a re-check of `checkpointOf` after the confirmation window;
- alerting for tx status changes or `FAILED` anchors.

## Alternatives considered

1. **Send transaction inside the HTTP request**
   - Rejected: slow API, lost signatures on RPC failure, hard to retry safely.
2. **Fire-and-forget background task without persistence**
   - Rejected: lost work on process restart.
3. **At-least-once delivery without idempotency**
   - Rejected: duplicate transactions, nonce collisions, user-visible confusion.
4. **Database polling with `UPDATE ... WHERE status='PENDING'` claim**
   - Viable, but `FOR UPDATE SKIP LOCKED` gives clearer multi-worker behavior.
5. **Exactly-once delivery**
   - Not offered by the transport/chain; the design provides **effectively-once** behavior through
     idempotency keys, on-chain nonces, and reconciliation.

## Consequences

### Positive

- Signature acceptance is fast and durable.
- RPC outages/timeouts do not lose work.
- Workers can run concurrently without double-claiming.
- Retries are bounded and observable.
- Reconciliation avoids unnecessary duplicate submissions.
- On-chain nonce/role/sequence checks remain the final authority.

### Negative / risks

- Anchoring is eventually consistent; the batch is `PENDING_ANCHOR` until confirmation.
- If the relayer key or RPC remains unavailable beyond `MaxAttempts`, manual intervention is needed.
- The MVP has no dead-letter UI or automatic retry-reset endpoint; operators must inspect
  `outbox_events` / `Batch.AnchorStatus`.
- A single-receipt policy is not reorg-proof; confirmation depth is a production hardening item.
- The outbox processor and API share a database; DB outages stop both writes and anchoring.
