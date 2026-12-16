import { HttpErrorResponse } from '@angular/common/http';

export const CORRELATION_HEADER = 'X-Correlation-Id';

const VALID_ID = /^[A-Za-z0-9_.-]{1,64}$/;

export function createCorrelationId(): string {
  if (typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }

  const bytes = crypto.getRandomValues(new Uint8Array(16));
  bytes[6] = (bytes[6] & 0x0f) | 0x40;
  bytes[8] = (bytes[8] & 0x3f) | 0x80;
  const hex = Array.from(bytes, (byte) => byte.toString(16).padStart(2, '0')).join('');

  return hex.replace(/^(.{8})(.{4})(.{4})(.{4})(.{12})$/, '$1-$2-$3-$4-$5');
}

export function readCorrelationId(error: HttpErrorResponse): string | null {
  const id: unknown = error.headers.get(CORRELATION_HEADER) ?? error.error?.correlationId;

  return typeof id === 'string' && VALID_ID.test(id) ? id : null;
}
