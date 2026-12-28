import { HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { TranslateService } from '@ngx-translate/core';
import { useTestEnvironment } from '../../../testing/test-base';
import { TEST_TRANSLATIONS, provideTestTranslate } from '../../../testing/test-translate';
import { getErrorMessage } from './api-error';

function httpError(status: number, error: unknown = null, retryAfter?: string): HttpErrorResponse {
  const headers = new HttpHeaders(retryAfter === undefined ? {} : { 'Retry-After': retryAfter });
  return new HttpErrorResponse({ status, error, headers });
}

describe.each(['pt', 'en'] as const)('getErrorMessage in %s', (language) => {
  useTestEnvironment();

  const { errors } = TEST_TRANSLATIONS[language] as unknown as { errors: Record<string, string> };
  const { codes } = errors as unknown as { codes: Record<string, string> };

  beforeEach(() => TestBed.configureTestingModule({ providers: [provideTestTranslate(language)] }));

  function message(error: unknown): string {
    return getErrorMessage(error, TestBed.inject(TranslateService));
  }

  it('validationErrors_AreJoined', () => {
    const body = { errors: { Email: ['Invalid email'], Password: ['Too short', 'Needs a digit'] } };

    expect(message(httpError(400, body))).toBe('Invalid email Too short Needs a digit');
  });

  it('badRequest_WithOnlyDetail_UsesTheDetail', () => {
    expect(message(httpError(400, { detail: 'Fictitious detail' }))).toBe('Fictitious detail');
  });

  it.each([
    ['password_change_required', errors['passwordChangeRequired']],
    ['audit_unavailable', errors['auditUnavailable']],
    ['session_revoked', errors['sessionRevoked']],
    ['session_validation_unavailable', errors['sessionValidationUnavailable']],
    ['role_not_allowed', errors['roleNotAllowed']],
    ['privilege_escalation', errors['privilegeEscalation']],
    ['admin_account_restricted', errors['adminAccountRestricted']],
    ['self_deactivation', codes['self_deactivation']],
    ['registration_closed', errors['registrationClosed']],
  ])('knownCode %s_IsTranslated', (code, expected) => {
    expect(message(httpError(403, { code }))).toBe(expected);
  });

  it.each([
    [413, 'request_too_large'],
    [502, 'upstream_unavailable'],
    [503, 'upstream_unavailable'],
    [504, 'upstream_unavailable'],
  ])('proxyStatus %i_WithCode %s_ShowsItsOwnText', (status, code) => {
    expect(codes[code]).toBeTruthy();
    expect(message(httpError(status, { code }))).toBe(codes[code]);
  });

  it.each([
    [401, 'authentication_required', 'unauthorized'],
    [401, 'invalid_credentials', 'unauthorized'],
    [401, 'invalid_refresh_token', 'unauthorized'],
    [403, 'permission_denied', 'forbidden'],
    [404, 'not_found', 'notFound'],
    [404, 'api_key_not_found', 'notFound'],
    [409, 'registration_conflict', 'conflict'],
    [415, 'unsupported_media_type', 'generic'],
  ])('status %i_WithCode %s_KeepsTheStatusText %s', (status, code, key) => {
    expect(message(httpError(status, { code }))).toBe(errors[key]);
  });

  it.each(['invalid_request', 'password_policy', 'invalid_page'])(
    'badRequest_WithCodeWithoutKey %s_KeepsTheServerDetail',
    (code) => {
      expect(message(httpError(400, { code, detail: 'Fictitious detail' }))).toBe(
        'Fictitious detail',
      );
    },
  );

  it('internalError_KeepsTheSupportCode', () => {
    expect(message(httpError(500, { code: 'internal_error', correlationId: 'abc-123' }))).toBe(
      `${errors['generic']} ${language === 'pt' ? 'Código de suporte' : 'Support code'}: abc-123`,
    );
  });

  it('unknownCode_FallsBackToTheStatus', () => {
    expect(message(httpError(409, { code: 'never_seen' }))).toBe(errors['conflict']);
  });

  it.each([
    [0, 'network'],
    [400, 'validation'],
    [401, 'unauthorized'],
    [403, 'forbidden'],
    [404, 'notFound'],
    [409, 'conflict'],
    [500, 'generic'],
  ])('status %i_WithEmptyBody_Uses %s', (status, key) => {
    expect(message(httpError(status))).toBe(errors[key]);
  });

  it.each([
    ['30', '30'],
    ['1.2', '2'],
  ])('tooManyRequests_WithRetryAfter %s_ShowsTheSeconds', (header, seconds) => {
    expect(message(httpError(429, null, header))).toBe(
      errors['rateLimited'].replace('{{seconds}}', seconds),
    );
  });

  it.each([
    ['90', '2'],
    ['30', '1'],
    [undefined, '1'],
  ])('loginBlocked_WithRetryAfter %s_ShowsTheMinutes %s', (header, minutes) => {
    expect(message(httpError(429, { code: 'login_temporarily_blocked' }, header))).toBe(
      errors['loginTemporarilyBlocked'].replace('{{minutes}}', minutes),
    );
  });

  it.each([undefined, '0', '-5', 'Wed, 01 Jan 2030 00:00:00 GMT'])(
    'tooManyRequests_WithUnusableRetryAfter %s_UsesTheGenericText',
    (header) => {
      expect(message(httpError(429, null, header))).toBe(errors['tooManyRequests']);
    },
  );

  it('serverError_ShowsTheSupportCodeAndNothingElse', () => {
    const body = { detail: 'internal detail', correlationId: 'from-body' };
    const support = (id: string) =>
      `${errors['generic']} ${language === 'pt' ? 'Código de suporte' : 'Support code'}: ${id}`;

    expect(message(httpError(500, body))).toBe(support('from-body'));
    expect(
      message(
        new HttpErrorResponse({
          status: 503,
          error: body,
          headers: new HttpHeaders({ 'X-Correlation-Id': 'from-header' }),
        }),
      ),
    ).toBe(support('from-header'));
  });

  it('clientError_HasNoSupportCode', () => {
    expect(message(httpError(404, { correlationId: 'from-body' }))).toBe(errors['notFound']);
  });

  it.each(['<b>x</b>', 'a b', 'x'.repeat(65), 42])('invalidSupportCode %s_IsIgnored', (id) => {
    expect(message(httpError(500, { correlationId: id }))).toBe(errors['generic']);
  });

  it('nonHttpError_UsesTheGenericText', () => {
    expect(message(new Error('internal detail'))).toBe(errors['generic']);
  });
});
