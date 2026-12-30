import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { LoginResponse } from '../models/auth.models';
import { createFakeJwt } from '../../../testing/fake-jwt';
import { FakeBroadcastChannel } from '../../../testing/fake-broadcast-channel';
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
import { AuthService, REFRESH_LOCK, SESSION_CHANNEL } from './auth.service';
import { SESSION_FLAG_KEY, TokenStorageService } from './token-storage.service';

const CREDENTIALS = { email: 'ana@example.test', password: VALID_PASSWORD };

function loginResponse(overrides: Partial<LoginResponse> = {}): LoginResponse {
  return {
    requiresTwoFactor: false,
    challengeToken: null,
    auth: buildAuthResponse(),
    mustChangePassword: false,
    ...overrides,
  };
}

function futureJwt(): string {
  return createFakeJwt({ sub: 'user-1', exp: Math.floor(Date.now() / 1000) + 3600 });
}

describe('AuthService', () => {
  useTestEnvironment();

  let auth: AuthService;
  let storage: TokenStorageService;
  let navigation: ReturnType<typeof spyOnNavigation>;

  function create(): void {
    TestBed.configureTestingModule({ providers: [provideTestBase()] });
    auth = TestBed.inject(AuthService);
    storage = TestBed.inject(TokenStorageService);
    navigation = spyOnNavigation();
  }

  function startChallenge(): void {
    auth.login(CREDENTIALS).subscribe();
    expectRequest('POST', '/api/auth/login').flush(
      loginResponse({ requiresTwoFactor: true, challengeToken: 'fake-challenge', auth: null }),
    );
  }

  describe('with a fresh tab', () => {
    beforeEach(() => create());

    it('login_WithValidCredentials_KeepsTheTokenInMemoryAndMarksTheSession', () => {
      auth.login(CREDENTIALS).subscribe();

      const request = expectRequest('POST', '/api/auth/login');
      expect(request.request.body).toEqual(CREDENTIALS);
      request.flush(loginResponse());

      expect(storage.getAccessToken()).toBe(buildAuthResponse().accessToken);
      expect(auth.currentUser()).toEqual(buildUser());
      expect(auth.isAuthenticated()).toBe(true);
      expect(auth.sessionState()).toBe('authenticated');
      expect(localStorage.length).toBe(1);
      expect(localStorage.getItem(SESSION_FLAG_KEY)).toBe('1');
    });

    it('login_WithInvalidCredentials_StoresNothing', () => {
      const onError = vi.fn();
      auth.login(CREDENTIALS).subscribe({ error: onError });

      failWith(expectRequest('POST', '/api/auth/login'), 401);

      expect(onError).toHaveBeenCalledOnce();
      expect(localStorage.length).toBe(0);
      expect(auth.isAuthenticated()).toBe(false);
      expect(auth.sessionState()).toBe('anonymous');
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

    it('refreshToken_PostsNoBodyAndReplacesTheTokenInMemory', () => {
      signIn();
      auth.refreshToken().subscribe();

      const request = expectRequest('POST', '/api/auth/refresh-token');
      expect(request.request.body).toBeNull();
      request.flush(buildAuthResponse({ accessToken: 'renewed-access' }));

      expect(storage.getAccessToken()).toBe('renewed-access');
      expect(auth.sessionState()).toBe('authenticated');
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
      expectRequest('POST', '/api/auth/refresh-token').flush(buildAuthResponse());

      auth.refreshToken().subscribe();

      expectRequest('POST', '/api/auth/refresh-token').flush(buildAuthResponse());
    });

    it('refreshToken_Success_TellsTheOtherTabs', () => {
      signIn();
      auth.refreshToken().subscribe();

      const renewed = buildAuthResponse({ accessToken: 'shared-access' });
      expectRequest('POST', '/api/auth/refresh-token').flush(renewed);

      expect(FakeBroadcastChannel.postedOn(SESSION_CHANNEL)).toEqual([
        { type: 'token-refreshed', response: renewed },
      ]);
    });

    it('refreshToken_WithLocks_RunsTheRequestInsideTheNamedLock', () => {
      const session = signIn();
      const request = vi.fn((_name: string, callback: () => Promise<unknown>) => callback());
      vi.stubGlobal('navigator', { locks: { request } });

      const result = vi.fn();
      auth.refreshToken(session.accessToken).subscribe(result);

      expectRequest('POST', '/api/auth/refresh-token').flush(
        buildAuthResponse({ accessToken: 'lock-access' }),
      );

      expect(request).toHaveBeenCalledWith(REFRESH_LOCK, expect.any(Function));
      expect(result).toHaveBeenCalledOnce();
      expect(storage.getAccessToken()).toBe('lock-access');
    });

    it('refreshToken_WhenAnotherTabRenewedWhileWaitingForTheLock_SkipsTheApi', () => {
      const rejected = createFakeJwt({ sub: 'user-1', exp: 1 });
      signIn({ accessToken: rejected });
      const fresh = futureJwt();
      const request = vi.fn((_name: string, callback: () => Promise<unknown>) => {
        FakeBroadcastChannel.fromAnotherTab(SESSION_CHANNEL, {
          type: 'token-refreshed',
          response: buildAuthResponse({ accessToken: fresh }),
        });
        return callback();
      });
      vi.stubGlobal('navigator', { locks: { request } });

      const result = vi.fn();
      auth.refreshToken(rejected).subscribe(result);

      expectNoRequest('/api/auth/refresh-token');
      expect(result).toHaveBeenCalledOnce();
      expect(result.mock.calls[0][0].accessToken).toBe(fresh);
    });

    it('refreshToken_WithoutLocks_StillRefreshesSerially', () => {
      signIn();
      vi.stubGlobal('navigator', {});

      auth.refreshToken().subscribe();
      auth.refreshToken().subscribe();

      expectRequest('POST', '/api/auth/refresh-token').flush(
        buildAuthResponse({ accessToken: 'no-lock-access' }),
      );
      expect(storage.getAccessToken()).toBe('no-lock-access');
    });

    it('refreshToken_WithoutBroadcastChannel_StillRefreshes', () => {
      TestBed.resetTestingModule();
      vi.stubGlobal('BroadcastChannel', undefined);
      create();
      signIn();

      auth.refreshToken().subscribe();

      expectRequest('POST', '/api/auth/refresh-token').flush(
        buildAuthResponse({ accessToken: 'alone' }),
      );
      expect(storage.getAccessToken()).toBe('alone');
    });

    it('tokenRefreshedMessage_FromAnotherTab_ReplacesTheTokenInMemory', () => {
      signIn();
      const other = buildAuthResponse({
        accessToken: 'tab-access',
        user: buildUser({ fullName: 'Other Tab' }),
      });

      FakeBroadcastChannel.fromAnotherTab(SESSION_CHANNEL, {
        type: 'token-refreshed',
        response: other,
      });

      expect(auth.currentUser()?.fullName).toBe('Other Tab');
      expect(storage.getAccessToken()).toBe('tab-access');
      expect(navigation.navigate).not.toHaveBeenCalled();
    });

    it.each([
      null,
      { type: 'token-refreshed' },
      { type: 'token-refreshed', response: { user: {} } },
    ])('malformedMessage_%o_IsIgnored', (message) => {
      signIn();

      FakeBroadcastChannel.fromAnotherTab(SESSION_CHANNEL, message);

      expect(storage.getAccessToken()).toBe(buildAuthResponse().accessToken);
    });

    it('tokenRefreshedMessage_AfterThisTabSignedOut_IsIgnored', () => {
      FakeBroadcastChannel.fromAnotherTab(SESSION_CHANNEL, {
        type: 'token-refreshed',
        response: buildAuthResponse(),
      });

      expect(auth.isAuthenticated()).toBe(false);
    });

    it('logoutMessage_FromAnotherTab_EndsThisSessionAndGoesToLogin', () => {
      signIn();

      FakeBroadcastChannel.fromAnotherTab(SESSION_CHANNEL, { type: 'logout' });

      expect(auth.isAuthenticated()).toBe(false);
      expect(storage.getAccessToken()).toBeNull();
      expect(localStorage.getItem(SESSION_FLAG_KEY)).toBeNull();
      expect(navigation.navigate).toHaveBeenCalledWith(['/login']);
    });

    it('logoutMessage_WithoutSession_DoesNothing', () => {
      FakeBroadcastChannel.fromAnotherTab(SESSION_CHANNEL, { type: 'logout' });

      expect(navigation.navigate).not.toHaveBeenCalled();
    });

    it('logout_CallsTheApiClearsTheSessionAndTellsTheOtherTabs', () => {
      signIn();
      auth.logout();

      expectRequest('DELETE', '/api/oidc/session').flush(null);
      const request = expectRequest('POST', '/api/auth/logout');
      expect(request.request.body).toBeNull();
      request.flush(null);

      expect(localStorage.length).toBe(0);
      expect(storage.getAccessToken()).toBeNull();
      expect(auth.isAuthenticated()).toBe(false);
      expect(navigation.navigate).toHaveBeenCalledWith(['/login'], {});
      expect(FakeBroadcastChannel.postedOn(SESSION_CHANNEL)).toEqual([{ type: 'logout' }]);
    });

    it('logout_WhenTheServerIsUnreachable_StillClearsTheSession', () => {
      signIn();
      auth.logout('/users');

      failWith(expectRequest('DELETE', '/api/oidc/session'), 500);
      expectRequest('POST', '/api/auth/logout').error(new ProgressEvent('error'));

      expect(localStorage.length).toBe(0);
      expect(auth.isAuthenticated()).toBe(false);
      expect(navigation.navigate).toHaveBeenCalledWith(['/login'], {
        queryParams: { returnUrl: '/users' },
      });
    });

    it('logout_WithPendingPasswordChange_DoesNotCallTheOidcSession', () => {
      signIn({ mustChangePassword: true });
      auth.logout();

      expectNoRequest('/api/oidc/session');
      expectRequest('POST', '/api/auth/logout').flush(null);
      expect(auth.isAuthenticated()).toBe(false);
    });

    it('clearSession_WithNotice_AddsItToTheLoginUrl', () => {
      signIn();

      auth.clearSession(undefined, 'sessionCompromised');

      expect(navigation.navigate).toHaveBeenCalledWith(['/login'], {
        queryParams: { sessionCompromised: '1' },
      });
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

    it('endSessionAfterPasswordChange_ClearsSessionKeepsReturnUrlAndTellsTheOtherTabs', () => {
      signIn({ mustChangePassword: true });

      auth.endSessionAfterPasswordChange('/users');

      expect(auth.isAuthenticated()).toBe(false);
      expect(localStorage.length).toBe(0);
      expect(navigation.navigate).toHaveBeenCalledWith(['/login'], {
        queryParams: { passwordChanged: 1, returnUrl: '/users' },
      });
      expect(FakeBroadcastChannel.postedOn(SESSION_CHANNEL)).toEqual([{ type: 'logout' }]);
    });

    it('endSessionAfterPasswordChange_WhenVoluntary_AlsoEndsTheOidcSession', () => {
      signIn();

      auth.endSessionAfterPasswordChange(null);

      const request = expectRequest('DELETE', '/api/oidc/session');
      expect(request.request.url).toBe(api('/api/oidc/session'));
      expect(request.request.withCredentials).toBe(true);
    });
  });

  describe('restoring on load', () => {
    beforeEach(() => {
      localStorage.setItem(SESSION_FLAG_KEY, '1');
      create();
    });

    it('startsUnknownUntilTheRestoreAnswers', () => {
      expect(auth.sessionState()).toBe('unknown');
      expect(auth.isSessionSettled()).toBe(false);
    });

    it('restore_WithAValidCookie_Authenticates', () => {
      const settled = vi.fn();
      auth.whenSessionSettled().subscribe(settled);

      auth.restoreSession();
      const request = expectRequest('POST', '/api/auth/refresh-token');
      expect(request.request.body).toBeNull();
      request.flush(buildAuthResponse());

      expect(auth.sessionState()).toBe('authenticated');
      expect(auth.currentUser()).toEqual(buildUser());
      expect(settled).toHaveBeenCalledOnce();
    });

    it.each([400, 401, 403])('restore_Rejected%s_IsSilentlyAnonymousAndDropsTheFlag', (status) => {
      auth.restoreSession();

      failWith(expectRequest('POST', '/api/auth/refresh-token'), status, {
        code: 'refresh_token_missing',
      });

      expect(auth.sessionState()).toBe('anonymous');
      expect(localStorage.getItem(SESSION_FLAG_KEY)).toBeNull();
      expect(navigation.navigate).not.toHaveBeenCalled();
    });

    it.each([0, 429, 500, 503])('restore_Failing%s_IsUnavailableAndKeepsTheFlag', (status) => {
      auth.restoreSession();
      const request = expectRequest('POST', '/api/auth/refresh-token');

      if (status === 0) {
        request.error(new ProgressEvent('error'));
      } else {
        failWith(request, status);
      }

      expect(auth.sessionState()).toBe('unavailable');
      expect(auth.isSessionSettled()).toBe(false);
      expect(localStorage.getItem(SESSION_FLAG_KEY)).toBe('1');
    });

    it('restore_RetryAfterUnavailable_CanSucceed', () => {
      auth.restoreSession();
      failWith(expectRequest('POST', '/api/auth/refresh-token'), 503);

      auth.restoreSession();
      expect(auth.sessionState()).toBe('unknown');
      expectRequest('POST', '/api/auth/refresh-token').flush(buildAuthResponse());

      expect(auth.sessionState()).toBe('authenticated');
    });

    it('restore_ReportsAnHttpErrorToTheCaller', () => {
      const error = vi.fn();
      auth.refreshToken().subscribe({ error });

      failWith(expectRequest('POST', '/api/auth/refresh-token'), 401);

      expect(error.mock.calls[0][0]).toBeInstanceOf(HttpErrorResponse);
    });
  });

  describe('without the session flag', () => {
    beforeEach(() => create());

    it('restore_DoesNotCallTheApi', () => {
      auth.restoreSession();

      expectNoRequest('/api/auth/refresh-token');
      expect(auth.sessionState()).toBe('anonymous');
      expect(auth.isSessionSettled()).toBe(true);
    });

    it('whenSessionSettled_EmitsAtOnce', () => {
      const settled = vi.fn();

      auth.whenSessionSettled().subscribe(settled);

      expect(settled).toHaveBeenCalledOnce();
    });
  });

  it('logout_CancelsARefreshInProgress', () => {
    create();
    signIn();
    let completed = false;
    auth.refreshToken(storage.getAccessToken()).subscribe({ complete: () => (completed = true) });
    const refresh = expectRequest('POST', '/api/auth/refresh-token');

    auth.logout();
    expectRequest('DELETE', '/api/oidc/session').flush(null);
    expectRequest('POST', '/api/auth/logout').flush(null);

    expect(refresh.cancelled).toBe(true);
    expect(completed).toBe(true);
    expect(auth.isAuthenticated()).toBe(false);
    expect(storage.hasSessionFlag()).toBe(false);
  });

  it('refreshAfterLogoutAndSignIn_StartsANewRequest', () => {
    create();
    signIn();
    auth.refreshToken(storage.getAccessToken()).subscribe();
    expectRequest('POST', '/api/auth/refresh-token');
    auth.logout();
    expectRequest('DELETE', '/api/oidc/session').flush(null);
    expectRequest('POST', '/api/auth/logout').flush(null);
    signIn();

    auth.refreshToken(storage.getAccessToken()).subscribe();
    expectRequest('POST', '/api/auth/refresh-token').flush(buildAuthResponse());

    expect(auth.isAuthenticated()).toBe(true);
  });
});
