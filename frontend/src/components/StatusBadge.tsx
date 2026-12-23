import {
  ANCHOR_META,
  STATUS_META,
  statusName,
  type AnchorStatusName,
} from '@/lib/web3/abi';

export function StatusBadge({
  kind,
  value,
}: {
  kind: 'status' | 'anchor';
  value: string;
}) {
  const meta =
    kind === 'status'
      ? STATUS_META[statusName(value)]
      : (ANCHOR_META[value as AnchorStatusName] ?? {
          label: value,
          pill: 'border-zinc-700 bg-zinc-900 text-zinc-300',
        });

  return (
    <span
      className={`inline-flex rounded-full border px-2 py-0.5 font-mono text-[10px] uppercase tracking-wider ${meta.pill}`}
    >
      {meta.label}
    </span>
  );
}
