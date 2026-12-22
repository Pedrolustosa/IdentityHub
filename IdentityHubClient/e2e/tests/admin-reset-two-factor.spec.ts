import type { APIRequestContext, Page } from '@playwright/test';
import { bearer, newPassword, type Api, type TestUser } from '../support/api';
import { t } from '../support/i18n';
import { apiPath, expect, loginViaUi, signInPage, test } from '../support/fixtures';
import { runInfo } from '../support/run';
import { base32Decode, secondsLeftInStep, totp } from '../support/totp';

async function currentCode(secret: Buffer): Promise<string> {
  const left = secondsLeftInStep();
  if (left < 2) {
    await new Promise((resolve) => setTimeout(resolve, left * 1000 + 100));
  }
  return totp(secret);
}

async function enableTwoFactor(
  http: APIRequestContext,
  api: Api,
  user: TestUser,
): Promise<{ secret: Buffer; apiKey: string }> {
  const token = (await api.login(user.email, user.password)).accessToken;
  const key = await http.post(apiPath('/api/api-keys'), {
    headers: bearer(token),
    data: { name: 'E2E reset', scope: 'ReadOnly' },
  });
  expect(key.status()).toBe(201);
  const apiKey = ((await key.json()) as { key: string }).key;

  const setup = await http.post(apiPath('/api/two-factor/setup'), { headers: bearer(token) });
  const secret = base32Decode(((await setup.json()) as { sharedKey: string }).sharedKey);
  const enabled = await http.post(apiPath('/api/two-factor/enable'), {
    headers: bearer(token),
    data: { code: await currentCode(secret) },
  });
  expect(enabled.status()).toBe(200);

  return { secret, apiKey };
}

async function requiresTwoFactor(http: APIRequestContext, user: TestUser): Promise<boolean> {
  const response = await http.post(apiPath('/api/auth/login'), {
    data: { email: user.email, password: user.password },
  });
  expect(response.status()).toBe(200);
  return ((await response.json()) as { requiresTwoFactor: boolean }).requiresTwoFactor;
}

async function openResetDialog(page: Page, user: TestUser) {
  await page.goto('/users');
  await page.getByLabel(t('users.filters.search')).fill(user.email);
  const row = page.getByRole('row').filter({ hasText: user.email });
  await expect(row).toHaveCount(1);
  await row.getByRole('button', { name: t('users.actions.resetTwoFactor') }).click();
  const dialog = page.getByRole('alertdialog', { name: t('users.resetTwoFactorDialog.title') });
  await expect(dialog.getByText(t('users.resetTwoFactorDialog.effectSessions'))).toBeVisible();
  return { row, dialog };
}

test('the Admin resets the 2FA of a user who lost the authenticator', async ({
  page,
  api,
  openContext,
  issues,
}) => {
  issues.allowHttpStatus(401, 'the ended session and the revoked API key are rejected on purpose');
  const user = await api.register('reset-2fa');
  const { secret, apiKey } = await enableTwoFactor(page.request, api, user);

  const userPage = await (await openContext()).newPage();
  await loginViaUi(userPage, user.email, user.password);
  await expect(userPage).toHaveURL(/\/login\/two-factor/);
  await userPage
    .getByRole('textbox', { name: t('auth.twoFactor.code') })
    .fill(await currentCode(secret));
  await userPage.getByRole('button', { name: t('auth.twoFactor.submit') }).click();
  await expect(userPage).toHaveURL(/\/profile$/);
  const keyBefore = await page.request.get(apiPath('/api/users/me'), {
    headers: { 'X-Api-Key': apiKey },
  });
  expect(keyBefore.status()).toBe(200);

  const admin = runInfo().admin;
  await signInPage(page, admin.email, admin.password);
  const { row, dialog } = await openResetDialog(page, user);
  await dialog.getByLabel(t('users.resetTwoFactorDialog.password')).fill(admin.password);
  await dialog.getByRole('button', { name: t('users.resetTwoFactorDialog.submit') }).click();
  await expect(page.getByText(t('toast.twoFactorReset'))).toBeVisible();
  await expect(dialog).toBeHidden();
  await expect(row.getByRole('button', { name: t('users.actions.resetTwoFactor') })).toHaveCount(0);

  await userPage.getByRole('link', { name: t('nav.sessions') }).click();
  await expect(userPage).toHaveURL(/\/login/);
  await expect(userPage.getByRole('heading', { name: t('auth.login.title') })).toBeVisible();
  await userPage.goto('/profile');
  await expect(userPage).toHaveURL(/\/login/);

  const keyAfter = await page.request.get(apiPath('/api/users/me'), {
    headers: { 'X-Api-Key': apiKey },
  });
  expect(keyAfter.status()).toBe(401);

  await loginViaUi(userPage, user.email, user.password);
  await expect(userPage).toHaveURL(/\/profile$/);

  const entries = await api.auditEntries(
    (await api.loginAdmin()).accessToken,
    'UserTwoFactorReset',
  );
  const entry = entries.find((item) => item.succeeded && item.details?.includes('api_keys 1'));
  expect(entry, 'the reset should be audited with the counts').toBeTruthy();
  expect(JSON.stringify(entries)).not.toContain(admin.password);
});

test('a wrong Admin password changes nothing and repeated attempts are blocked', async ({
  page,
  api,
  issues,
}) => {
  issues.allowHttpStatus(400, 'the wrong Admin password is rejected on purpose');
  issues.allowHttpStatus(429, 'the repeated wrong password is blocked on purpose');
  const admin = (await api.loginAdmin()).accessToken;
  const operator = await api.register('reset-operator');
  await api.assignRole(admin, operator.id, 'Admin');
  const user = await api.register('reset-keep');
  await enableTwoFactor(page.request, api, user);

  await signInPage(page, operator.email, operator.password);
  const { dialog } = await openResetDialog(page, user);
  const password = dialog.getByLabel(t('users.resetTwoFactorDialog.password'));
  const submit = dialog.getByRole('button', { name: t('users.resetTwoFactorDialog.submit') });

  for (let attempt = 0; attempt < 5; attempt++) {
    await password.fill(newPassword());
    await submit.click();
    await expect(dialog.getByRole('alert')).toHaveText(t('errors.codes.invalid_password'));
    await expect(password).toHaveValue('');
  }

  await password.fill(operator.password);
  await submit.click();
  await expect(dialog.getByRole('alert')).toContainText(
    t('errors.loginTemporarilyBlocked', { minutes: 1 }),
  );
  await expect(password).toBeDisabled();
  await expect(submit).toBeDisabled();

  expect(await requiresTwoFactor(page.request, user)).toBe(true);
  await dialog.getByRole('button', { name: t('confirmDialog.cancel') }).click();
  await expect(dialog).toBeHidden();
});
