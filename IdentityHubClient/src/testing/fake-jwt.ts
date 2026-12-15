export interface FakeJwtPayload {
  sub?: string;
  exp?: number;
  role?: string | string[];
  permission?: string | string[];
  pwd_change?: 'true' | 'false';
  [claim: string]: unknown;
}

function toBase64Url(value: object): string {
  const bytes = new TextEncoder().encode(JSON.stringify(value));
  const binary = Array.from(bytes, (byte) => String.fromCharCode(byte)).join('');

  return btoa(binary).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}

export function createFakeJwt(payload: FakeJwtPayload = {}): string {
  return [toBase64Url({ alg: 'none', typ: 'JWT' }), toBase64Url(payload), 'fake-signature'].join(
    '.',
  );
}
