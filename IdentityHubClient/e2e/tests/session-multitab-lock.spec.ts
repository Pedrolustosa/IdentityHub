import type { Route } from '@playwright/test';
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

test('two tabs that get 401 together send a single refresh and both stay signed in', async ({
  page,
  api,
  issues,
}) => {
  issues.allowHttpStatus(401, 'both tabs get a simulated 401 at the same time');
  const user = await api.register('multitab');
  await seedSession(page, await api.login(user.email, user.password));
  const context = page.context();
  const second = await context.newPage();
  for (const tab of [page, second]) {
    await tab.goto('/profile');
    await expect(tab.getByLabel(t('profile.fullName'))).toHaveValue(user.fullName);
  }

  let refreshCalls = 0;
  context.on('request', (request) => {
    if (request.method() === 'POST' && REFRESH(new URL(request.url()))) {
      refreshCalls++;
    }
  });
  const held: Route[] = [];
  await context.route(SESSIONS, async (route) => {
    if (held.length >= 2) {
      await route.continue();
      return;
    }
    held.push(route);
    if (held.length === 2) {
      await Promise.all(held.map((pending) => fulfillProblem(pending, 401)));
    }
  });

  await Promise.all(
    [page, second].map((tab) => tab.getByRole('link', { name: t('nav.sessions') }).click()),
  );

  for (const tab of [page, second]) {
    await expect(tab).toHaveURL(/\/sessions$/);
    await expect(tab.getByRole('heading', { name: t('sessions.title') })).toBeVisible();
    await expect(tab.getByText(t('sessions.current'))).toBeVisible();
  }
  expect(refreshCalls).toBe(1);

  for (const tab of [page, second]) {
    await tab.getByRole('link', { name: t('nav.profile') }).click();
    await expect(tab.getByLabel(t('profile.fullName'))).toHaveValue(user.fullName);
  }

  const admin = await api.loginAdmin();
  const reuse = await api.auditEntries(admin.accessToken, 'RefreshTokenReuseDetected');
  expect(
    reuse.filter((entry) => entry.actorEmail === user.email || entry.targetEmail === user.email),
  ).toEqual([]);
  expect(await storedRefreshToken(second)).toBe(await storedRefreshToken(page));
});
