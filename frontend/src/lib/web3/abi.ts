import type { Address, Hex } from 'viem';

export const batchRegistryAbi = [
  {
    type: 'function',
    name: 'nonces',
    stateMutability: 'view',
    inputs: [{ name: 'account', type: 'address' }],
    outputs: [{ name: '', type: 'uint256' }],
  },
  {
    type: 'function',
    name: 'checkpointOf',
    stateMutability: 'view',
    inputs: [{ name: 'batchId', type: 'bytes32' }],
    outputs: [
      {
        name: '',
        type: 'tuple',
        components: [
          { name: 'merkleRoot', type: 'bytes32' },
          { name: 'docHash', type: 'bytes32' },
          { name: 'status', type: 'uint8' },
          { name: 'actor', type: 'address' },
          { name: 'timestamp', type: 'uint64' },
        ],
      },
    ],
  },
] as const;

export const BATCH_STATUS_NAMES = [
  'Created',
  'QCPassed',
  'ExportCleared',
  'Delivered',
] as const;

export type BatchStatusName = (typeof BATCH_STATUS_NAMES)[number];
export type AnchorStatusName = 'PENDING_ANCHOR' | 'CONFIRMED' | 'FAILED';

export const STATUS_META: Record<BatchStatusName, { label: string; pill: string }> = {
  Created: {
    label: 'Created',
    pill: 'border-zinc-600 bg-zinc-800/70 text-zinc-200',
  },
  QCPassed: {
    label: 'QC Passed',
    pill: 'border-sky-500/40 bg-sky-500/10 text-sky-300',
  },
  ExportCleared: {
    label: 'Export Cleared',
    pill: 'border-amber-500/40 bg-amber-500/10 text-amber-300',
  },
  Delivered: {
    label: 'Delivered',
    pill: 'border-emerald-500/40 bg-emerald-500/10 text-emerald-300',
  },
};

export const ANCHOR_META: Record<AnchorStatusName, { label: string; pill: string }> = {
  PENDING_ANCHOR: {
    label: 'Pending anchor',
    pill: 'border-zinc-600 bg-zinc-800/70 text-zinc-300',
  },
  CONFIRMED: {
    label: 'Anchored',
    pill: 'border-emerald-500/40 bg-emerald-500/10 text-emerald-300',
  },
  FAILED: {
    label: 'Anchor failed',
    pill: 'border-rose-500/40 bg-rose-500/10 text-rose-300',
  },
};

export function statusCode(value: number | string | undefined | null): number {
  if (typeof value === 'number') {
    return Math.max(0, Math.min(3, value));
  }

  const index = BATCH_STATUS_NAMES.indexOf((value ?? 'Created') as BatchStatusName);
  return index >= 0 ? index : 0;
}

export function statusName(value: number | string | undefined | null): BatchStatusName {
  return BATCH_STATUS_NAMES[statusCode(value)];
}

export function nextStatusFrom(lastStatus: number | string | undefined | null): number | null {
  if (lastStatus === undefined || lastStatus === null) return 0;
  const code = statusCode(lastStatus);
  return code >= 3 ? null : code + 1;
}

export function roleForStatus(code: number): string {
  if (code === 1) return 'QC_ROLE';
  if (code === 3) return 'BUYER_ROLE';
  return 'SUPPLIER_ROLE';
}

export type OnChainCheckpoint = {
  merkleRoot: Hex;
  docHash: Hex;
  status: number;
  actor: Address;
  timestamp: bigint;
};

export function decodeCheckpoint(value: unknown): OnChainCheckpoint | null {
  if (!value) return null;

  let tuple: readonly unknown[] | null = null;

  if (Array.isArray(value)) {
    tuple = value;
  } else if (typeof value === 'object') {
    const object = value as Record<string, unknown>;
    if ('merkleRoot' in object) {
      tuple = [object.merkleRoot, object.docHash, object.status, object.actor, object.timestamp];
    }
  }

  if (!tuple || tuple.length < 5) return null;

  const [merkleRoot, docHash, status, actor, timestamp] = tuple;
  if (typeof merkleRoot !== 'string' || typeof docHash !== 'string') return null;
  if (typeof actor !== 'string') return null;

  try {
    return {
      merkleRoot: merkleRoot as Hex,
      docHash: docHash as Hex,
      status: Number(status),
      actor: actor as Address,
      timestamp: BigInt(timestamp as bigint | number | string),
    };
  } catch {
    return null;
  }
}
