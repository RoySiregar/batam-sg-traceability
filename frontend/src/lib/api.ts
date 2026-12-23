import { apiBaseUrl } from '@/lib/web3/config';
import type { AnchorStatusName, BatchStatusName } from '@/lib/web3/abi';

export type BatchItem = {
  itemIndex: number;
  sku: string;
  description: string;
  quantity: number;
  unit: string;
  canonicalJson: string;
  itemHash: string;
};

export type BatchCheckpoint = {
  id: string;
  status: BatchStatusName;
  merkleRoot: string;
  docHash: string;
  actor: string;
  nonce: number;
  deadline: number;
  signature: string;
  anchorStatus: AnchorStatusName;
  txHash?: string | null;
  createdAt: string;
};

export type BatchSummary = {
  id: string;
  batchId: string;
  batchCode: string;
  supplierName: string;
  buyerName: string;
  origin: string;
  destination: string;
  product: string;
  quantity: number;
  docHash: string;
  merkleRoot: string;
  status: BatchStatusName;
  anchorStatus: AnchorStatusName;
  onChainTxHash?: string | null;
  createdAt: string;
  updatedAt: string;
};

export type BatchDetail = BatchSummary & {
  metadataJson: string;
  certificateFileName?: string | null;
  certificateHash: string;
  items: BatchItem[];
  checkpoints: BatchCheckpoint[];
};

export type SignatureRequest = {
  status: BatchStatusName;
  merkleRoot: string;
  docHash: string;
  nonce: number;
  deadline: number;
  signature: string;
};

export type SignatureResponse = {
  batchId: string;
  status: BatchStatusName;
  outboxEventId: string;
  idempotencyKey: string;
  anchorStatus: AnchorStatusName;
  alreadyQueued: boolean;
};

export type VerifyResponse = {
  batchId: string;
  batchCode: string;
  dbDocHashMatch: boolean;
  dbCertificateMatch: boolean | null;
  onChainMatch: boolean | null;
  dbDocHash: string;
  dbMerkleRoot: string;
  onChainDocHash?: string | null;
  onChainMerkleRoot?: string | null;
  onChainStatus?: number | null;
  onChainActor?: string | null;
  onChainTimestamp?: number | null;
  onChainError?: string | null;
  verifiedAt: string;
};

async function readError(response: Response): Promise<string> {
  try {
    const body = (await response.json()) as { detail?: string; title?: string };
    return body.detail ?? body.title ?? `${response.status} ${response.statusText}`;
  } catch {
    return `${response.status} ${response.statusText}`;
  }
}

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch(`${apiBaseUrl}${path}`, {
    cache: 'no-store',
    ...init,
  });

  if (!response.ok) {
    throw new Error(await readError(response));
  }

  return (await response.json()) as T;
}

export async function fetchBatches(): Promise<BatchSummary[]> {
  return request<BatchSummary[]>('/api/batches');
}

export async function fetchBatch(batchId: string): Promise<BatchDetail> {
  return request<BatchDetail>(`/api/batches/${encodeURIComponent(batchId)}`);
}

export async function submitSignature(
  batchId: string,
  body: SignatureRequest
): Promise<SignatureResponse> {
  return request<SignatureResponse>(`/api/batches/${encodeURIComponent(batchId)}/signatures`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  });
}

export async function verifyUpload(
  batchId: string,
  input: { metadataJson?: string; file?: File }
): Promise<VerifyResponse> {
  const form = new FormData();
  form.append('batchId', batchId);
  if (input.metadataJson) form.append('metadataJson', input.metadataJson);
  if (input.file) form.append('file', input.file);

  return request<VerifyResponse>('/api/verify', {
    method: 'POST',
    body: form,
  });
}
