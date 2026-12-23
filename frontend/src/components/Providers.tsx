'use client';

import * as React from 'react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { WagmiProvider } from 'wagmi';
import { config } from '@/lib/web3/config';

const queryClient = new QueryClient();

const emptySubscribe = () => () => {};

function useMounted() {
  return React.useSyncExternalStore(
    emptySubscribe,
    () => true,
    () => false
  );
}

export function Providers({ children }: { children: React.ReactNode }) {
  const mounted = useMounted();

  if (!mounted) {
    return (
      <div className="min-h-screen flex items-center justify-center bg-[#07090d] text-zinc-400">
        <div className="text-center space-y-3">
          <div className="mx-auto h-10 w-10 rounded-xl border border-emerald-400/30 bg-emerald-400/10 flex items-center justify-center font-mono text-xs text-emerald-300">
            B/S
          </div>
          <p className="font-mono text-[11px] uppercase tracking-widest text-emerald-400/70 animate-pulse">
            Initializing traceability console…
          </p>
        </div>
      </div>
    );
  }

  return (
    <WagmiProvider config={config}>
      <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
    </WagmiProvider>
  );
}
