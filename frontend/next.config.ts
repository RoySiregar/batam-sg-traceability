import type { NextConfig } from 'next';

const nextConfig: NextConfig = {
  turbopack: {
    rules: {
      '*.css': {
        loaders: ['@tailwindcss/turbopack'],
        as: '*.css',
      },
    },
    resolveAlias: {
      '@coinbase/cdp-sdk': './src/lib/empty-module.ts',
      '@metamask/sdk': './src/lib/empty-module.ts',
    },
  },
};

export default nextConfig;
