import { HttpErrorResponse } from '@angular/common/http';

export const REFRESH_UNAVAILABLE_CODE = 'refresh_unavailable';

const SESSION_ENDING_STATUSES = new Set([400, 401, 403]);

export function isSessionEndingRefreshFailure(error: unknown): boolean {
  return error instanceof HttpErrorResponse && SESSION_ENDING_STATUSES.has(error.status);
}

export function isTemporaryRefreshFailure(error: unknown): boolean {
  if (!(error instanceof HttpErrorResponse)) {
    return true;
  }

  return !SESSION_ENDING_STATUSES.has(error.status);
}

export function isRefreshUnavailable(error: unknown): boolean {
  return (
    error instanceof HttpErrorResponse && error.error?.code === REFRESH_UNAVAILABLE_CODE
  );
}

export function createRefreshUnavailableError(cause: unknown): HttpErrorResponse {
  const status = cause instanceof HttpErrorResponse ? cause.status : 0;

  return new HttpErrorResponse({
    error: { code: REFRESH_UNAVAILABLE_CODE },
    status,
    statusText: 'Refresh Unavailable',
    url: cause instanceof HttpErrorResponse ? (cause.url ?? undefined) : undefined,
  });
}
