import { t } from '../support/i18n';
import {
  apiRoute,
  expect,
  refreshCookieFingerprint,
  sessionFlag,
  signInPage,
  test,
} from '../support/fixtures';

const LOGOUT = apiRoute('/api/auth/logout');

test.describe('sign-out across tabs', () => {
  test('signing out in one tab signs out the other and removes the cookie', async ({
    page,
    api,
    issues,
  }) => {
    issues.allowHttpStatus(401, 'the second tab may still try the ended session');
    const user = await api.register('logout-tabs');
    await signInPage(page, user.email, user.password);
    const second = await page.context().newPage();
    for (const tab of [page, second]) {
      await tab.goto('/profile');
      await expect(tab.getByLabel(t('profile.fullName'))).toHaveValue(user.fullName);
    }
    const logout = page.waitForResponse((response) => LOGOUT(new URL(response.url())));

    await page.getByRole('button', { name: t('nav.logout') }).click();

    expect((await logout).status()).toBe(204);
    for (const tab of [page, second]) {
      await expect(tab).toHaveURL(/\/login/);
    }
    expect(await refreshCookieFingerprint(page.context())).toBeNull();
    expect(await sessionFlag(second)).toBeNull();

    await second.goto('/profile');
    await expect(second).toHaveURL(/\/login/);
  });

  test('signing out works while the server is unreachable', async ({ page, api, issues }) => {
    issues.allowAbortedRequest('the sign-out request is aborted on purpose');
    const user = await api.register('logout-offline');
    await signInPage(page, user.email, user.password);
    await page.goto('/profile');
    await expect(page.getByLabel(t('profile.fullName'))).toHaveValue(user.fullName);
    await page.route(LOGOUT, (route) => route.abort());

    await page.getByRole('button', { name: t('nav.logout') }).click();

    await expect(page).toHaveURL(/\/login/);
    expect(await sessionFlag(page)).toBeNull();
    await page.goto('/profile');
    await expect(page).toHaveURL(/\/login/);
  });
});
