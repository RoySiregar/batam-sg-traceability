import { createConfig, http } from 'wagmi';
import { arbitrumSepolia, baseSepolia } from 'wagmi/chains';
import { injected } from 'wagmi/connectors';
import { defineChain, getAddress, isAddress, type Address, type Chain } from 'viem';

export const localAnvil = defineChain({
  id: 31337,
  name: 'Anvil',
  nativeCurrency: { name: 'Ether', symbol: 'ETH', decimals: 18 },
  rpcUrls: {
    default: { http: ['http://127.0.0.1:8545'] },
  },
  blockExplorers: {
    default: { name: 'Anvil', url: 'http://127.0.0.1:8545' },
  },
});

const configuredChainId = Number(process.env.NEXT_PUBLIC_CHAIN_ID ?? '84532');

export const chain: Chain =
  configuredChainId === localAnvil.id
    ? localAnvil
    : configuredChainId === arbitrumSepolia.id
      ? arbitrumSepolia
      : baseSepolia;

export const chainId = chain.id;
export const chainLabel = chain.name;

const rpcUrl = process.env.NEXT_PUBLIC_RPC_URL?.trim() ?? '';

const transport = (targetChainId: number, fallback?: string) =>
  http(targetChainId === chain.id ? rpcUrl || fallback : fallback);

export const config = createConfig({
  chains: [baseSepolia, arbitrumSepolia, localAnvil],
  connectors: [injected()],
  transports: {
    [baseSepolia.id]: transport(baseSepolia.id),
    [arbitrumSepolia.id]: transport(arbitrumSepolia.id),
    [localAnvil.id]: transport(localAnvil.id, 'http://127.0.0.1:8545'),
  },
  ssr: true,
});

const rawContractAddress = process.env.NEXT_PUBLIC_CONTRACT_ADDRESS?.trim() ?? '';

export const contractAddress: Address | undefined = isAddress(rawContractAddress)
  ? getAddress(rawContractAddress)
  : undefined;

export const hasContract = Boolean(contractAddress);

export const apiBaseUrl = (
  process.env.NEXT_PUBLIC_API_BASE_URL ?? 'http://localhost:5080'
).replace(/\/+$/, '');

export const siteUrl = (
  process.env.NEXT_PUBLIC_SITE_URL ?? 'http://localhost:3000'
).replace(/\/+$/, '');

export const domainName = 'BatchRegistry';
export const domainVersion = '1';

function normalizeAddress(value: string | undefined): Address | undefined {
  const text = value?.trim() ?? '';
  return isAddress(text) ? getAddress(text) : undefined;
}

export const roleAddresses = {
  supplier: normalizeAddress(process.env.NEXT_PUBLIC_SUPPLIER_ADDRESS),
  qc: normalizeAddress(process.env.NEXT_PUBLIC_QC_ADDRESS),
  buyer: normalizeAddress(process.env.NEXT_PUBLIC_BUYER_ADDRESS),
};

export function expectedRoleAddress(statusCode: number): Address | undefined {
  if (statusCode === 1) return roleAddresses.qc;
  if (statusCode === 3) return roleAddresses.buyer;
  return roleAddresses.supplier;
}
