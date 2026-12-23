'use client';

import Link from 'next/link';
import { useCallback, useEffect, useState } from 'react';
import { fetchBatches, type BatchSummary } from '@/lib/api';
import { dummyBatches } from '@/lib/dummy';
import { formatDate, shortHex } from '@/lib/format';
import { StatusBadge } from './StatusBadge';

type Source = 'api' | 'demo';

export function BatchesTable() {
  const [batches, setBatches] = useState<BatchSummary[]>([]);
  const [source, setSource] = useState<Source>('api');
  const [loading, setLoading] = useState(true);
  const [message, setMessage] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    try {
      const data = await fetchBatches();
      setBatches(data);
      setSource('api');
      setMessage(null);
    } catch {
      setBatches(dummyBatches);
      setSource('demo');
      setMessage('Backend API unavailable ??? showing realistic demo data.');
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    // eslint-disable-next-line react-hooks/set-state-in-effect -- initial async fetch
    void load();
  }, [load]);

  const confirmed = batches.filter((batch) => batch.anchorStatus === 'CONFIRMED').length;
  const pending = batches.filter((batch) => batch.anchorStatus === 'PENDING_ANCHOR').length;
  const failed = batches.filter((batch) => batch.anchorStatus === 'FAILED').length;

  return (
    <section className="space-y-5">
      <div className="flex flex-wrap items-end justify-between gap-3">
        <div>
          <p className="font-mono text-[10px] uppercase tracking-[0.25em] text-emerald-400/70">
            Production corridor
          </p>
          <h1 className="mt-1 text-2xl font-bold tracking-tight text-white sm:text-3xl">
            Batam ??? Singapore batches
          </h1>
          <p className="mt-1 max-w-2xl text-sm text-zinc-400">
            Off-chain manufacturing metadata with on-chain integrity checkpoints. Every row is
            verifiable without a wallet.
          </p>
        </div>
        <button
          type="button"
          onClick={() => void load()}
          className="rounded-lg border border-zinc-700 px-3 py-2 font-mono text-xs text-zinc-300 transition hover:border-emerald-500/50 hover:text-white"
        >
          Refresh
        </button>
      </div>

      <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
        {[
          ['Total', batches.length, 'text-white'],
          ['Anchored', confirmed, 'text-emerald-300'],
          ['Pending', pending, 'text-amber-300'],
          ['Failed', failed, 'text-rose-300'],
        ].map(([label, value, color]) => (
          <div key={String(label)} className="rounded-xl border border-zinc-800 bg-zinc-950/60 p-4">
            <div className="font-mono text-[10px] uppercase tracking-wider text-zinc-500">{label}</div>
            <div className={`mt-1 text-2xl font-bold ${color}`}>{value}</div>
          </div>
        ))}
      </div>

      {message && (
        <div className="rounded-xl border border-amber-500/30 bg-amber-500/5 px-4 py-3 text-xs text-amber-200">
          {message} <span className="font-mono text-amber-400">[{source}]</span>
        </div>
      )}

      <div className="overflow-hidden rounded-2xl border border-zinc-800">
        <div className="overflow-x-auto">
          <table className="w-full min-w-[900px] text-left text-sm">
            <thead className="bg-zinc-950/90 font-mono text-[10px] uppercase tracking-wider text-zinc-500">
              <tr>
                <th className="px-4 py-3">Batch</th>
                <th className="px-4 py-3">Corridor</th>
                <th className="px-4 py-3">Product</th>
                <th className="px-4 py-3">Status</th>
                <th className="px-4 py-3">Anchor</th>
                <th className="px-4 py-3">Updated</th>
                <th className="px-4 py-3 text-right">Verify</th>
              </tr>
            </thead>
            <tbody>
              {loading &&
                batches.length === 0 &&
                Array.from({ length: 5 }).map((_, index) => (
                  <tr key={index} className="border-t border-zinc-800">
                    <td colSpan={7} className="px-4 py-4">
                      <div className="h-4 animate-pulse rounded bg-zinc-800" />
                    </td>
                  </tr>
                ))}

              {!loading && batches.length === 0 && (
                <tr>
                  <td colSpan={7} className="px-4 py-10 text-center text-zinc-500">
                    No batches yet.
                  </td>
                </tr>
              )}

              {batches.map((batch) => (
                <tr key={batch.id} className="border-t border-zinc-800/80 transition hover:bg-zinc-900/40">
                  <td className="px-4 py-3">
                    <div className="font-semibold text-white">{batch.batchCode}</div>
                    <div className="mt-0.5 font-mono text-[10px] text-zinc-500">
                      {shortHex(batch.batchId, 12, 8)}
                    </div>
                  </td>
                  <td className="px-4 py-3 text-xs text-zinc-400">
                    <div>{batch.supplierName}</div>
                    <div className="mt-0.5 font-mono text-[10px] text-zinc-500">
                      {batch.origin} ??? {batch.destination}
                    </div>
                  </td>
                  <td className="px-4 py-3">
                    <div className="text-zinc-200">{batch.product}</div>
                    <div className="mt-0.5 font-mono text-[10px] text-zinc-500">
                      {batch.quantity.toLocaleString()} pcs
                    </div>
                  </td>
                  <td className="px-4 py-3">
                    <StatusBadge kind="status" value={batch.status} />
                  </td>
                  <td className="px-4 py-3">
                    <StatusBadge kind="anchor" value={batch.anchorStatus} />
                  </td>
                  <td className="px-4 py-3 font-mono text-[11px] text-zinc-500">
                    {formatDate(batch.updatedAt)}
                  </td>
                  <td className="px-4 py-3 text-right">
                    <Link
                      href={`/verify/${batch.batchId}`}
                      className="rounded-lg border border-emerald-500/30 px-2.5 py-1.5 font-mono text-[10px] uppercase tracking-wider text-emerald-300 transition hover:bg-emerald-500/10"
                    >
                      Open
                    </Link>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>
    </section>
  );
}

