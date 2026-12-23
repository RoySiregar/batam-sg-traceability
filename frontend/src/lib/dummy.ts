import type { BatchCheckpoint, BatchDetail, BatchItem, BatchSummary } from '@/lib/api';
import type { AnchorStatusName, BatchStatusName } from '@/lib/web3/abi';

const hash = (char: string) => `0x${char.repeat(64)}`;

const suppliers = [
  'Batam Precision Manufacturing',
  'Batam Semiconductor Packaging',
  'Precision Molding Batam',
  'Batam Cable Works',
  'Batam PCB Technologies',
];

const buyers = [
  'Singapore Electronics Pte Ltd',
  'Lion City Devices',
  'SG Medical Instruments',
  'Jurong Instruments',
  'SG Robotics',
];

const products = [
  'PCB Assembly',
  'IC Packaging',
  'Medical-grade Enclosure',
  'Sensor Harness',
  'Control Boards',
];

const actors = {
  supplier: '0xe05fcC23807536bEe418f142D19fa0d21BB0cfF7',
  qc: '0x0376AAc07Ad725E01357B1725B5ceC61aE10473c',
  buyer: '0xBa5359FaC9736E687C39D9613de3E8fa6C7af1ce',
};

function item(index: number, sku: string, description: string, quantity: number): BatchItem {
  const canonicalJson = JSON.stringify({ description, quantity, sku, unit: 'pcs' });
  return {
    itemIndex: index,
    sku,
    description,
    quantity,
    unit: 'pcs',
    canonicalJson,
    itemHash: hash(String(index + 1)),
  };
}

function makeItems(seed: number): BatchItem[] {
  return [
    item(0, `PCB-${seed}A`, 'Main control board', 300 + seed * 20),
    item(1, `PCB-${seed}B`, 'Power board', 200 + seed * 10),
    item(2, `PCB-${seed}C`, 'Sensor interface', 100 + seed * 5),
  ];
}

function makeSummary(
  index: number,
  status: BatchStatusName,
  anchorStatus: AnchorStatusName
): BatchSummary {
  const day = 14 + index;
  return {
    id: `demo-${index + 1}`,
    batchId: hash(String(index + 1)),
    batchCode: `BATCH-2026-${String(index + 1).padStart(4, '0')}`,
    supplierName: suppliers[index % suppliers.length],
    buyerName: buyers[index % buyers.length],
    origin: 'Batam',
    destination: 'Singapore',
    product: products[index % products.length],
    quantity: 800 + index * 240,
    docHash: hash(String(index + 3)),
    merkleRoot: hash(String(index + 5)),
    status,
    anchorStatus,
    onChainTxHash: anchorStatus === 'CONFIRMED' ? hash(String(index + 7)) : null,
    createdAt: `2026-12-${String(day).padStart(2, '0')}T08:00:00.000Z`,
    updatedAt: `2026-12-${String(day).padStart(2, '0')}T12:00:00.000Z`,
  };
}

const summaries: BatchSummary[] = [
  makeSummary(0, 'QCPassed', 'PENDING_ANCHOR'),
  makeSummary(1, 'Delivered', 'CONFIRMED'),
  makeSummary(2, 'Created', 'PENDING_ANCHOR'),
  makeSummary(3, 'ExportCleared', 'CONFIRMED'),
  makeSummary(4, 'QCPassed', 'FAILED'),
];

const statusOrder: BatchStatusName[] = ['Created', 'QCPassed', 'ExportCleared', 'Delivered'];

function makeCheckpoints(summary: BatchSummary): BatchCheckpoint[] {
  const lastIndex = statusOrder.indexOf(summary.status);
  return statusOrder.slice(0, lastIndex + 1).map((status, index) => {
    const actor =
      status === 'QCPassed'
        ? actors.qc
        : status === 'Delivered'
          ? actors.buyer
          : actors.supplier;

    return {
      id: `${summary.id}-cp-${index}`,
      status,
      merkleRoot: summary.merkleRoot,
      docHash: summary.docHash,
      actor,
      nonce: index,
      deadline: 1797900000 + index,
      signature: `0x${'ab'.repeat(65)}`,
      anchorStatus: summary.anchorStatus,
      txHash: summary.anchorStatus === 'CONFIRMED' ? hash(String(index + 7)) : null,
      createdAt: summary.createdAt,
    };
  });
}

function makeDetail(summary: BatchSummary): BatchDetail {
  const items = makeItems(summaries.indexOf(summary));
  const metadata = {
    batchCode: summary.batchCode,
    supplierName: summary.supplierName,
    buyerName: summary.buyerName,
    origin: summary.origin,
    destination: summary.destination,
    product: summary.product,
    quantity: summary.quantity,
    items: items.map(({ sku, description, quantity, unit }) => ({
      sku,
      description,
      quantity,
      unit,
    })),
  };

  return {
    ...summary,
    metadataJson: JSON.stringify(metadata),
    certificateFileName: `${summary.batchCode}-certificate.txt`,
    certificateHash: hash(String(summaries.indexOf(summary) + 9)),
    items,
    checkpoints: makeCheckpoints(summary),
  };
}

export const dummyBatches = summaries;
export const dummyDetails = summaries.map(makeDetail);

export function getDummyBatch(batchIdOrCode: string) {
  const value = batchIdOrCode.toLowerCase();
  return (
    dummyDetails.find(
      (batch) =>
        batch.batchId.toLowerCase() === value || batch.batchCode.toLowerCase() === value
    ) ?? null
  );
}
