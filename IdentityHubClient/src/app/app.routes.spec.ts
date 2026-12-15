import { TestBed } from '@angular/core/testing';
import { NavigationStart, Route, Router } from '@angular/router';
import { provideTestBase, useTestEnvironment } from '../testing/test-base';
import { signIn, signInWith } from '../testing/test-utils';
import { routes } from './app.routes';

const RESTRICTED = [
  ['/dashboard', 'dashboard.read'],
  ['/users', 'users.read'],
  ['/roles', 'roles.read'],
  ['/access-requests/review', 'access.review'],
  ['/oidc/clients', 'oidc.clients.read'],
  ['/access-simulator', 'access.simulate'],
  ['/audit', 'audit.read'],
  ['/assistant', 'assistant.use'],
] as const;

const MAX_REDIRECTS = 5;

function withoutComponents(route: Route): Route {
  const { loadComponent: _loadComponent, children, ...rest } = route;
  return route.redirectTo === undefined
    ? { ...rest, children: (children ?? []).map(withoutComponents) }
    : rest;
}

describe('app routes', () => {
  useTestEnvironment();

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideTestBase()] });
    TestBed.inject(Router).resetConfig(routes.map(withoutComponents));
  });

  async function open(url: string): Promise<string> {
    const router = TestBed.inject(Router);
    let navigations = 0;

    router.events.subscribe((event) => {
      if (event instanceof NavigationStart && ++navigations > MAX_REDIRECTS) {
        router.resetConfig([{ path: '**', children: [] }]);
      }
    });

    await router.navigateByUrl(url);
    return navigations > MAX_REDIRECTS ? 'redirect loop' : router.url;
  }

  it.each([
    '/profile',
    '/sessions',
    '/api-keys',
    '/change-password',
    ...RESTRICTED.map(([url]) => url),
  ])('anonymous_Opening %s_GoesToLogin', async (url) => {
    expect(await open(url)).toBe(`/login?returnUrl=${encodeURIComponent(url)}`);
  });

  it.each(RESTRICTED)('restrictedRoute %s_WithPermission %s_Opens', async (url, permission) => {
    signInWith([permission]);

    expect(await open(url)).toBe(url);
  });

  it.each(RESTRICTED)('restrictedRoute %s_WithoutPermission %s_GoesToProfile', async (url) => {
    signInWith([]);

    expect(await open(url)).toBe('/profile');
  });

  it.each(['/profile', '/sessions', '/users', '/oidc/authorize'])(
    'pendingPasswordChange_Opening %s_GoesToChangePassword',
    async (url) => {
      signIn({ mustChangePassword: true });

      expect(await open(url)).toBe(`/change-password?returnUrl=${encodeURIComponent(url)}`);
    },
  );

  it.each(['/login', '/register', '/forgot-password', '/reset-password'])(
    'authenticated_Opening %s_GoesToProfile',
    async (url) => {
      signIn();

      expect(await open(url)).toBe('/profile');
    },
  );

  it('unknownUrl_WithoutSession_GoesToLogin', async () => {
    expect(await open('/does-not-exist')).toBe('/login');
  });
});
