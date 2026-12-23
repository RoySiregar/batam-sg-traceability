'use client';

import Link from 'next/link';
import { useEffect, useRef, useState } from 'react';
import QRCode from 'qrcode';
import { isHex, type Hex } from 'viem';
import { useReadContract } from 'wagmi';
import { batchRegistryAbi, decodeCheckpoint, statusName } from '@/lib/web3/abi';
import { chainId, contractAddress, hasContract, siteUrl } from '@/lib/web3/config';
import { fetchBatch, type BatchDetail } from '@/lib/api';
import { getDummyBatch } from '@/lib/dummy';
import { canonicalizeJsonText, sha256Hex, sha256HexBytes } from '@/lib/canonicalJson';
import { formatDate, shortHex } from '@/lib/format';
import { StatusBadge } from './StatusBadge';

type FileResult =
  | { kind: 'metadata' | 'certificate'; name: string; hash: string; match: boolean }
  | { kind: 'error'; name: string; error: string };

export function VerifyView({ batchId }: { batchId: string }) {
  const [batch, setBatch] = useState<BatchDetail | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [qr, setQr] = useState('');
  const [dragging, setDragging] = useState(false);
  const [fileResult, setFileResult] = useState<FileResult | null>(null);
  const inputRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    let cancelled = false;

    void (async () => {
      try {
        const data = await fetchBatch(batchId);
        if (!cancelled) setBatch(data);
      } catch {
        const demo = getDummyBatch(batchId);
        if (!cancelled) {
          if (demo) setBatch(demo);
          else setError('Batch was not found. Check the batch ID or backend API.');
        }
      } finally {
        if (!cancelled) setLoading(false);
      }
    })();

    return () => {
      cancelled = true;
    };
  }, [batchId]);

  useEffect(() => {
    let cancelled = false;
    void QRCode.toDataURL(`${siteUrl}/verify/${batchId}`, {
      width: 240,
      margin: 1,
      color: { dark: '#e4e4e7', light: '#09090b' },
    })
      .then((url) => {
        if (!cancelled) setQr(url);
      })
      .catch(() => {
        if (!cancelled) setQr('');
      });

    return () => {
      cancelled = true;
    };
  }, [batchId]);

  const validBatchId = isHex(batchId) && batchId.length === 66;
  const onChainQuery = useReadContract({
    address: contractAddress,
    abi: batchRegistryAbi,
    functionName: 'checkpointOf',
    args: validBatchId ? ([batchId as Hex] as const) : undefined,
    chainId,
    query: { enabled: Boolean(contractAddress && validBatchId) },
  });
  const onChain = decodeCheckpoint(onChainQuery.data);

  const onChainDocMatch = onChain && batch
    ? onChain.docHash.toLowerCase() === batch.docHash.toLowerCase()
    : null;
  const onChainMerkleMatch = onChain && batch
    ? onChain.merkleRoot.toLowerCase() === batch.merkleRoot.toLowerCase()
    : null;

  async function handleFiles(files: FileList | null) {
    const file = files?.[0];
    if (!file || !batch) return;

    setFileResult(null);

    try {
      const isJson =
        file.name.toLowerCase().endsWith('.json') ||
        (file.type || '').toLowerCase().includes('json');

      if (isJson) {
        const text = await file.text();
        const canonical = canonicalizeJsonText(text);
        const hash = await sha256Hex(canonical);
        setFileResult({
          kind: 'metadata',
          name: file.name,
          hash,
          match: hash.toLowerCase() === batch.docHash.toLowerCase(),
        });
      } else {
        const hash = await sha256HexBytes(await file.arrayBuffer());
        setFileResult({
          kind: 'certificate',
          name: file.name,
          hash,
          match: hash.toLowerCase() === batch.certificateHash.toLowerCase(),
        });
      }
    } catch (err) {
      setFileResult({
        kind: 'error',
        name: file.name,
        error: err instanceof Error ? err.message : String(err),
      });
    }
  }

  if (loading) {
    return <div className="h-72 animate-pulse rounded-2xl border border-zinc-800 bg-zinc-900/40" />;
  }

  if (error || !batch) {
    return (
      <div className="rounded-2xl border border-rose-500/30 bg-rose-500/5 p-6 text-sm text-rose-200">
        {error ?? 'Batch not found.'}
      </div>
    );
  }

  return (
    <article className="space-y-6">
      <Link href="/batches" className="font-mono text-xs text-emerald-300 hover:text-emerald-200">
        ??? All batches
      </Link>

      <header className="flex flex-wrap items-start justify-between gap-4">
        <div>
          <p className="font-mono text-[10px] uppercase tracking-[0.25em] text-emerald-400/70">
            Public verifier ?? no wallet required
          </p>
          <h1 className="mt-1 text-2xl font-bold tracking-tight text-white sm:text-3xl">
            {batch.batchCode}
          </h1>
          <p className="mt-1 font-mono text-[11px] text-zinc-500">
            {batch.batchId}
          </p>
        </div>
        <div className="flex flex-wrap gap-2">
          <StatusBadge kind="status" value={batch.status} />
          <StatusBadge kind="anchor" value={batch.anchorStatus} />
        </div>
      </header>

      <div className="grid gap-4 lg:grid-cols-3">
        <section className="space-y-3 rounded-2xl border border-zinc-800 bg-zinc-950/60 p-5 lg:col-span-2">
          <h2 className="font-mono text-[10px] uppercase tracking-wider text-zinc-500">
            Off-chain metadata
          </h2>
          <div className="grid gap-3 sm:grid-cols-2">
            <div>
              <div className="font-mono text-[10px] uppercase tracking-wider text-zinc-500">Supplier</div>
              <div className="text-sm text-zinc-200">{batch.supplierName}</div>
            </div>
            <div>
              <div className="font-mono text-[10px] uppercase tracking-wider text-zinc-500">Buyer</div>
              <div className="text-sm text-zinc-200">{batch.buyerName}</div>
            </div>
            <div>
              <div className="font-mono text-[10px] uppercase tracking-wider text-zinc-500">Product</div>
              <div className="text-sm text-zinc-200">{batch.product}</div>
            </div>
            <div>
              <div className="font-mono text-[10px] uppercase tracking-wider text-zinc-500">Quantity</div>
              <div className="text-sm text-zinc-200">{batch.quantity.toLocaleString()} pcs</div>
            </div>
          </div>

          <div className="space-y-2 rounded-xl border border-zinc-800 bg-zinc-900/50 p-3 font-mono text-[10px] text-zinc-500">
            <div className="flex justify-between gap-3">
              <span>docHash</span>
              <span className="truncate text-zinc-300">{batch.docHash}</span>
            </div>
            <div className="flex justify-between gap-3">
              <span>merkleRoot</span>
              <span className="truncate text-zinc-300">{batch.merkleRoot}</span>
            </div>
            <div className="flex justify-between gap-3">
              <span>certificateHash</span>
              <span className="truncate text-zinc-300">{batch.certificateHash}</span>
            </div>
            <div className="flex justify-between gap-3">
              <span>certificate</span>
              <span className="text-zinc-300">{batch.certificateFileName ?? '???'}</span>
            </div>
          </div>

          <div className="overflow-x-auto">
            <table className="w-full min-w-[520px] text-left text-xs">
              <thead className="font-mono text-[10px] uppercase tracking-wider text-zinc-500">
                <tr>
                  <th className="py-2">SKU</th>
                  <th className="py-2">Description</th>
                  <th className="py-2 text-right">Qty</th>
                  <th className="py-2">Item hash</th>
                </tr>
              </thead>
              <tbody>
                {batch.items.map((item) => (
                  <tr key={item.itemIndex} className="border-t border-zinc-800/70">
                    <td className="py-2 font-mono text-zinc-200">{item.sku}</td>
                    <td className="py-2 text-zinc-400">{item.description}</td>
                    <td className="py-2 text-right text-zinc-300">
                      {item.quantity} {item.unit}
                    </td>
                    <td className="py-2 font-mono text-[10px] text-zinc-500">
                      {shortHex(item.itemHash, 10, 8)}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>

          <details className="rounded-xl border border-zinc-800 bg-zinc-900/40 p-3">
            <summary className="cursor-pointer font-mono text-[10px] uppercase tracking-wider text-zinc-500">
              Canonical metadata JSON
            </summary>
            <pre className="mt-2 overflow-x-auto whitespace-pre-wrap break-all text-[10px] leading-relaxed text-zinc-400">
              {batch.metadataJson}
            </pre>
          </details>
        </section>

        <section className="space-y-3 rounded-2xl border border-zinc-800 bg-zinc-950/60 p-5">
          <h2 className="font-mono text-[10px] uppercase tracking-wider text-zinc-500">
            On-chain proof
          </h2>
          {!hasContract ? (
            <p className="text-xs text-zinc-500">
              Contract is not configured. Set NEXT_PUBLIC_CONTRACT_ADDRESS and RPC URL.
            </p>
          ) : onChainQuery.isLoading ? (
            <p className="text-xs text-zinc-500">Reading checkpoint???</p>
          ) : onChainQuery.isError ? (
            <p className="text-xs text-rose-300">
              On-chain read failed: {onChainQuery.error?.message ?? 'RPC error'}
            </p>
          ) : !onChain ? (
            <p className="text-xs text-amber-300">No on-chain checkpoint recorded yet.</p>
          ) : (
            <div className="space-y-2 text-xs">
              <div className="flex items-center justify-between gap-2">
                <span className="text-zinc-500">status</span>
                <StatusBadge kind="status" value={statusName(onChain.status)} />
              </div>
              <div className="flex items-center justify-between gap-2">
                <span className="text-zinc-500">docHash match</span>
                <span className={onChainDocMatch ? 'text-emerald-300' : 'text-rose-300'}>
                  {onChainDocMatch ? 'MATCH' : 'MISMATCH'}
                </span>
              </div>
              <div className="flex items-center justify-between gap-2">
                <span className="text-zinc-500">merkleRoot match</span>
                <span className={onChainMerkleMatch ? 'text-emerald-300' : 'text-rose-300'}>
                  {onChainMerkleMatch ? 'MATCH' : 'MISMATCH'}
                </span>
              </div>
              <div className="flex justify-between gap-3 font-mono text-[10px]">
                <span className="text-zinc-500">actor</span>
                <span className="truncate text-zinc-300">{shortHex(onChain.actor, 10, 8)}</span>
              </div>
              <div className="flex justify-between gap-3 font-mono text-[10px]">
                <span className="text-zinc-500">timestamp</span>
                <span className="text-zinc-300">
                  {formatDate(Number(onChain.timestamp) * 1000)}
                </span>
              </div>
              <div className="rounded-lg border border-zinc-800 bg-zinc-900/50 p-2 font-mono text-[9px] text-zinc-500">
                on-chain docHash: {shortHex(onChain.docHash, 12, 10)}
              </div>
            </div>
          )}

          <div className="pt-2">
            <h3 className="font-mono text-[10px] uppercase tracking-wider text-zinc-500">
              QR verification link
            </h3>
            {qr ? (
              // eslint-disable-next-line @next/next/no-img-element
              <img
                src={qr}
                alt={`QR code for ${batch.batchCode}`}
                className="mt-2 h-40 w-40 rounded-xl border border-zinc-800 bg-zinc-950 p-2"
              />
            ) : (
              <p className="mt-2 text-xs text-zinc-500">QR unavailable.</p>
            )}
          </div>
        </section>
      </div>

      <section className="space-y-3 rounded-2xl border border-zinc-800 bg-zinc-950/60 p-5">
        <h2 className="font-mono text-[10px] uppercase tracking-wider text-zinc-500">
          Re-hash uploaded evidence
        </h2>
        <div
          role="button"
          tabIndex={0}
          onClick={() => inputRef.current?.click()}
          onKeyDown={(event) => {
            if (event.key === 'Enter' || event.key === ' ') inputRef.current?.click();
          }}
          onDragOver={(event) => {
            event.preventDefault();
            setDragging(true);
          }}
          onDragLeave={() => setDragging(false)}
          onDrop={(event) => {
            event.preventDefault();
            setDragging(false);
            void handleFiles(event.dataTransfer.files);
          }}
          className={`cursor-pointer rounded-xl border border-dashed px-5 py-8 text-center transition ${
            dragging
              ? 'border-emerald-400/60 bg-emerald-500/5'
              : 'border-zinc-700 bg-zinc-900/40 hover:border-emerald-500/40'
          }`}
        >
          <input
            ref={inputRef}
            type="file"
            className="hidden"
            onChange={(event) => void handleFiles(event.target.files)}
          />
          <p className="text-sm text-zinc-300">
            Drag & drop metadata JSON or certificate, or click to browse.
          </p>
          <p className="mt-1 font-mono text-[10px] text-zinc-500">
            JSON is canonicalized before SHA-256; other files are hashed as-is.
          </p>
        </div>

        {fileResult && (
          <div
            className={`rounded-xl border p-4 text-xs ${
              fileResult.kind === 'error'
                ? 'border-rose-500/30 bg-rose-500/5 text-rose-200'
                : fileResult.match
                  ? 'border-emerald-500/30 bg-emerald-500/5 text-emerald-200'
                  : 'border-amber-500/30 bg-amber-500/5 text-amber-200'
            }`}
          >
            <div className="font-semibold">{fileResult.name}</div>
            {fileResult.kind === 'error' ? (
              <p className="mt-1">{fileResult.error}</p>
            ) : (
              <>
                <p className="mt-1 font-mono text-[10px] break-all">{fileResult.hash}</p>
                <p className="mt-1">
                  {fileResult.kind === 'metadata' ? 'docHash' : 'certificateHash'}:{' '}
                  {fileResult.match ? 'MATCH' : 'MISMATCH'}
                </p>
              </>
            )}
          </div>
        )}
      </section>
    </article>
  );
}

