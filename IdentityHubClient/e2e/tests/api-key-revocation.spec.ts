import type { APIRequestContext } from '@playwright/test';
import { bearer, newPassword, type Api, type TestUser } from '../support/api';
import { t } from '../support/i18n';
import { apiPath, expect, seedSession, test } from '../support/fixtures';

async function createKey(
  request: APIRequestContext,
  token: string,
  scope: 'ReadOnly' | 'FullAccess',
): Promise<string> {
  const response = await request.post(apiPath('/api/api-keys'), {
    headers: bearer(token),
    data: { name: `E2E ${scope}`, scope },
  });
  expect(response.status()).toBe(201);
  return ((await response.json()) as { key: string }).key;
}

async function useKey(request: APIRequestContext, key: string): Promise<number> {
  return (await request.get(apiPath('/api/users/me'), { headers: { 'X-Api-Key': key } })).status();
}

async function keysOf(api: Api, request: APIRequestContext, user: TestUser): Promise<string[]> {
  const token = (await api.login(user.email, user.password)).accessToken;
  const keys = [
    await createKey(request, token, 'ReadOnly'),
    await createKey(request, token, 'FullAccess'),
  ];
  for (const key of keys) {
    expect(await useKey(request, key)).toBe(200);
  }
  return keys;
}

test('changing the password revokes every API key of the user', async ({ page, api }) => {
  const user = await api.register('key-password');
  const other = await api.register('key-other');
  const keys = await keysOf(api, page.request, user);
  const [otherKey] = await keysOf(api, page.request, other);
  await seedSession(page, await api.login(user.email, user.password));

  await page.goto('/change-password');
  await expect(page.getByTestId('change-password-api-keys-notice')).toHaveText(
    t('changePassword.apiKeys'),
  );
  const changed = newPassword();
  await page.getByLabel(t('changePassword.currentPassword')).fill(user.password);
  await page.getByLabel(t('changePassword.newPassword'), { exact: true }).fill(changed);
  await page.getByLabel(t('changePassword.confirmNewPassword')).fill(changed);
  await page.getByRole('button', { name: t('changePassword.submit') }).click();
  await expect(page).toHaveURL(/\/login/);

  for (const key of keys) {
    expect(await useKey(page.request, key)).toBe(401);
  }
  expect(await useKey(page.request, otherKey)).toBe(200);

  const admin = await api.loginAdmin();
  const revoked = await api.auditEntries(admin.accessToken, 'ApiKeysRevoked');
  const entry = revoked.find((item) => item.targetEmail === user.email);
  expect(entry?.details).toBe('reason password_changed; count 2');
});

test('deactivating a user revokes their API keys for good', async ({ page, api }) => {
  const user = await api.register('key-deactivated');
  const keys = await keysOf(api, page.request, user);
  const admin = await api.loginAdmin();

  await api.setActive(admin.accessToken, user.id, false);
  await api.setActive(admin.accessToken, user.id, true);

  for (const key of keys) {
    expect(await useKey(page.request, key)).toBe(401);
  }
  const revoked = await api.auditEntries(admin.accessToken, 'ApiKeysRevoked');
  const entry = revoked.find((item) => item.targetEmail === user.email);
  expect(entry?.details).toBe('reason user_deactivated; count 2');
});
