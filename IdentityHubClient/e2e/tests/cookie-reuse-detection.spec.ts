import { request } from '@playwright/test';
import { t } from '../support/i18n';
import {
  CLIENT_HEADER,
  apiRoute,
  expect,
  refreshCookie,
  refreshCookieFingerprint,
  signInPage,
  test,
} from '../support/fixtures';
import { runInfo } from '../support/run';

const REFRESH = apiRoute('/api/auth/refresh-token');
const GRACE_WINDOW_MS = 11_000;

test('replaying a rotated refresh cookie revokes the session and is audited', async ({
  page,
  api,
  issues,
}) => {
  test.setTimeout(60_000);
  issues.allowHttpStatus(401, 'the revoked session is rejected on purpose');
  const user = await api.register('cookie-reuse');
  await signInPage(page, user.email, user.password);
  const stolen = await refreshCookie(page.context());
  expect(stolen, 'refresh cookie after sign-in').not.toBeNull();
  const stolenFingerprint = await refreshCookieFingerprint(page.context());

  const rotation = page.waitForResponse((response) => REFRESH(new URL(response.url())));
  await page.goto('/profile');
  expect((await rotation).status()).toBe(200);
  await expect(page.getByLabel(t('profile.fullName'))).toHaveValue(user.fullName);
  expect(await refreshCookieFingerprint(page.context())).not.toBe(stolenFingerprint);

  await page.waitForTimeout(GRACE_WINDOW_MS);
  const attacker = await request.newContext();
  try {
    const replay = await attacker.post(`${runInfo().apiUrl}/api/auth/refresh-token`, {
      headers: { ...CLIENT_HEADER, Cookie: `${stolen!.name}=${stolen!.value}` },
    });
    expect(replay.status()).toBe(401);
    expect(((await replay.json()) as { code?: string }).code).toBe('refresh_token_reused');
    expect(Object.keys(await replay.json())).not.toContain('accessToken');
  } finally {
    await attacker.dispose();
  }

  const restore = page.waitForResponse((response) => REFRESH(new URL(response.url())));
  await page.reload();
  expect((await restore).status()).toBe(401);
  await expect(page).toHaveURL(/\/login/);
  expect(await refreshCookieFingerprint(page.context())).toBeNull();

  const admin = await api.loginAdmin();
  const reuse = await api.auditEntries(admin.accessToken, 'RefreshTokenReuseDetected');
  expect(
    reuse.filter((entry) => entry.actorEmail === user.email || entry.targetEmail === user.email),
  ).toHaveLength(1);
});
