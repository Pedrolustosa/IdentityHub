import type { Page } from '@playwright/test';
import type { Api } from '../support/api';
import { t } from '../support/i18n';
import {
  apiRoute,
  expect,
  fulfillProblem,
  refreshCookieFingerprint,
  sessionFlag,
  signInPage,
  test,
} from '../support/fixtures';

const REFRESH = apiRoute('/api/auth/refresh-token');

async function signedInOnProfile(page: Page, api: Api, label: string) {
  const user = await api.register(label);
  await signInPage(page, user.email, user.password);
  await page.goto('/profile');
  await expect(page.getByLabel(t('profile.fullName'))).toHaveValue(user.fullName);
  return user;
}

test.describe('session restore on load', () => {
  test('a reload keeps the user signed in on the same page', async ({ page, api }) => {
    const user = await signedInOnProfile(page, api, 'restore-reload');
    const refresh = page.waitForResponse((response) => REFRESH(new URL(response.url())));

    await page.reload();

    expect((await refresh).status()).toBe(200);
    await expect(page).toHaveURL(/\/profile$/);
    await expect(page.getByLabel(t('profile.fullName'))).toHaveValue(user.fullName);
  });

  test('a second tab opens signed in through the shared cookie', async ({ page, api }) => {
    const user = await signedInOnProfile(page, api, 'restore-tab');
    const second = await page.context().newPage();

    await second.goto('/profile');

    await expect(second).toHaveURL(/\/profile$/);
    await expect(second.getByLabel(t('profile.fullName'))).toHaveValue(user.fullName);
  });

  test('a deleted cookie sends the user to the sign-in page without an error message', async ({
    page,
    api,
    issues,
  }) => {
    issues.allowHttpStatus(401, 'the restore without a cookie is answered with 401 on purpose');
    await signedInOnProfile(page, api, 'restore-no-cookie');
    await page.context().clearCookies();
    const refresh = page.waitForResponse((response) => REFRESH(new URL(response.url())));

    await page.reload();

    expect((await refresh).status()).toBe(401);
    await expect(page).toHaveURL(/\/login\?returnUrl=%2Fprofile$/);
    await expect(page.getByRole('heading', { name: t('auth.login.title') })).toBeVisible();
    await expect(page.getByRole('alert')).toHaveCount(0);
    expect(await sessionFlag(page)).toBeNull();
  });

  test('a failing server shows the unavailable screen and the retry restores the session', async ({
    page,
    api,
    issues,
  }) => {
    issues.allowHttpStatus(503, 'the restore is answered with 503 on purpose');
    const user = await signedInOnProfile(page, api, 'restore-5xx');
    const before = await refreshCookieFingerprint(page.context());
    await page.route(REFRESH, (route) => fulfillProblem(route, 503), { times: 1 });

    await page.reload();

    const screen = page.getByTestId('session-unavailable');
    await expect(screen).toBeVisible();
    await expect(screen.getByText(t('auth.sessionUnavailable.title'))).toBeVisible();
    expect(await refreshCookieFingerprint(page.context())).toBe(before);
    expect(await sessionFlag(page)).toBe('1');

    await screen.getByRole('button', { name: t('auth.sessionUnavailable.retry') }).click();

    await expect(page.getByTestId('session-unavailable')).toHaveCount(0);
    await expect(page).toHaveURL(/\/profile$/);
    await expect(page.getByLabel(t('profile.fullName'))).toHaveValue(user.fullName);
  });
});
