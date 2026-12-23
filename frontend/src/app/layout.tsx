import type { Metadata } from 'next';
import './globals.css';
import { Nav } from '@/components/Nav';
import { Providers } from '@/components/Providers';

export const metadata: Metadata = {
  title: 'Batam–Singapore Traceability Console',
  description:
    'Cross-border batch and compliance traceability: off-chain metadata, on-chain integrity proofs.',
};

export default function RootLayout({ children }: Readonly<{ children: React.ReactNode }>) {
  return (
    <html lang="en" className="dark">
      <body className="min-h-screen bg-[#07090d] font-sans text-zinc-100 antialiased">
        <Providers>
          <Nav />
          <main className="mx-auto w-full max-w-7xl px-4 py-8 sm:px-6">{children}</main>
          <footer className="mt-16 border-t border-zinc-900">
            <div className="mx-auto flex max-w-7xl flex-col gap-1 px-4 py-5 font-mono text-[10px] uppercase tracking-wider text-zinc-600 sm:flex-row sm:items-center sm:justify-between sm:px-6">
              <span>Batam–Singapore traceability • off-chain data / on-chain proofs</span>
              <span>Foundry • .NET • Next.js • Wagmi</span>
            </div>
          </footer>
        </Providers>
      </body>
    </html>
  );
}
