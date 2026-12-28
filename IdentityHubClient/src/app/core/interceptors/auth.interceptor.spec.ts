import {
  HttpClient,
  HttpErrorResponse,
  provideHttpClient,
  withInterceptors,
} from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideZonelessChangeDetection } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TranslateService } from '@ngx-translate/core';
import { createFakeJwt } from '../../../testing/fake-jwt';
import { buildAuthResponse } from '../../../testing/fixtures';
import {
  createToastrSpy,
  provideTestAppConfig,
  provideTestBase,
  provideToastrSpy,
  useTestEnvironment,
} from '../../../testing/test-base';
import { provideTestTranslate } from '../../../testing/test-translate';
import {
  api,
  expectNoRequest,
  expectRequest,
  failWith,
  signIn,
  spyOnNavigation,
} from '../../../testing/test-utils';
import { AuthService } from '../services/auth.service';
import { NotificationService } from '../services/notification.service';
import { TokenStorageService } from '../services/token-storage.service';
import {
  CLIENT_HEADER,
  CREDENTIALED_AUTH_ENDPOINTS,
  authInterceptor,
  isCredentialedAuthEndpoint,
} from './auth.interceptor';

const RENEWED = buildAuthResponse({ accessToken: 'renewed-access' });

describe('authInterceptor', () => {
  useTestEnvironment();

  let http: HttpClient;
  let auth: AuthService;
  let toastr: ReturnType<typeof createToastrSpy>;
  let navigation: ReturnType<typeof spyOnNavigation>;

  beforeEach(() => {
    toastr = createToastrSpy();
    TestBed.configureTestingModule({
      providers: [
        provideTestBase(authInterceptor),
        provideTestTranslate(),
        provideToastrSpy(toastr),
      ],
    });
    http = TestBed.inject(HttpClient);
    auth = TestBed.inject(AuthService);
    navigation = spyOnNavigation();
  });

  function getProtected(path = '/api/sessions') {
    const next = vi.fn();
    const error = vi.fn<(error: HttpErrorResponse) => void>();
    http.get(api(path)).subscribe({ next, error });
    return { next, error };
  }

  it('apiRequest_WithSession_SendsBearerToken', () => {
    const { accessToken } = signIn();
    getProtected();

    const { headers } = expectRequest('GET', '/api/sessions').request;

    expect(headers.get('Authorization')).toBe(`Bearer ${accessToken}`);
    expect(headers.get('ngsw-bypass')).toBe('true');
  });

  it('apiRequest_WithoutSession_HasNoAuthorizationHeader', () => {
    getProtected();

    expect(expectRequest('GET', '/api/sessions').request.headers.has('Authorization')).toBe(false);
  });

  it('apiRequest_SendsADifferentCorrelationIdEachTime', () => {
    const ids = [1, 2].map(() => {
      getProtected();
      return expectRequest('GET', '/api/sessions').request.headers.get('X-Correlation-Id');
    });

    ids.forEach((id) => expect(id).toMatch(/^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/));
    expect(ids[0]).not.toBe(ids[1]);
  });

  it('apiRequest_WithoutRandomUuid_StillSendsAValidId', () => {
    const getRandomValues = crypto.getRandomValues.bind(crypto);
    vi.stubGlobal('crypto', { getRandomValues });
    getProtected();

    expect(expectRequest('GET', '/api/sessions').request.headers.get('X-Correlation-Id')).toMatch(
      /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/,
    );
  });

  it.each([
    [500, true],
    [404, false],
  ])('status %i_ShowsTheSupportCode %s', (status, isShown) => {
    const { error } = getProtected();
    failWith(expectRequest('GET', '/api/sessions'), status, null, {
      'X-Correlation-Id': 'fake-correlation',
    });

    TestBed.inject(NotificationService).fromError(error.mock.calls[0][0]);

    expect(toastr.error.mock.calls[0][0].includes('Código de suporte: fake-correlation')).toBe(
      isShown,
    );
  });

  it('externalRequest_WithSession_DoesNotLeakTheToken', () => {
    signIn();
    http.get('https://external.example.test/data').subscribe();

    const { headers } = TestBed.inject(HttpTestingController).expectOne(
      'https://external.example.test/data',
    ).request;

    expect(headers.has('Authorization')).toBe(false);
    expect(headers.has('ngsw-bypass')).toBe(false);
    expect(headers.has('X-Correlation-Id')).toBe(false);
  });

  it('sameOriginMode_AttachesTokenOnlyToRelativeApiRequests', () => {
    TestBed.resetTestingModule();
    toastr = createToastrSpy();
    TestBed.configureTestingModule({
      providers: [
        provideZonelessChangeDetection(),
        provideTestAppConfig(''),
        provideRouter([]),
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
        provideTestTranslate(),
        provideToastrSpy(toastr),
      ],
    });
    http = TestBed.inject(HttpClient);
    auth = TestBed.inject(AuthService);
    navigation = spyOnNavigation();

    const { accessToken } = signIn();
    http.get('/api/sessions').subscribe();
    http.get('https://external.example.test/data').subscribe();

    const protectedRequest = TestBed.inject(HttpTestingController).expectOne('/api/sessions');
    expect(protectedRequest.request.headers.get('Authorization')).toBe(`Bearer ${accessToken}`);
    expect(protectedRequest.request.headers.has('X-Correlation-Id')).toBe(true);
    protectedRequest.flush([]);

    const external = TestBed.inject(HttpTestingController).expectOne(
      'https://external.example.test/data',
    );
    expect(external.request.headers.has('Authorization')).toBe(false);
    external.flush({});
  });

  it.each([
    'login',
    'login/two-factor',
    'register',
    'registration-roles',
    'registration-options',
    'confirm-email',
    'resend-confirmation',
    'forgot-password',
    'reset-password',
    'refresh-token',
    'logout',
  ])('publicEndpoint %s_WithSession_HasNoAuthorizationHeader', (endpoint) => {
    signIn();
    http.post(api(`/api/auth/${endpoint}`), {}).subscribe();

    expect(
      expectRequest('POST', `/api/auth/${endpoint}`).request.headers.has('Authorization'),
    ).toBe(false);
  });

  it('authenticatedAuthEndpoint change-password_SendsBearerTokenWithoutCredentials', () => {
    signIn();
    http.post(api('/api/auth/change-password'), {}).subscribe();

    const { request } = expectRequest('POST', '/api/auth/change-password');
    expect(request.headers.has('Authorization')).toBe(true);
    expect(request.withCredentials).toBe(false);
    expect(request.headers.has(CLIENT_HEADER)).toBe(false);
  });

  it('credentialedEndpoints_AreExactlyTheFourCookieRoutes', () => {
    expect([...CREDENTIALED_AUTH_ENDPOINTS]).toEqual([
      '/api/auth/login',
      '/api/auth/login/two-factor',
      '/api/auth/refresh-token',
      '/api/auth/logout',
    ]);
  });

  it.each(['login', 'login/two-factor', 'refresh-token', 'logout'])(
    'credentialedEndpoint %s_SendsTheCookieAndTheClientHeader',
    (endpoint) => {
      http.post(api(`/api/auth/${endpoint}`), null).subscribe();

      const { request } = expectRequest('POST', `/api/auth/${endpoint}`);
      expect(request.withCredentials).toBe(true);
      expect(request.headers.get(CLIENT_HEADER)).toBe('web');
    },
  );

  it.each([
    '/api/auth/register',
    '/api/auth/reset-password',
    '/api/auth/change-password',
    '/api/users/me',
    '/api/oidc/session',
  ])('otherApiRequest %s_DoesNotSendTheClientHeader', (path) => {
    http.post(api(path), {}).subscribe();

    const { request } = expectRequest('POST', path);
    expect(request.headers.has(CLIENT_HEADER)).toBe(false);
  });

  it('externalRequest_ToACookieLookingPath_GetsNoCredentialsNorHeader', () => {
    http.post('https://external.example.test/api/auth/refresh-token', null).subscribe();

    const { request } = TestBed.inject(HttpTestingController).expectOne(
      'https://external.example.test/api/auth/refresh-token',
    );
    expect(request.withCredentials).toBe(false);
    expect(request.headers.has(CLIENT_HEADER)).toBe(false);
  });

  it.each([
    ['https://localhost:5001/api/auth/refresh-token', true],
    ['/api/auth/logout?x=1', true],
    ['/api/auth/login/two-factor', true],
    ['/api/auth/refresh-token-extra', false],
    ['http://[invalid', false],
  ])('isCredentialedAuthEndpoint %s_Is%s', (url, expected) => {
    expect(isCredentialedAuthEndpoint(url)).toBe(expected);
  });

  it('unauthorized_RefreshesTokenAndRepeatsTheRequestOnce', () => {
    signIn();
    const { next, error } = getProtected();

    failWith(expectRequest('GET', '/api/sessions'), 401);
    expectRequest('POST', '/api/auth/refresh-token').flush(RENEWED);
    const retry = expectRequest('GET', '/api/sessions');
    expect(retry.request.headers.get('Authorization')).toBe('Bearer renewed-access');
    retry.flush(['ok']);

    expect(next).toHaveBeenCalledExactlyOnceWith(['ok']);
    expect(error).not.toHaveBeenCalled();
  });

  it('unauthorized_SimultaneousRequests_ShareOneRefresh', () => {
    signIn();
    const first = getProtected('/api/sessions');
    const second = getProtected('/api/api-keys');

    failWith(expectRequest('GET', '/api/sessions'), 401);
    failWith(expectRequest('GET', '/api/api-keys'), 401);
    expectRequest('POST', '/api/auth/refresh-token').flush(RENEWED);
    expectRequest('GET', '/api/sessions').flush('first');
    expectRequest('GET', '/api/api-keys').flush('second');

    expect(first.next).toHaveBeenCalledWith('first');
    expect(second.next).toHaveBeenCalledWith('second');
  });

  it('unauthorized_WhenRefreshFails_EndsSessionAndGoesToLogin', () => {
    signIn();
    const { error } = getProtected();

    failWith(expectRequest('GET', '/api/sessions'), 401);
    failWith(expectRequest('POST', '/api/auth/refresh-token'), 401);

    expect(error).toHaveBeenCalledOnce();
    expect(auth.isAuthenticated()).toBe(false);
    expect(localStorage.length).toBe(0);
    expect(navigation.navigate).toHaveBeenCalledExactlyOnceWith(['/login'], {});
    expectNoRequest('/api/auth/refresh-token');
    expectNoRequest('/api/sessions');
  });

  it('expiredToken_WithRejectedRefresh_IsTreatedAsInvalidSession', () => {
    signIn({ accessToken: createFakeJwt({ sub: 'user-1', exp: 1 }) });
    getProtected();

    failWith(expectRequest('GET', '/api/sessions'), 401);
    failWith(expectRequest('POST', '/api/auth/refresh-token'), 401);

    expect(TestBed.inject(TokenStorageService).getAccessToken()).toBeNull();
    expect(auth.isAuthenticated()).toBe(false);
  });

  it('unauthorized_WhenRepeatedRequestIsAlsoRejected_EndsSessionWithoutLooping', () => {
    signIn();
    const { error } = getProtected();

    failWith(expectRequest('GET', '/api/sessions'), 401);
    expectRequest('POST', '/api/auth/refresh-token').flush(RENEWED);
    failWith(expectRequest('GET', '/api/sessions'), 401);

    expect(error).toHaveBeenCalledOnce();
    expect(auth.isAuthenticated()).toBe(false);
    expectNoRequest('/api/auth/refresh-token');
  });

  it('tokenOutdated_RefreshesOnceAndRepeatsEveryPendingRequest', () => {
    signIn();
    const first = getProtected('/api/sessions');
    const second = getProtected('/api/api-keys');

    failWith(expectRequest('GET', '/api/sessions'), 401, { code: 'token_outdated' });
    failWith(expectRequest('GET', '/api/api-keys'), 401, { code: 'token_outdated' });
    expectRequest('POST', '/api/auth/refresh-token').flush(RENEWED);
    expectRequest('GET', '/api/sessions').flush('first');
    expectRequest('GET', '/api/api-keys').flush('second');

    expect(first.next).toHaveBeenCalledExactlyOnceWith('first');
    expect(second.next).toHaveBeenCalledExactlyOnceWith('second');
    expect(auth.isAuthenticated()).toBe(true);
    expect(toastr.error).not.toHaveBeenCalled();
  });

  it('tokenOutdated_WhenTheRenewedTokenIsAlsoOutdated_EndsSessionWithoutLooping', () => {
    signIn();
    const { error } = getProtected();

    failWith(expectRequest('GET', '/api/sessions'), 401, { code: 'token_outdated' });
    expectRequest('POST', '/api/auth/refresh-token').flush(RENEWED);
    failWith(expectRequest('GET', '/api/sessions'), 401, { code: 'token_outdated' });

    expect(error).toHaveBeenCalledOnce();
    expect(auth.isAuthenticated()).toBe(false);
    expectNoRequest('/api/auth/refresh-token');
    expectNoRequest('/api/sessions');
  });

  it('sessionRevoked_EndsSessionWithoutRefreshingAndWarnsOnce', () => {
    signIn();
    const notifications = TestBed.inject(NotificationService);
    const first = getProtected('/api/sessions');
    first.error.mockImplementation((error) => notifications.fromError(error));
    const second = getProtected('/api/api-keys');

    failWith(expectRequest('GET', '/api/sessions'), 401, { code: 'session_revoked' });
    failWith(expectRequest('GET', '/api/api-keys'), 401, { code: 'session_revoked' });

    expectNoRequest('/api/auth/refresh-token');
    expect(first.error).toHaveBeenCalledOnce();
    expect(second.error).toHaveBeenCalledOnce();
    expect(auth.isAuthenticated()).toBe(false);
    expect(localStorage.length).toBe(0);
    expect(navigation.navigate).toHaveBeenCalledExactlyOnceWith(['/login'], {});
    expect(toastr.error).toHaveBeenCalledOnce();
    expect(toastr.error.mock.calls[0][0]).toBe('Sessão encerrada');
  });

  it('sessionRevoked_AfterTheRefresh_EndsSessionAndWarns', () => {
    signIn();
    getProtected();

    failWith(expectRequest('GET', '/api/sessions'), 401, { code: 'token_outdated' });
    expectRequest('POST', '/api/auth/refresh-token').flush(RENEWED);
    failWith(expectRequest('GET', '/api/sessions'), 401, { code: 'session_revoked' });

    expectNoRequest('/api/auth/refresh-token');
    expect(auth.isAuthenticated()).toBe(false);
    expect(toastr.error).toHaveBeenCalledOnce();
  });

  it('sessionRevoked_ForATokenAlreadyReplaced_KeepsTheNewSession', () => {
    signIn();
    getProtected();
    signIn({ accessToken: 'another-session' });

    failWith(expectRequest('GET', '/api/sessions'), 401, { code: 'session_revoked' });

    expect(auth.isAuthenticated()).toBe(true);
    expect(navigation.navigate).not.toHaveBeenCalled();
  });

  it('sessionValidationUnavailable_KeepsTheSessionAndShowsTheTemporaryMessage', () => {
    signIn();
    const { error } = getProtected();
    const notifications = TestBed.inject(NotificationService);
    error.mockImplementation((failure) => notifications.fromError(failure));

    failWith(expectRequest('GET', '/api/sessions'), 503, {
      code: 'session_validation_unavailable',
    });

    expectNoRequest('/api/auth/refresh-token');
    expect(auth.isAuthenticated()).toBe(true);
    expect(navigation.navigate).not.toHaveBeenCalled();
    expect(toastr.error.mock.calls[0][0]).toBe('Validação indisponível');
  });

  it.each([0, 429, 500, 502, 503, 504])(
    'unauthorized_WhenRefreshFailsTemporarilyWithStatus %i_KeepsTheSession',
    (status) => {
      signIn();
      const { error } = getProtected();

      failWith(expectRequest('GET', '/api/sessions'), 401);
      failWith(expectRequest('POST', '/api/auth/refresh-token'), status, null, {
        'Retry-After': '10',
      });

      expect(error.mock.calls[0][0].error?.code).toBe('refresh_unavailable');
      expect(auth.isAuthenticated()).toBe(true);
      expect(localStorage.length).toBeGreaterThan(0);
      expect(navigation.navigate).not.toHaveBeenCalled();
      expect(toastr.error).toHaveBeenCalledOnce();
      expectNoRequest('/api/sessions');
    },
  );

  it.each([400, 401, 403])(
    'unauthorized_WhenRefreshIsRefusedWithStatus %i_EndsSession',
    (status) => {
      signIn();
      const { error } = getProtected();

      failWith(expectRequest('GET', '/api/sessions'), 401);
      failWith(expectRequest('POST', '/api/auth/refresh-token'), status);

      expect(error).toHaveBeenCalledOnce();
      expect(auth.isAuthenticated()).toBe(false);
      expect(localStorage.length).toBe(0);
      expect(navigation.navigate).toHaveBeenCalledExactlyOnceWith(['/login'], {});
    },
  );

  it('unauthorized_WhenRefreshReportsReuse_EndsSessionWithCompromiseNotice', () => {
    signIn();
    const { error } = getProtected();

    failWith(expectRequest('GET', '/api/sessions'), 401);
    failWith(expectRequest('POST', '/api/auth/refresh-token'), 401, {
      code: 'refresh_token_reused',
    });

    expect(error).toHaveBeenCalledOnce();
    expect(auth.isAuthenticated()).toBe(false);
    expect(localStorage.length).toBe(0);
    expect(navigation.navigate).toHaveBeenCalledExactlyOnceWith(['/login'], {
      queryParams: { sessionCompromised: '1' },
    });
  });

  it('unauthorized_WithoutRefreshToken_DoesNotTryToRefresh', () => {
    const { error } = getProtected();

    failWith(expectRequest('GET', '/api/sessions'), 401);

    expect(error).toHaveBeenCalledOnce();
    expectNoRequest('/api/auth/refresh-token');
  });

  it('unauthorized_OnLogin_DoesNotTryToRefresh', () => {
    signIn();
    const error = vi.fn();
    http.post(api('/api/auth/login'), {}).subscribe({ error });

    failWith(expectRequest('POST', '/api/auth/login'), 401);

    expect(error).toHaveBeenCalledOnce();
    expectNoRequest('/api/auth/refresh-token');
  });

  it.each([403, 429, 500])('status %i_DoesNotTriggerRefreshNorEndTheSession', (status) => {
    signIn();
    const { error } = getProtected();

    failWith(expectRequest('GET', '/api/sessions'), status);

    expect(error.mock.calls[0][0].status).toBe(status);
    expectNoRequest('/api/auth/refresh-token');
    expect(auth.isAuthenticated()).toBe(true);
    expect(navigation.navigate).not.toHaveBeenCalled();
  });

  it.each([502, 503, 504])('proxyError %i_KeepsTheSessionAndDoesNotRefresh', (status) => {
    signIn();
    const { error } = getProtected();

    failWith(expectRequest('GET', '/api/sessions'), status, { code: 'upstream_unavailable' });

    expect(error.mock.calls[0][0].error?.code).toBe('upstream_unavailable');
    expectNoRequest('/api/auth/refresh-token');
    expect(auth.isAuthenticated()).toBe(true);
    expect(navigation.navigate).not.toHaveBeenCalled();
  });

  it('unauthorized_WhenTheProxyCannotReachTheApiDuringRefresh_KeepsTheSession', () => {
    signIn();
    const { error } = getProtected();

    failWith(expectRequest('GET', '/api/sessions'), 401);
    failWith(expectRequest('POST', '/api/auth/refresh-token'), 502, {
      code: 'upstream_unavailable',
    });

    expect(error.mock.calls[0][0].error?.code).toBe('refresh_unavailable');
    expect(auth.isAuthenticated()).toBe(true);
    expect(navigation.navigate).not.toHaveBeenCalled();
  });

  it('forbidden_WithPasswordChangeRequired_GoesToChangePassword', () => {
    signIn();
    getProtected();

    failWith(expectRequest('GET', '/api/sessions'), 403, { code: 'password_change_required' });

    expect(auth.mustChangePassword()).toBe(true);
    expect(navigation.navigate).toHaveBeenCalledExactlyOnceWith(['/change-password']);
  });

  it('forbidden_WithPasswordChangeRequiredAfterRefresh_GoesToChangePassword', () => {
    signIn();
    getProtected();

    failWith(expectRequest('GET', '/api/sessions'), 401);
    expectRequest('POST', '/api/auth/refresh-token').flush(RENEWED);
    failWith(expectRequest('GET', '/api/sessions'), 403, { code: 'password_change_required' });

    expect(navigation.navigate).toHaveBeenCalledExactlyOnceWith(['/change-password']);
  });

  it('rateLimited_ErrorReachesTheToastWithTheRetryAfterSeconds', () => {
    signIn();
    TestBed.inject(TranslateService).use('pt');
    const notifications = TestBed.inject(NotificationService);
    http.get(api('/api/sessions')).subscribe({ error: (error) => notifications.fromError(error) });

    failWith(expectRequest('GET', '/api/sessions'), 429, null, { 'Retry-After': '42' });

    expect(toastr.error.mock.calls[0][0]).toBe('Aguarde 42 segundos');
  });
});
