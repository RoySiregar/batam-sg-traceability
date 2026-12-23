'use client';

import { useCallback, useEffect, useMemo, useState } from 'react';
import {
  useAccount,
  useChainId,
  useConnect,
  useConnectors,
  useDisconnect,
  useReadContract,
  useSignTypedData,
  useSwitchChain,
} from 'wagmi';
import type { Address, Hex } from 'viem';
import {
  BATCH_STATUS_NAMES,
  batchRegistryAbi,
  nextStatusFrom,
  roleForStatus,
  statusCode,
  statusName,
  STATUS_META,
} from '@/lib/web3/abi';
import {
  chainId,
  chainLabel,
  contractAddress,
  expectedRoleAddress,
  hasContract,
} from '@/lib/web3/config';
import { buildCheckpointTypedData } from '@/lib/web3/eip712';
import {
  fetchBatch,
  fetchBatches,
  submitSignature,
  type BatchDetail,
  type BatchSummary,
  type SignatureResponse,
} from '@/lib/api';
import { dummyBatches, getDummyBatch } from '@/lib/dummy';
import { formatDate, shortHex } from '@/lib/format';
import { StatusBadge } from './StatusBadge';

type Source = 'api' | 'demo';

export function ApprovalsPanel() {
  const [batches, setBatches] = useState<BatchSummary[]>([]);
  const [selected, setSelected] = useState('');
  const [detail, setDetail] = useState<BatchDetail | null>(null);
  const [source, setSource] = useState<Source>('api');
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [signature, setSignature] = useState('');
  const [result, setResult] = useState<SignatureResponse | null>(null);

  const { address, isConnected } = useAccount();
  const { connect, isPending: isConnecting } = useConnect();
  const connectors = useConnectors();
  const { disconnect } = useDisconnect();
  const currentChainId = useChainId();
  const { switchChain, isPending: isSwitching } = useSwitchChain();
  const { signTypedDataAsync } = useSignTypedData();

  const nonceRead = useReadContract({
    address: contractAddress,
    abi: batchRegistryAbi,
    functionName: 'nonces',
    args: address ? ([address] as const) : undefined,
    chainId,
    query: { enabled: Boolean(address && contractAddress) },
  });

  const nonce = typeof nonceRead.data === 'bigint' ? nonceRead.data : 0n;

  const loadBatches = useCallback(async () => {
    setLoading(true);
    try {
      const data = await fetchBatches();
      setBatches(data);
      setSource('api');
      setSelected((current) => current || data[0]?.batchId || '');
    } catch {
      setBatches(dummyBatches);
      setSource('demo');
      setSelected((current) => current || dummyBatches[0]?.batchId || '');
    } finally {
      setLoading(false);
    }
  }, []);

  const refreshBatch = useCallback(async (batchId: string) => {
    try {
      const data = await fetchBatch(batchId);
      setDetail(data);
    } catch {
      const demo = getDummyBatch(batchId);
      if (demo) setDetail(demo);
    }
  }, []);

  useEffect(() => {
    // eslint-disable-next-line react-hooks/set-state-in-effect -- initial async fetch
    void loadBatches();
  }, [loadBatches]);

  useEffect(() => {
    if (!selected) return;
    let cancelled = false;

    void (async () => {
      try {
        const data = await fetchBatch(selected);
        if (!cancelled) setDetail(data);
      } catch {
        const demo = getDummyBatch(selected);
        if (!cancelled && demo) setDetail(demo);
      }
    })();

    return () => {
      cancelled = true;
    };
  }, [selected]);

  const lastStatus = detail?.checkpoints[detail.checkpoints.length - 1]?.status;
  const nextStatus = useMemo(
    () => nextStatusFrom(lastStatus ?? detail?.status),
    [lastStatus, detail?.status]
  );
  const completed = nextStatus === null;
  const status = nextStatus ?? 3;
  const expectedAddress = expectedRoleAddress(status);
  const roleMismatch = Boolean(
    address && expectedAddress && address.toLowerCase() !== expectedAddress.toLowerCase()
  );

  const connector = connectors[0];

  async function onSign() {
    if (!detail) return;
    if (!hasContract || !contractAddress) {
      setError('NEXT_PUBLIC_CONTRACT_ADDRESS is not configured.');
      return;
    }
    if (!isConnected || !address) {
      setError('Connect a wallet first.');
      return;
    }
    if (completed) {
      setError('Batch lifecycle is complete.');
      return;
    }

    setBusy(true);
    setError(null);
    setResult(null);
    setSignature('');

    try {
      const deadline = BigInt(Math.floor(Date.now() / 1000) + 3600);
      const typedData = buildCheckpointTypedData({
        batchId: detail.batchId as Hex,
        merkleRoot: detail.merkleRoot as Hex,
        docHash: detail.docHash as Hex,
        status,
        nonce,
        deadline,
      });

      const signed = await signTypedDataAsync(typedData);
      setSignature(signed);

      const response = await submitSignature(detail.batchId, {
        status: statusName(status),
        merkleRoot: detail.merkleRoot,
        docHash: detail.docHash,
        nonce: Number(nonce),
        deadline: Number(deadline),
        signature: signed,
      });

      setResult(response);
      await refreshBatch(detail.batchId);
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err));
    } finally {
      setBusy(false);
    }
  }

  return (
    <section className="space-y-5">
      <div>
        <p className="font-mono text-[10px] uppercase tracking-[0.25em] text-emerald-400/70">
          Role-based EIP-712 actions
        </p>
        <h1 className="mt-1 text-2xl font-bold tracking-tight text-white sm:text-3xl">
          Checkpoint approvals
        </h1>
        <p className="mt-1 max-w-2xl text-sm text-zinc-400">
          QC, customs/exporter, and buyer sign-offs are verified server-side and anchored through
          the outbox worker.
        </p>
      </div>

      <div className="flex flex-wrap items-center gap-3 rounded-2xl border border-zinc-800 bg-zinc-950/60 p-4">
        {isConnected && address ? (
          <>
            <div className="min-w-0">
              <div className="font-mono text-[10px] uppercase tracking-wider text-zinc-500">
                Connected
              </div>
              <div className="font-mono text-xs text-zinc-200">{shortHex(address, 10, 8)}</div>
            </div>
            <button
              type="button"
              onClick={() => disconnect()}
              className="rounded-lg border border-zinc-700 px-3 py-1.5 font-mono text-[10px] uppercase tracking-wider text-zinc-300 hover:border-rose-500/40 hover:text-rose-300"
            >
              Disconnect
            </button>
            {currentChainId !== chainId && (
              <button
                type="button"
                onClick={() => switchChain({ chainId })}
                disabled={isSwitching}
                className="rounded-lg border border-amber-500/40 bg-amber-500/10 px-3 py-1.5 font-mono text-[10px] uppercase tracking-wider text-amber-200 disabled:opacity-50"
              >
                Switch to {chainLabel}
              </button>
            )}
            <span className="font-mono text-[10px] uppercase tracking-wider text-zinc-500">
              {chainLabel}
            </span>
          </>
        ) : (
          <button
            type="button"
            onClick={() => connector && connect({ connector })}
            disabled={!connector || isConnecting}
            className="rounded-lg border border-emerald-500/40 bg-emerald-500/10 px-4 py-2 font-mono text-xs uppercase tracking-wider text-emerald-200 hover:bg-emerald-500/15 disabled:opacity-50"
          >
            {isConnecting ? 'Connecting…' : 'Connect wallet'}
          </button>
        )}
        {source === 'demo' && (
          <span className="font-mono text-[10px] text-amber-300">demo data (API offline)</span>
        )}
      </div>

      {loading && <div className="h-32 animate-pulse rounded-2xl border border-zinc-800 bg-zinc-900/40" />}

      {!loading && (
        <div className="grid gap-5 lg:grid-cols-[1.15fr_0.85fr]">
          <div className="space-y-4 rounded-2xl border border-zinc-800 bg-zinc-950/60 p-5">
            <label className="block">
              <span className="mb-2 block font-mono text-[10px] uppercase tracking-wider text-zinc-500">
                Select batch
              </span>
              <select
                value={selected}
                onChange={(event) => setSelected(event.target.value)}
                className="w-full rounded-lg border border-zinc-800 bg-zinc-900 px-3 py-2.5 text-sm text-zinc-200 focus:border-emerald-500/50 focus:outline-none"
              >
                {batches.map((batch) => (
                  <option key={batch.id} value={batch.batchId}>
                    {batch.batchCode} — {batch.status}
                  </option>
                ))}
              </select>
            </label>

            {detail ? (
              <>
                <div className="grid gap-3 sm:grid-cols-2">
                  <div>
                    <div className="font-mono text-[10px] uppercase tracking-wider text-zinc-500">
                      Supplier
                    </div>
                    <div className="text-sm text-zinc-200">{detail.supplierName}</div>
                  </div>
                  <div>
                    <div className="font-mono text-[10px] uppercase tracking-wider text-zinc-500">
                      Buyer
                    </div>
                    <div className="text-sm text-zinc-200">{detail.buyerName}</div>
                  </div>
                  <div>
                    <div className="font-mono text-[10px] uppercase tracking-wider text-zinc-500">
                      Product
                    </div>
                    <div className="text-sm text-zinc-200">{detail.product}</div>
                  </div>
                  <div>
                    <div className="font-mono text-[10px] uppercase tracking-wider text-zinc-500">
                      Quantity
                    </div>
                    <div className="text-sm text-zinc-200">{detail.quantity.toLocaleString()} pcs</div>
                  </div>
                </div>

                <div className="flex flex-wrap gap-1.5">
                  {BATCH_STATUS_NAMES.map((name, index) => (
                    <span
                      key={name}
                      className={`rounded-full border px-2 py-1 font-mono text-[10px] uppercase tracking-wider ${
                        index < status
                          ? 'border-emerald-500/30 bg-emerald-500/10 text-emerald-300'
                          : index === status
                            ? STATUS_META[name].pill
                            : 'border-zinc-800 bg-zinc-900 text-zinc-600'
                      }`}
                    >
                      {name}
                    </span>
                  ))}
                </div>

                <div className="space-y-2 rounded-xl border border-zinc-800 bg-zinc-900/50 p-3 font-mono text-[10px] text-zinc-500">
                  <div className="flex justify-between gap-3">
                    <span>docHash</span>
                    <span className="truncate text-zinc-300">{shortHex(detail.docHash, 14, 10)}</span>
                  </div>
                  <div className="flex justify-between gap-3">
                    <span>merkleRoot</span>
                    <span className="truncate text-zinc-300">{shortHex(detail.merkleRoot, 14, 10)}</span>
                  </div>
                  <div className="flex justify-between gap-3">
                    <span>nonce / signer</span>
                    <span className="text-zinc-300">
                      {nonce.toString()} / {roleForStatus(status)}
                    </span>
                  </div>
                  <div className="flex justify-between gap-3">
                    <span>expected signer</span>
                    <span className="text-zinc-300">{shortHex(expectedAddress, 8, 6)}</span>
                  </div>
                </div>

                {roleMismatch && (
                  <p className="rounded-lg border border-amber-500/30 bg-amber-500/5 p-3 text-xs text-amber-200">
                    Connected wallet does not match the expected role signer for this step. The
                    backend will reject the signature.
                  </p>
                )}
                {!hasContract && (
                  <p className="rounded-lg border border-zinc-700 bg-zinc-900/60 p-3 text-xs text-zinc-400">
                    Set <span className="font-mono text-zinc-200">NEXT_PUBLIC_CONTRACT_ADDRESS</span>{' '}
                    (and RPC/chain) to enable signing.
                  </p>
                )}
                {nonceRead.isError && (
                  <p className="text-xs text-amber-300">
                    Could not read nonce from contract; using 0. Make sure RPC/contract are configured.
                  </p>
                )}

                <button
                  type="button"
                  onClick={() => void onSign()}
                  disabled={
                    busy ||
                    !isConnected ||
                    !hasContract ||
                    completed ||
                    roleMismatch ||
                    loading
                  }
                  className="w-full rounded-xl bg-emerald-500 px-4 py-3 text-sm font-semibold text-[#04110a] transition hover:bg-emerald-400 disabled:cursor-not-allowed disabled:opacity-40"
                >
                  {completed
                    ? 'Lifecycle complete'
                    : busy
                      ? 'Signing & queuing…'
                      : `Sign ${statusName(status)} (${roleForStatus(status)})`}
                </button>
                {error && (
                  <p className="rounded-lg border border-rose-500/30 bg-rose-500/5 p-3 text-xs text-rose-200">
                    {error}
                  </p>
                )}
              </>
            ) : (
              <p className="text-sm text-zinc-500">Select a batch to load its checkpoint state.</p>
            )}
          </div>

          <div className="space-y-4 rounded-2xl border border-zinc-800 bg-zinc-950/60 p-5">
            <h2 className="font-mono text-[10px] uppercase tracking-wider text-zinc-500">
              Signature & anchor status
            </h2>
            {result ? (
              <div className="space-y-3 text-sm">
                <div className="flex items-center justify-between gap-2">
                  <span className="text-zinc-400">Outbox</span>
                  <StatusBadge kind="anchor" value={result.anchorStatus} />
                </div>
                <div className="break-all rounded-lg border border-zinc-800 bg-zinc-900/60 p-3 font-mono text-[10px] text-zinc-400">
                  <div>batch: {result.batchId}</div>
                  <div>event: {result.outboxEventId}</div>
                  <div>idempotency: {result.idempotencyKey}</div>
                  <div>alreadyQueued: {String(result.alreadyQueued)}</div>
                </div>
                <p className="text-xs text-zinc-500">
                  The outbox worker anchors this checkpoint with retries/backoff. Refresh the batch
                  to see the confirmed tx.
                </p>
              </div>
            ) : (
              <p className="text-sm text-zinc-500">
                No signature submitted in this session. The backend verifies EIP-712 roles and
                queues the on-chain call atomically.
              </p>
            )}
            {signature && (
              <div>
                <div className="font-mono text-[10px] uppercase tracking-wider text-zinc-500">
                  Signature
                </div>
                <div className="mt-1 break-all rounded-lg border border-zinc-800 bg-zinc-900/60 p-3 font-mono text-[10px] text-zinc-400">
                  {signature}
                </div>
              </div>
            )}
            {detail && (
              <div>
                <div className="font-mono text-[10px] uppercase tracking-wider text-zinc-500">
                  Checkpoint history
                </div>
                <div className="mt-2 space-y-2">
                  {detail.checkpoints.length === 0 && (
                    <p className="text-xs text-zinc-500">No checkpoints recorded yet.</p>
                  )}
                  {detail.checkpoints.map((checkpoint) => (
                    <div
                      key={checkpoint.id}
                      className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-zinc-800 bg-zinc-900/40 px-3 py-2"
                    >
                      <div>
                        <div className="text-xs text-zinc-200">{checkpoint.status}</div>
                        <div className="font-mono text-[10px] text-zinc-500">
                          {formatDate(checkpoint.createdAt)} • nonce {checkpoint.nonce}
                        </div>
                      </div>
                      <StatusBadge kind="anchor" value={checkpoint.anchorStatus} />
                    </div>
                  ))}
                </div>
              </div>
            )}
          </div>
        </div>
      )}
    </section>
  );
}
