import { TestBed } from '@angular/core/testing';
import { Route, Router } from '@angular/router';
import { buildAuthResponse } from '../testing/fixtures';
import { provideTestBase, useTestEnvironment } from '../testing/test-base';
import { expectRequest, failWith, flushPermissions } from '../testing/test-utils';
import { routes } from './app.routes';
import { AuthService } from './core/services/auth.service';
import { SESSION_FLAG_KEY } from './core/services/token-storage.service';

function withoutComponents(route: Route): Route {
  const { loadComponent, children, ...rest } = route;
  return route.redirectTo === undefined
    ? { ...rest, children: (children ?? []).map(withoutComponents) }
    : rest;
}

async function settle(): Promise<void> {
  for (let index = 0; index < 3; index++) {
    await new Promise((resolve) => setTimeout(resolve, 0));
  }
}

describe('app routes while the session is restored', () => {
  useTestEnvironment();

  let router: Router;
  let auth: AuthService;

  beforeEach(() => {
    localStorage.setItem(SESSION_FLAG_KEY, '1');
    TestBed.configureTestingModule({ providers: [provideTestBase()] });
    router = TestBed.inject(Router);
    router.resetConfig(routes.map(withoutComponents));
    auth = TestBed.inject(AuthService);
  });

  it.each(['/profile', '/sessions', '/oidc/authorize?client_id=app'])(
    'reload_Of %s_WaitsForTheRestoreAndStaysThere',
    async (url) => {
      const navigation = router.navigateByUrl(url);
      await settle();
      expect(router.url).toBe('/');

      auth.restoreSession();
      expectRequest('POST', '/api/auth/refresh-token').flush(buildAuthResponse());

      expect(await navigation).toBe(true);
      expect(router.url).toBe(url);
    },
  );

  it('reload_OfARestrictedRoute_LoadsPermissionsAfterTheRestore', async () => {
    const navigation = router.navigateByUrl('/users');
    await settle();

    auth.restoreSession();
    expectRequest('POST', '/api/auth/refresh-token').flush(buildAuthResponse());
    await settle();
    flushPermissions(['users.read']);

    expect(await navigation).toBe(true);
    expect(router.url).toBe('/users');
  });

  it('reload_WithAGoneCookie_GoesToLoginKeepingTheReturnUrl', async () => {
    const navigation = router.navigateByUrl('/sessions');
    await settle();

    auth.restoreSession();
    failWith(expectRequest('POST', '/api/auth/refresh-token'), 401, {
      code: 'refresh_token_missing',
    });

    await navigation;
    expect(router.url).toBe(`/login?returnUrl=${encodeURIComponent('/sessions')}`);
  });

  it('oidcBridge_WithAGoneCookie_ReturnsToTheAuthorizeRequestAfterSignIn', async () => {
    const url = '/oidc/authorize?client_id=app&scope=openid';
    const navigation = router.navigateByUrl(url);
    await settle();

    auth.restoreSession();
    failWith(expectRequest('POST', '/api/auth/refresh-token'), 401);

    expect(await navigation).toBe(true);
    expect(router.url).toBe(url);
    expect(auth.isAuthenticated()).toBe(false);
  });

  it('unavailableServer_KeepsTheNavigationPendingUntilTheRetryWorks', async () => {
    let finished = false;
    const navigation = router.navigateByUrl('/profile').then((result) => {
      finished = true;
      return result;
    });

    auth.restoreSession();
    failWith(expectRequest('POST', '/api/auth/refresh-token'), 503);
    await settle();

    expect(auth.sessionState()).toBe('unavailable');
    expect(finished).toBe(false);

    auth.restoreSession();
    expectRequest('POST', '/api/auth/refresh-token').flush(buildAuthResponse());

    expect(await navigation).toBe(true);
    expect(router.url).toBe('/profile');
  });

  it('guestRoute_WaitsAndThenRedirectsARestoredSessionToProfile', async () => {
    const navigation = router.navigateByUrl('/login');
    await settle();

    auth.restoreSession();
    expectRequest('POST', '/api/auth/refresh-token').flush(buildAuthResponse());

    await navigation;
    expect(router.url).toBe('/profile');
  });

  it('pendingPasswordChange_AfterTheRestore_GoesToChangePassword', async () => {
    const navigation = router.navigateByUrl('/oidc/authorize?client_id=app');
    await settle();

    auth.restoreSession();
    expectRequest('POST', '/api/auth/refresh-token').flush(
      buildAuthResponse({ mustChangePassword: true }),
    );

    await navigation;
    expect(router.url).toBe(
      `/change-password?returnUrl=${encodeURIComponent('/oidc/authorize?client_id=app')}`,
    );
  });
});
