import { TestBed } from '@angular/core/testing';
import { LoginResponse } from '../models/auth.models';
import { createFakeJwt } from '../../../testing/fake-jwt';
import {
  OTHER_PASSWORD,
  VALID_PASSWORD,
  buildAuthResponse,
  buildUser,
} from '../../../testing/fixtures';
import { provideTestBase, useTestEnvironment } from '../../../testing/test-base';
import {
  api,
  expectNoRequest,
  expectRequest,
  failWith,
  signIn,
  spyOnNavigation,
} from '../../../testing/test-utils';
import { AuthService } from './auth.service';
import { TokenStorageService } from './token-storage.service';

const CREDENTIALS = { email: 'ana@example.test', password: VALID_PASSWORD };

function createStorageEvent(key: string, newValue: string | null): Event {
  const event = new Event('storage');
  Object.defineProperties(event, {
    key: { value: key },
    newValue: { value: newValue },
    storageArea: { value: localStorage },
  });
  return event;
}

function loginResponse(overrides: Partial<LoginResponse> = {}): LoginResponse {
  return {
    requiresTwoFactor: false,
    challengeToken: null,
    auth: buildAuthResponse(),
    mustChangePassword: false,
    ...overrides,
  };
}

describe('AuthService', () => {
  useTestEnvironment();

  let auth: AuthService;
  let storage: TokenStorageService;
  let navigation: ReturnType<typeof spyOnNavigation>;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideTestBase()] });
    auth = TestBed.inject(AuthService);
    storage = TestBed.inject(TokenStorageService);
    navigation = spyOnNavigation();
  });

  function startChallenge(): void {
    auth.login(CREDENTIALS).subscribe();
    expectRequest('POST', '/api/auth/login').flush(
      loginResponse({ requiresTwoFactor: true, challengeToken: 'fake-challenge', auth: null }),
    );
  }

  it('login_WithValidCredentials_StoresTokensAndUser', () => {
    auth.login(CREDENTIALS).subscribe();

    const request = expectRequest('POST', '/api/auth/login');
    expect(request.request.body).toEqual(CREDENTIALS);
    request.flush(loginResponse());

    expect(storage.getAccessToken()).toBe(buildAuthResponse().accessToken);
    expect(storage.getRefreshToken()).toBe('fake-refresh');
    expect(auth.currentUser()).toEqual(buildUser());
    expect(auth.isAuthenticated()).toBe(true);
  });

  it('login_WithInvalidCredentials_StoresNothing', () => {
    const onError = vi.fn();
    auth.login(CREDENTIALS).subscribe({ error: onError });

    failWith(expectRequest('POST', '/api/auth/login'), 401);

    expect(onError).toHaveBeenCalledOnce();
    expect(localStorage.length).toBe(0);
    expect(auth.isAuthenticated()).toBe(false);
  });

  it('login_WhenTwoFactorIsRequired_KeepsChallengeAndDoesNotAuthenticate', () => {
    startChallenge();

    expect(auth.hasPendingChallenge()).toBe(true);
    expect(auth.isAuthenticated()).toBe(false);
    expect(localStorage.length).toBe(0);
  });

  it.each([{ code: '123456' }, { recoveryCode: 'FAKE-CODE' }])(
    'loginTwoFactor_WithPendingChallenge_SendsChallengeAndStoresSession %o',
    (code) => {
      startChallenge();

      auth.loginTwoFactor(code).subscribe();
      const request = expectRequest('POST', '/api/auth/login/two-factor');
      expect(request.request.body).toEqual({ ...code, challengeToken: 'fake-challenge' });
      request.flush(buildAuthResponse());

      expect(auth.hasPendingChallenge()).toBe(false);
      expect(auth.isAuthenticated()).toBe(true);
    },
  );

  it('loginTwoFactor_WithoutChallenge_FailsWithoutCallingTheApi', () => {
    const onError = vi.fn();

    auth.loginTwoFactor({ code: '123456' }).subscribe({ error: onError });

    expect(onError).toHaveBeenCalledOnce();
    expectNoRequest('/api/auth/login/two-factor');
  });

  it('clearChallenge_DiscardsPendingChallenge', () => {
    startChallenge();

    auth.clearChallenge();

    expect(auth.hasPendingChallenge()).toBe(false);
  });

  it('register_PostsTheForm', () => {
    const body = {
      fullName: 'Ana',
      email: 'ana@example.test',
      phoneNumber: null,
      password: VALID_PASSWORD,
      role: 'User',
      language: 'en' as const,
    };
    auth.register(body).subscribe();

    expect(expectRequest('POST', '/api/auth/register').request.body).toEqual(body);
  });

  it('registrationRoles_ReturnsRolesFromTheApi', () => {
    const onRoles = vi.fn();
    auth.registrationRoles().subscribe(onRoles);

    expectRequest('GET', '/api/auth/registration-roles').flush(['User', 'Guest']);

    expect(onRoles).toHaveBeenCalledWith(['User', 'Guest']);
  });

  it('registrationOptions_ReturnsTheOptionsFromTheApi', () => {
    const onOptions = vi.fn();
    auth.registrationOptions().subscribe(onOptions);

    expectRequest('GET', '/api/auth/registration-options').flush({
      roles: ['User'],
      requireEmailConfirmation: true,
    });

    expect(onOptions).toHaveBeenCalledWith({ roles: ['User'], requireEmailConfirmation: true });
  });

  it('confirmEmail_PostsTheLinkData', () => {
    auth.confirmEmail('user-1', 'token+/=').subscribe();

    expect(expectRequest('POST', '/api/auth/confirm-email').request.body).toEqual({
      userId: 'user-1',
      token: 'token+/=',
    });
  });

  it('resendConfirmation_PostsTheEmailAndLanguage', () => {
    auth.resendConfirmation('ana@example.test', 'en').subscribe();

    expect(expectRequest('POST', '/api/auth/resend-confirmation').request.body).toEqual({
      email: 'ana@example.test',
      language: 'en',
    });
  });

  it('changePassword_PostsTheForm', () => {
    const body = {
      currentPassword: VALID_PASSWORD,
      newPassword: OTHER_PASSWORD,
      confirmNewPassword: OTHER_PASSWORD,
    };
    auth.changePassword(body).subscribe();

    expect(expectRequest('POST', '/api/auth/change-password').request.body).toEqual(body);
  });

  it('forgotPassword_SendsEmailAndLanguage', () => {
    auth.forgotPassword('ana@example.test', 'pt').subscribe();

    expect(expectRequest('POST', '/api/auth/forgot-password').request.body).toEqual({
      email: 'ana@example.test',
      language: 'pt',
    });
  });

  it('resetPassword_SendsEmailTokenAndPassword', () => {
    auth.resetPassword('ana@example.test', 'fake-reset', OTHER_PASSWORD).subscribe();

    expect(expectRequest('POST', '/api/auth/reset-password').request.body).toEqual({
      email: 'ana@example.test',
      token: 'fake-reset',
      newPassword: OTHER_PASSWORD,
    });
  });

  it('refreshToken_ReplacesTheStoredTokens', () => {
    signIn();
    auth.refreshToken().subscribe();

    const request = expectRequest('POST', '/api/auth/refresh-token');
    expect(request.request.body).toEqual({ refreshToken: 'fake-refresh' });
    request.flush(
      buildAuthResponse({ accessToken: 'renewed-access', refreshToken: 'renewed-refresh' }),
    );

    expect(storage.getAccessToken()).toBe('renewed-access');
    expect(storage.getRefreshToken()).toBe('renewed-refresh');
  });

  it('refreshToken_CalledTwiceWhileInFlight_SendsOneRequest', () => {
    signIn();
    const results = [vi.fn(), vi.fn()];
    results.forEach((result) => auth.refreshToken().subscribe(result));

    expectRequest('POST', '/api/auth/refresh-token').flush(buildAuthResponse());

    results.forEach((result) => expect(result).toHaveBeenCalledOnce());
  });

  it('refreshToken_AfterThePreviousFinished_SendsANewRequest', () => {
    signIn();
    auth.refreshToken().subscribe();
    expectRequest('POST', '/api/auth/refresh-token').flush(
      buildAuthResponse({ refreshToken: 'second-refresh' }),
    );

    auth.refreshToken().subscribe();

    expect(expectRequest('POST', '/api/auth/refresh-token').request.body).toEqual({
      refreshToken: 'second-refresh',
    });
  });

  it('refreshToken_WithoutStoredToken_FailsWithoutCallingTheApi', () => {
    const onError = vi.fn();

    auth.refreshToken().subscribe({ error: onError });

    expect(onError).toHaveBeenCalledOnce();
    expectNoRequest('/api/auth/refresh-token');
  });

  it('refreshToken_WithLocks_UsesRefreshTokenReadInsideTheLock', () => {
    const session = signIn({ refreshToken: 'stale-refresh' });
    const request = vi.fn((_name: string, callback: () => Promise<unknown>) => {
      expect(_name).toBe('identityhub-token-refresh');
      storage.save(
        buildAuthResponse({
          accessToken: session.accessToken,
          refreshToken: 'fresh-from-storage',
        }),
      );
      return callback();
    });
    vi.stubGlobal('navigator', { locks: { request } });

    const result = vi.fn();
    auth.refreshToken(session.accessToken).subscribe(result);

    const refresh = expectRequest('POST', '/api/auth/refresh-token');
    expect(refresh.request.body).toEqual({ refreshToken: 'fresh-from-storage' });
    refresh.flush(buildAuthResponse({ accessToken: 'lock-access', refreshToken: 'lock-refresh' }));

    expect(request).toHaveBeenCalledOnce();
    expect(result).toHaveBeenCalledOnce();
    expect(storage.getAccessToken()).toBe('lock-access');
  });

  it('refreshToken_WhenAnotherTabAlreadyRenewed_SkipsTheApi', () => {
    const rejected = createFakeJwt({ sub: 'user-1', exp: 1 });
    signIn({ accessToken: rejected, refreshToken: 'shared-refresh' });

    const request = vi.fn((_name: string, callback: () => Promise<unknown>) => callback());
    vi.stubGlobal('navigator', { locks: { request } });

    storage.save(
      buildAuthResponse({
        accessToken: createFakeJwt({ sub: 'user-1', exp: Math.floor(Date.now() / 1000) + 3600 }),
        refreshToken: 'already-rotated',
      }),
    );

    const result = vi.fn();
    auth.refreshToken(rejected).subscribe(result);

    expectNoRequest('/api/auth/refresh-token');
    expect(result).toHaveBeenCalledOnce();
    expect(result.mock.calls[0][0].accessToken).not.toBe(rejected);
    expect(storage.getRefreshToken()).toBe('already-rotated');
  });

  it('refreshToken_WithoutLocks_StillRefreshes', () => {
    signIn();
    vi.stubGlobal('navigator', {});

    auth.refreshToken().subscribe();

    expectRequest('POST', '/api/auth/refresh-token').flush(
      buildAuthResponse({ accessToken: 'no-lock-access' }),
    );
    expect(storage.getAccessToken()).toBe('no-lock-access');
  });

  it('storageEvent_WithNewTokens_UpdatesLocalState', () => {
    signIn();
    const other = buildAuthResponse({
      accessToken: 'tab-access',
      refreshToken: 'tab-refresh',
      user: buildUser({ fullName: 'Other Tab' }),
    });

    localStorage.setItem('identityhub.accessToken', other.accessToken);
    localStorage.setItem('identityhub.refreshToken', other.refreshToken);
    localStorage.setItem('identityhub.user', JSON.stringify(other.user));
    window.dispatchEvent(createStorageEvent('identityhub.accessToken', other.accessToken));

    expect(auth.currentUser()?.fullName).toBe('Other Tab');
    expect(storage.getAccessToken()).toBe('tab-access');
    expect(navigation.navigate).not.toHaveBeenCalled();
  });

  it('storageEvent_WhenTokensAreRemoved_GoesToLogin', () => {
    signIn();
    localStorage.clear();
    window.dispatchEvent(createStorageEvent('identityhub.refreshToken', null));

    expect(auth.isAuthenticated()).toBe(false);
    expect(navigation.navigate).toHaveBeenCalledWith(['/login']);
  });

  it('logout_CallsTheApiThenClearsTheSession', () => {
    signIn();
    auth.logout();

    expectRequest('DELETE', '/api/oidc/session').flush(null);
    const request = expectRequest('POST', '/api/auth/logout');
    expect(request.request.body).toEqual({ refreshToken: 'fake-refresh' });
    request.flush(null);

    expect(localStorage.length).toBe(0);
    expect(auth.isAuthenticated()).toBe(false);
    expect(navigation.navigate).toHaveBeenCalledWith(['/login'], {});
  });

  it('logout_WhenTheApiFails_StillClearsTheSession', () => {
    signIn();
    auth.logout();

    failWith(expectRequest('DELETE', '/api/oidc/session'), 500);
    failWith(expectRequest('POST', '/api/auth/logout'), 500);

    expect(localStorage.length).toBe(0);
    expect(auth.isAuthenticated()).toBe(false);
  });

  it('logout_WithPendingPasswordChange_DoesNotCallTheOidcSession', () => {
    signIn({ mustChangePassword: true });
    auth.logout();

    expectNoRequest('/api/oidc/session');
    expectRequest('POST', '/api/auth/logout').flush(null);
    expect(auth.isAuthenticated()).toBe(false);
  });

  it('hasRole_MatchesAnyOfTheUserRoles', () => {
    signIn({ user: buildUser({ roles: ['User', 'Support'] }) });

    expect(auth.hasRole('Admin', 'Support')).toBe(true);
    expect(auth.hasRole('Admin')).toBe(false);
  });

  it('hasRole_WithoutSession_IsFalse', () => {
    expect(auth.hasRole('User')).toBe(false);
  });

  it('requirePasswordChange_WithSession_RedirectsToChangePassword', () => {
    signIn();

    auth.requirePasswordChange();

    expect(auth.mustChangePassword()).toBe(true);
    expect(navigation.navigate).toHaveBeenCalledWith(['/change-password']);
  });

  it('requirePasswordChange_WithoutSession_DoesNothing', () => {
    auth.requirePasswordChange();

    expect(auth.mustChangePassword()).toBe(false);
    expect(navigation.navigate).not.toHaveBeenCalled();
  });

  it('endSessionAfterPasswordChange_ClearsSessionAndKeepsReturnUrl', () => {
    signIn({ mustChangePassword: true });

    auth.endSessionAfterPasswordChange('/users');

    expect(auth.isAuthenticated()).toBe(false);
    expect(localStorage.length).toBe(0);
    expect(navigation.navigate).toHaveBeenCalledWith(['/login'], {
      queryParams: { passwordChanged: 1, returnUrl: '/users' },
    });
  });

  it('endSessionAfterPasswordChange_WhenVoluntary_AlsoEndsTheOidcSession', () => {
    signIn();

    auth.endSessionAfterPasswordChange(null);

    const request = expectRequest('DELETE', '/api/oidc/session');
    expect(request.request.url).toBe(api('/api/oidc/session'));
    expect(request.request.withCredentials).toBe(true);
  });
});
