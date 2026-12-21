import { type APIRequestContext, request } from '@playwright/test';
import {
  CLIENT_HEADER,
  REFRESH_COOKIE,
  apiPath,
  expect,
  refreshCookie,
  refreshCookieFingerprint,
  signInPage,
  test,
} from '../support/fixtures';
import { runInfo } from '../support/run';

const ATTACKER_ORIGIN = 'http://attacker.test';

const REJECTED: ReadonlyArray<{ name: string; headers: Record<string, string> }> = [
  { name: 'without the client header', headers: {} },
  { name: 'with a wrong client header', headers: { 'X-IdentityHub-Client': 'other' } },
  { name: 'from an unknown origin', headers: { ...CLIENT_HEADER, Origin: ATTACKER_ORIGIN } },
  { name: 'marked cross-site', headers: { ...CLIENT_HEADER, 'Sec-Fetch-Site': 'cross-site' } },
];

async function fromOutside(run: (http: APIRequestContext) => Promise<void>): Promise<void> {
  const http = await request.newContext();
  try {
    await run(http);
  } finally {
    await http.dispose();
  }
}

test.describe('cross-site protection of the refresh cookie', () => {
  for (const endpoint of ['refresh-token', 'logout']) {
    for (const { name, headers } of REJECTED) {
      test(`${endpoint} ${name} is refused with csrf_rejected and the session survives`, async ({
        page,
        api,
      }) => {
        const user = await api.register(`csrf-${endpoint}`);
        await signInPage(page, user.email, user.password);
        const cookie = await refreshCookie(page.context());
        const before = await refreshCookieFingerprint(page.context());

        await fromOutside(async (http) => {
          const response = await http.post(apiPath(`/api/auth/${endpoint}`), {
            headers: { ...headers, Cookie: `${REFRESH_COOKIE}=${cookie!.value}` },
          });
          expect(response.status()).toBe(403);
          expect(((await response.json()) as { code?: string }).code).toBe('csrf_rejected');
          expect(response.headers()['set-cookie']).toBeUndefined();
        });

        const allowed = await page.context().request.post(apiPath('/api/auth/refresh-token'), {
          headers: { ...CLIENT_HEADER, Origin: runInfo().clientUrl },
        });
        expect(allowed.status()).toBe(200);
        expect(await refreshCookieFingerprint(page.context())).not.toBe(before);
      });
    }
  }

  test('a page on another site cannot use the cookie', async ({ page, api, issues }) => {
    issues.allowAbortedRequest('the cross-site preflight is refused by CORS on purpose');
    issues.allow(
      /Access-Control-Allow-Origin|CORS policy/,
      'the browser blocks the cross-site call',
    );
    const user = await api.register('csrf-browser');
    await signInPage(page, user.email, user.password);
    const before = await refreshCookieFingerprint(page.context());
    await page.route(`${ATTACKER_ORIGIN}/**`, (route) =>
      route.fulfill({
        status: 200,
        contentType: 'text/html',
        body: '<!doctype html><title>x</title>',
      }),
    );
    await page.goto(`${ATTACKER_ORIGIN}/`);

    const outcome = await page.evaluate(async (url) => {
      try {
        const response = await fetch(url, {
          method: 'POST',
          credentials: 'include',
          headers: { 'X-IdentityHub-Client': 'web' },
        });
        return `status ${response.status}`;
      } catch {
        return 'blocked';
      }
    }, apiPath('/api/auth/refresh-token'));

    expect(outcome).toBe('blocked');
    expect(await refreshCookieFingerprint(page.context())).toBe(before);
  });
});
