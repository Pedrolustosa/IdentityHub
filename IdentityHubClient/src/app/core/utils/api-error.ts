import { HttpErrorResponse } from '@angular/common/http';
import { TranslateService } from '@ngx-translate/core';
import { readCorrelationId } from './correlation-id';

const CODE_KEYS: Readonly<Record<string, string>> = {
  audit_unavailable: 'errors.auditUnavailable',
  password_change_required: 'errors.passwordChangeRequired',
  role_not_allowed: 'errors.roleNotAllowed',
  invalid_role: 'errors.invalidRole',
  session_revoked: 'errors.sessionRevoked',
  session_validation_unavailable: 'errors.sessionValidationUnavailable',
  refresh_token_reused: 'errors.sessionCompromised',
  csrf_rejected: 'errors.csrfRejected',
  privilege_escalation: 'errors.privilegeEscalation',
  admin_account_restricted: 'errors.adminAccountRestricted',
  email_not_confirmed: 'errors.emailNotConfirmed',
  registration_closed: 'errors.registrationClosed',
  authentication_required: 'errors.unauthorized',
  invalid_credentials: 'errors.unauthorized',
  token_outdated: 'errors.unauthorized',
  refresh_token_missing: 'errors.unauthorized',
  invalid_refresh_token: 'errors.unauthorized',
  session_not_identified: 'errors.unauthorized',
  permission_denied: 'errors.forbidden',
  session_not_allowed: 'errors.forbidden',
  not_found: 'errors.notFound',
  access_request_not_found: 'errors.notFound',
  api_key_not_found: 'errors.notFound',
  oidc_authorization_not_found: 'errors.notFound',
  session_not_found: 'errors.notFound',
  avatar_not_found: 'errors.notFound',
  registration_conflict: 'errors.conflict',
  method_not_allowed: 'errors.generic',
  request_too_large: 'errors.generic',
  unsupported_media_type: 'errors.generic',
  avatar_storage_unavailable: 'errors.generic',
  internal_error: 'errors.generic',
};

export function errorCodeKey(code: string): string {
  return CODE_KEYS[code] ?? `errors.codes.${code}`;
}

export function hasErrorCode(error: unknown, code: string): boolean {
  return error instanceof HttpErrorResponse && error.error?.code === code;
}

export function getErrorMessage(error: unknown, translate: TranslateService): string {
  if (!(error instanceof HttpErrorResponse)) {
    return translate.instant('errors.generic');
  }

  const message = describeError(error, translate);
  const id = error.status >= 500 ? readCorrelationId(error) : null;

  return id === null ? message : `${message} ${translate.instant('support.correlationId', { id })}`;
}

function describeError(error: HttpErrorResponse, translate: TranslateService): string {
  if (error.status === 429) {
    const seconds = getRetryAfterSeconds(error);

    if (error.error?.code === 'login_temporarily_blocked') {
      return translate.instant('errors.loginTemporarilyBlocked', {
        minutes: Math.max(1, Math.ceil((seconds ?? 60) / 60)),
      });
    }

    return seconds === null
      ? translate.instant('errors.tooManyRequests')
      : translate.instant('errors.rateLimited', { seconds });
  }

  const code: unknown = error.error?.code;

  if (typeof code === 'string') {
    const key = errorCodeKey(code);
    const message: string = translate.instant(key);

    if (message !== key) {
      return message;
    }
  }

  switch (error.status) {
    case 0:
      return translate.instant('errors.network');
    case 401:
      return translate.instant('errors.unauthorized');
    case 403:
      return translate.instant('errors.forbidden');
    case 404:
      return translate.instant('errors.notFound');
    case 409:
      return translate.instant('errors.conflict');
    case 400:
      return getValidationDetail(error) ?? translate.instant('errors.validation');
    default:
      return translate.instant('errors.generic');
  }
}

function getRetryAfterSeconds(error: HttpErrorResponse): number | null {
  const seconds = Number(error.headers.get('Retry-After') ?? NaN);

  return Number.isFinite(seconds) && seconds > 0 ? Math.ceil(seconds) : null;
}

function getValidationDetail(error: HttpErrorResponse): string | null {
  const body = error.error;

  if (body?.errors && typeof body.errors === 'object') {
    const messages = (Object.values(body.errors) as string[][]).flat();

    if (messages.length > 0) {
      return messages.join(' ');
    }
  }

  return typeof body?.detail === 'string' ? body.detail : null;
}
