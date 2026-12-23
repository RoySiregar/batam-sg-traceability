import Link from 'next/link';

export function Nav() {
  return (
    <header className="sticky top-0 z-40 border-b border-zinc-800/80 bg-[#07090d]/85 backdrop-blur">
      <div className="mx-auto flex h-16 max-w-7xl items-center justify-between px-4 sm:px-6">
        <Link href="/batches" className="flex items-center gap-3">
          <span className="flex h-9 w-9 items-center justify-center rounded-lg border border-emerald-400/30 bg-emerald-400/10 font-mono text-[10px] font-bold text-emerald-300">
            B/S
          </span>
          <span>
            <span className="block text-sm font-bold tracking-tight text-white">
              Batam–Singapore
            </span>
            <span className="block font-mono text-[9px] uppercase tracking-[0.22em] text-zinc-500">
              Traceability console
            </span>
          </span>
        </Link>

        <nav className="flex items-center gap-1 rounded-full border border-zinc-800 bg-zinc-950/70 p-1 text-xs">
          <Link
            href="/batches"
            className="rounded-full px-3 py-1.5 text-zinc-400 transition hover:bg-zinc-800 hover:text-white"
          >
            Batches
          </Link>
          <Link
            href="/approvals"
            className="rounded-full px-3 py-1.5 text-zinc-400 transition hover:bg-zinc-800 hover:text-white"
          >
            Approvals
          </Link>
        </nav>
      </div>
    </header>
  );
}
