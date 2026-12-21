import { createHash } from 'node:crypto';
import { type BrowserContext, type Page, type Route, test as base, expect } from '@playwright/test';
import { Api, type AuthTokens } from './api';
import { t } from './i18n';
import { runInfo } from './run';

export const LANGUAGE_KEY = 'identityhub.lang';
export const SESSION_FLAG_KEY = 'identityhub.session';
export const REFRESH_COOKIE = 'IdentityHub.Refresh';
export const CLIENT_HEADER = { 'X-IdentityHub-Client': 'web' } as const;

interface Allowance {
  readonly pattern: RegExp;
  readonly reason: string;
}

export class BrowserIssues {
  private readonly found: string[] = [];
  private readonly allowances: Allowance[] = [];
  private readonly watched = new WeakSet<BrowserContext>();

  allow(pattern: RegExp, reason: string): void {
    this.allowances.push({ pattern, reason });
  }

  allowHttpStatus(status: number, reason: string): void {
    this.allow(
      new RegExp(
        `^console: Failed to load resource: the server responded with a status of ${status}\\b`,
      ),
      reason,
    );
  }

  allowAbortedRequest(reason: string): void {
    this.allow(/^console: Failed to load resource: net::ERR_FAILED$/, reason);
  }

  async watch(context: BrowserContext): Promise<void> {
    if (this.watched.has(context)) {
      return;
    }
    this.watched.add(context);
    await context.exposeBinding('__e2eCspViolation', (_source, detail: string) =>
      this.found.push(`csp: ${detail}`),
    );
    await context.addInitScript(() => {
      document.addEventListener('securitypolicyviolation', (event) => {
        const report = (window as unknown as { __e2eCspViolation: (detail: string) => void })
          .__e2eCspViolation;
        void report(`${event.effectiveDirective} blocked ${event.blockedURI || 'inline'}`);
      });
    });
    await context.addInitScript((key) => {
      if (location.protocol.startsWith('http') && !localStorage.getItem(key)) {
        localStorage.setItem(key, 'pt');
      }
    }, LANGUAGE_KEY);
    context.on('console', (message) => {
      if (message.type() === 'error') {
        this.found.push(`console: ${message.text()}`);
      }
    });
    context.on('weberror', (error) =>
      this.found.push(`page error: ${error.error().name}: ${error.error().message}`),
    );
  }

  unexpected(): string[] {
    return this.found.filter(
      (issue) =>
        issue.startsWith('csp:') || !this.allowances.some(({ pattern }) => pattern.test(issue)),
    );
  }
}

interface Fixtures {
  issues: BrowserIssues;
  api: Api;
  openContext: () => Promise<BrowserContext>;
}

export const test = base.extend<Fixtures>({
  issues: [
    async ({ context }, use) => {
      const issues = new BrowserIssues();
      await issues.watch(context);
      await use(issues);
      expect(issues.unexpected(), 'CSP violations, console errors and page errors').toEqual([]);
    },
    { auto: true },
  ],
  api: async ({}, use) => {
    const api = await Api.create();
    await use(api);
    await api.dispose();
  },
  openContext: async ({ browser, issues }, use) => {
    const contexts: BrowserContext[] = [];
    await use(async () => {
      const context = await browser.newContext({
        baseURL: runInfo().clientUrl,
        locale: 'pt-BR',
        timezoneId: 'America/Sao_Paulo',
        serviceWorkers: 'block',
      });
      await issues.watch(context);
      contexts.push(context);
      return context;
    });
    await Promise.all(contexts.map((context) => context.close()));
  },
});

export { expect };

export async function loginViaUi(page: Page, email: string, password: string): Promise<void> {
  await page.goto('/login');
  await page.getByLabel(t('auth.login.email')).fill(email);
  await page.getByLabel(t('auth.login.password'), { exact: true }).fill(password);
  await page.getByRole('button', { name: t('auth.login.submit') }).click();
}

export async function signInPage(page: Page, email: string, password: string): Promise<AuthTokens> {
  const response = await page.context().request.post(apiPath('/api/auth/login'), {
    data: { email, password },
    headers: { ...CLIENT_HEADER, Origin: runInfo().clientUrl },
  });
  expect(response.status(), 'sign-in should answer 200').toBe(200);
  const body = (await response.json()) as { auth?: AuthTokens };
  expect(body.auth, 'sign-in should return a session').toBeTruthy();
  await page.goto('/config.json');
  await page.evaluate((key) => localStorage.setItem(key, '1'), SESSION_FLAG_KEY);
  return body.auth!;
}

export function signInAsAdmin(page: Page): Promise<AuthTokens> {
  const { admin } = runInfo();
  return signInPage(page, admin.email, admin.password);
}

export async function refreshCookie(context: BrowserContext) {
  const cookies = await context.cookies(apiPath('/api/auth/refresh-token'));
  return cookies.find((cookie) => cookie.name === REFRESH_COOKIE) ?? null;
}

export async function refreshCookieFingerprint(context: BrowserContext): Promise<string | null> {
  const cookie = await refreshCookie(context);
  return cookie && cookie.value
    ? createHash('sha256').update(cookie.value).digest('hex').slice(0, 12)
    : null;
}

export function sessionFlag(page: Page): Promise<string | null> {
  return page.evaluate((key) => localStorage.getItem(key), SESSION_FLAG_KEY);
}

export function apiPath(path: string): string {
  return `${runInfo().apiUrl}${path}`;
}

export function apiRoute(path: string): (url: URL) => boolean {
  const origin = new URL(runInfo().apiUrl).origin;
  return (url) => url.origin === origin && url.pathname === path;
}

export function fulfillProblem(route: Route, status: number, code?: string): Promise<void> {
  return route.fulfill({
    status,
    contentType: 'application/problem+json',
    headers: {
      'Access-Control-Allow-Origin': runInfo().clientUrl,
      'Access-Control-Allow-Credentials': 'true',
      'Access-Control-Expose-Headers': 'X-Correlation-Id, Retry-After',
    },
    body: JSON.stringify({ status, title: 'E2E simulated response', ...(code ? { code } : {}) }),
  });
}
