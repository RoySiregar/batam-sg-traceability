function normalizeNumber(value: number): string {
  if (!Number.isFinite(value)) {
    throw new Error('Canonical JSON does not support NaN/Infinity.');
  }

  if (Number.isInteger(value)) {
    return value.toString();
  }

  const text = value.toString();
  if (text.includes('e') || text.includes('E')) {
    throw new Error('Canonical JSON does not support exponent notation.');
  }

  return text.replace(/0+$/, '').replace(/\.$/, '');
}

function canonicalizeValue(value: unknown): string {
  if (value === null) return 'null';

  if (typeof value === 'string') return JSON.stringify(value);
  if (typeof value === 'boolean') return value ? 'true' : 'false';
  if (typeof value === 'number') return normalizeNumber(value);

  if (Array.isArray(value)) {
    return `[${value.map((item) => canonicalizeValue(item)).join(',')}]`;
  }

  if (typeof value === 'object') {
    const object = value as Record<string, unknown>;
    const keys = Object.keys(object).sort();
    const entries = keys.map((key) => `${JSON.stringify(key)}:${canonicalizeValue(object[key])}`);
    return `{${entries.join(',')}}`;
  }

  throw new Error(`Unsupported JSON value type: ${typeof value}`);
}

/**
 * Canonical JSON identical to the backend:
 * - object keys sorted ordinal
 * - no insignificant whitespace
 * - integers as digits; decimals without trailing zeros
 */
export function canonicalize(value: unknown): string {
  return canonicalizeValue(value);
}

export function canonicalizeJsonText(text: string): string {
  const clean = text.charCodeAt(0) === 0xfeff ? text.slice(1) : text;
  return canonicalize(JSON.parse(clean) as unknown);
}

export async function sha256HexBytes(data: BufferSource): Promise<string> {
  if (!globalThis.crypto?.subtle) {
    throw new Error('Web Crypto is not available in this browser.');
  }

  const digest = await globalThis.crypto.subtle.digest('SHA-256', data);
  const bytes = new Uint8Array(digest);
  return `0x${Array.from(bytes, (byte) => byte.toString(16).padStart(2, '0')).join('')}`;
}

export async function sha256Hex(text: string): Promise<string> {
  return sha256HexBytes(new TextEncoder().encode(text));
}
