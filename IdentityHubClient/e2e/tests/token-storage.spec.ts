import type { Page } from '@playwright/test';
import { t } from '../support/i18n';
import {
  REFRESH_COOKIE,
  SESSION_FLAG_KEY,
  apiRoute,
  expect,
  loginViaUi,
  refreshCookie,
  test,
} from '../support/fixtures';
import { runInfo } from '../support/run';

const LOGIN = apiRoute('/api/auth/login');
const JWT = /eyJ[A-Za-z0-9_-]+\./;

async function readableStores(page: Page) {
  return page.evaluate(async () => {
    const dump = (storage: Storage) =>
      Object.fromEntries(
        Array.from({ length: storage.length }, (_, index) => storage.key(index)!).map((key) => [
          key,
          storage.getItem(key) ?? '',
        ]),
      );
    return {
      local: dump(localStorage),
      session: dump(sessionStorage),
      cookie: document.cookie,
      windowName: window.name,
      url: location.href,
      databases: (await indexedDB.databases()).map((database) => database.name ?? ''),
    };
  });
}

test('the tokens never reach storage the page can read and the refresh cookie is HttpOnly', async ({
  page,
}) => {
  const { admin } = runInfo();
  const login = page.waitForResponse((response) => LOGIN(new URL(response.url())));
  await loginViaUi(page, admin.email, admin.password);
  const response = await login;
  await expect(page).toHaveURL(/\/dashboard$/);

  const body = (await response.json()) as { auth?: Record<string, unknown> };
  expect(Object.keys(body.auth ?? {})).not.toContain('refreshToken');
  expect(response.headers()['cache-control']).toContain('no-store');

  await page.reload();
  await page.getByRole('link', { name: t('nav.profile') }).click();
  await expect(page).toHaveURL(/\/profile$/);

  const stores = await readableStores(page);
  expect(Object.keys(stores.local).sort()).toEqual([SESSION_FLAG_KEY, 'identityhub.lang'].sort());
  expect(stores.local[SESSION_FLAG_KEY]).toBe('1');
  const leaks = [
    ...Object.values(stores.local),
    ...Object.values(stores.session),
    stores.cookie,
    stores.windowName,
    stores.url,
  ].filter((value) => JWT.test(value));
  expect(leaks.length, 'readable places holding a JWT').toBe(0);
  expect(stores.cookie.includes(REFRESH_COOKIE), 'refresh cookie visible to the page').toBe(false);
  expect(stores.databases).toEqual([]);

  const cookie = await refreshCookie(page.context());
  expect(cookie, 'refresh cookie set for the API').not.toBeNull();
  expect(cookie!.httpOnly).toBe(true);
  expect(cookie!.sameSite).toBe('Strict');
  expect(cookie!.path).toBe('/api/auth');
  expect(cookie!.secure).toBe(false);
  expect(cookie!.domain).toBe('127.0.0.1');
  expect(cookie!.expires * 1000).toBeGreaterThan(Date.now() + 24 * 60 * 60 * 1000);
});
