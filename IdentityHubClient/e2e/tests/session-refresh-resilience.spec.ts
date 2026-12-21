import type { Page } from '@playwright/test';
import type { Api } from '../support/api';
import { t } from '../support/i18n';
import {
  apiRoute,
  expect,
  fulfillProblem,
  seedSession,
  storedRefreshToken,
  test,
} from '../support/fixtures';

const SESSIONS = apiRoute('/api/sessions');
const REFRESH = apiRoute('/api/auth/refresh-token');

async function signedInOnProfile(page: Page, api: Api, label: string): Promise<void> {
  const user = await api.register(label);
  await seedSession(page, await api.login(user.email, user.password));
  await page.goto('/profile');
  await expect(page.getByLabel(t('profile.fullName'))).toHaveValue(user.fullName);
}

async function openSessionsWithExpiredAccess(page: Page): Promise<void> {
  await page.route(SESSIONS, (route) => fulfillProblem(route, 401), { times: 1 });
  await page.getByRole('link', { name: t('nav.sessions') }).click();
}

async function expectSessionsListed(page: Page): Promise<void> {
  await expect(page).toHaveURL(/\/sessions$/);
  await expect(page.getByRole('heading', { name: t('sessions.title') })).toBeVisible();
  await expect(page.getByText(t('sessions.current'))).toBeVisible();
}

test.describe('session refresh resilience', () => {
  test.beforeEach(({ issues }) => {
    issues.allowHttpStatus(
      401,
      'the first authenticated call is answered with 401 to force a refresh',
    );
  });

  test('a successful refresh repeats the call without the user noticing', async ({ page, api }) => {
    await signedInOnProfile(page, api, 'refresh-ok');
    const before = await storedRefreshToken(page);
    const refresh = page.waitForResponse((response) => REFRESH(new URL(response.url())));

    await openSessionsWithExpiredAccess(page);

    expect((await refresh).status()).toBe(200);
    await expectSessionsListed(page);
    expect(await storedRefreshToken(page)).not.toBe(before);
  });

  test('an aborted refresh keeps the session and the app works again when the network is back', async ({
    page,
    api,
    issues,
  }) => {
    issues.allowAbortedRequest('the refresh request is aborted on purpose');
    await signedInOnProfile(page, api, 'refresh-abort');
    const before = await storedRefreshToken(page);
    await page.route(REFRESH, (route) => route.abort(), { times: 1 });

    await openSessionsWithExpiredAccess(page);

    await expect(page.getByText(t('errors.sessionRefreshUnavailable'))).toBeVisible();
    await expect(page).toHaveURL(/\/sessions$/);
    expect(await storedRefreshToken(page)).toBe(before);

    const refresh = page.waitForResponse((response) => REFRESH(new URL(response.url())));
    await page.route(SESSIONS, (route) => fulfillProblem(route, 401), { times: 1 });
    await page.getByRole('button', { name: t('sessions.states.retry') }).click();
    expect((await refresh).status()).toBe(200);
    await expectSessionsListed(page);
  });

  test('a reused refresh token ends the session and says it was compromised', async ({
    page,
    api,
  }) => {
    await signedInOnProfile(page, api, 'refresh-reused');
    await page.route(REFRESH, (route) => fulfillProblem(route, 401, 'refresh_token_reused'), {
      times: 1,
    });

    await openSessionsWithExpiredAccess(page);

    await expect(page).toHaveURL(/\/login/);
    await expect(page.getByText(t('errors.sessionCompromised'))).toBeVisible();
    expect(await storedRefreshToken(page)).toBeNull();
  });

  for (const status of [429, 503]) {
    test(`a refresh answered with ${status} keeps the session`, async ({ page, api, issues }) => {
      issues.allowHttpStatus(status, `the refresh request is answered with ${status} on purpose`);
      await signedInOnProfile(page, api, `refresh-${status}`);
      const before = await storedRefreshToken(page);
      await page.route(REFRESH, (route) => fulfillProblem(route, status), { times: 1 });

      await openSessionsWithExpiredAccess(page);

      await expect(page.getByText(t('errors.sessionRefreshUnavailable'))).toBeVisible();
      await expect(page).toHaveURL(/\/sessions$/);
      expect(await storedRefreshToken(page)).toBe(before);

      await page.getByRole('button', { name: t('sessions.states.retry') }).click();
      await expectSessionsListed(page);
    });
  }
});
