import type { Hex } from 'viem';
import { chainId, contractAddress, domainName, domainVersion } from './config';

export const checkpointTypes = {
  Checkpoint: [
    { name: 'batchId', type: 'bytes32' },
    { name: 'merkleRoot', type: 'bytes32' },
    { name: 'docHash', type: 'bytes32' },
    { name: 'status', type: 'uint8' },
    { name: 'nonce', type: 'uint256' },
    { name: 'deadline', type: 'uint256' },
  ],
} as const;

export type CheckpointTypedDataInput = {
  batchId: Hex;
  merkleRoot: Hex;
  docHash: Hex;
  status: number;
  nonce: bigint;
  deadline: bigint;
};

export function buildCheckpointTypedData(input: CheckpointTypedDataInput) {
  if (!contractAddress) {
    throw new Error('NEXT_PUBLIC_CONTRACT_ADDRESS is not configured.');
  }

  return {
    domain: {
      name: domainName,
      version: domainVersion,
      chainId,
      verifyingContract: contractAddress,
    },
    types: checkpointTypes,
    primaryType: 'Checkpoint' as const,
    message: {
      batchId: input.batchId,
      merkleRoot: input.merkleRoot,
      docHash: input.docHash,
      status: input.status,
      nonce: input.nonce,
      deadline: input.deadline,
    },
  };
}
