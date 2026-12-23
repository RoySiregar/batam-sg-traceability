import { VerifyView } from '@/components/VerifyView';

export default async function VerifyPage({
  params,
}: {
  params: Promise<{ batchId: string }>;
}) {
  const { batchId } = await params;
  return <VerifyView batchId={batchId} />;
}
