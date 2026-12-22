import { readFileSync } from 'node:fs';
import { request, type BrowserContext } from '@playwright/test';
import { bearer, newPassword, uniqueEmail, uniqueName } from '../support/api';
import { CLOSED_API_ORIGIN, CLOSED_RUN_FILE } from '../support/env.mjs';
import { t } from '../support/i18n';
import { expect, loginViaUi, test } from '../support/fixtures';
import { runInfo, type RunInfo } from '../support/run';

function closedRun(): RunInfo {
  return JSON.parse(readFileSync(CLOSED_RUN_FILE, 'utf8')) as RunInfo;
}

async function useClosedInstance(context: BrowserContext): Promise<void> {
  const origin = new URL(runInfo().apiUrl).origin;
  await context.route(
    (url) => url.origin === origin,
    async (route) => {
      const response = await route.fetch({
        url: route.request().url().replace(origin, CLOSED_API_ORIGIN),
      });
      await route.fulfill({ response });
    },
  );
}

test('with registration closed, the Admin creates an account that must change the password first', async ({
  page,
  context,
  openContext,
  issues,
}) => {
  issues.allowHttpStatus(403, 'the pending password change blocks the API on purpose');
  issues.allowHttpStatus(409, 'the repeated email is refused on purpose');
  const { admin } = closedRun();
  await useClosedInstance(context);
  const email = uniqueEmail('created');
  const fullName = uniqueName('created');
  const temporary = newPassword();

  await loginViaUi(page, admin.email, admin.password);
  await expect(page).toHaveURL(/\/dashboard$/);
  await page.goto('/users');
  await page.getByRole('button', { name: t('users.actions.create') }).click();

  const dialog = page.getByRole('dialog', { name: t('users.createDialog.title') });
  await expect(dialog.getByText(t('users.createDialog.notice'))).toBeVisible();
  await dialog.getByLabel(t('users.createDialog.fullName')).fill(fullName);
  await dialog.getByLabel(t('users.createDialog.email')).fill(email);
  await dialog.getByLabel(t('users.createDialog.password'), { exact: true }).fill(temporary);
  await dialog.getByLabel(t('users.createDialog.confirmPassword')).fill(temporary);
  await expect(dialog.getByRole('checkbox', { name: t('roles.User') })).toBeChecked();
  await dialog.getByRole('button', { name: t('users.createDialog.submit') }).click();

  await expect(page.getByText(t('toast.userCreated'))).toBeVisible();
  await expect(dialog).toBeHidden();
  await page.getByLabel(t('users.filters.search')).fill(email);
  await expect(page.getByRole('row').filter({ hasText: email })).toHaveCount(1);

  await page.getByRole('button', { name: t('users.actions.create') }).click();
  await dialog.getByLabel(t('users.createDialog.fullName')).fill(fullName);
  await dialog.getByLabel(t('users.createDialog.email')).fill(email);
  await dialog.getByLabel(t('users.createDialog.password'), { exact: true }).fill(temporary);
  await dialog.getByLabel(t('users.createDialog.confirmPassword')).fill(temporary);
  await dialog.getByRole('button', { name: t('users.createDialog.submit') }).click();
  await expect(page.getByText(t('errors.codes.user_already_exists'))).toBeVisible();
  await dialog.getByRole('button', { name: t('confirmDialog.cancel') }).click();
  await expect(dialog).toBeHidden();

  const userContext = await openContext();
  await useClosedInstance(userContext);
  const userPage = await userContext.newPage();
  await loginViaUi(userPage, email, temporary);
  await expect(userPage).toHaveURL(/\/change-password/);
  await expect(userPage.getByText(t('changePassword.required'))).toBeVisible();

  const changed = newPassword();
  await userPage.getByLabel(t('changePassword.currentPassword')).fill(temporary);
  await userPage.getByLabel(t('changePassword.newPassword'), { exact: true }).fill(changed);
  await userPage.getByLabel(t('changePassword.confirmNewPassword')).fill(changed);
  await userPage.getByRole('button', { name: t('changePassword.submit') }).click();
  await expect(userPage).toHaveURL(/\/login/);

  await loginViaUi(userPage, email, changed);
  await expect(userPage).toHaveURL(/\/profile$/);
  await expect(userPage.getByLabel(t('profile.fullName'))).toHaveValue(fullName);

  const closed = await request.newContext({ baseURL: CLOSED_API_ORIGIN });
  try {
    const signedIn = await closed.post('/api/auth/login', {
      data: { email: admin.email, password: admin.password },
    });
    const token = ((await signedIn.json()) as { auth: { accessToken: string } }).auth.accessToken;
    const audit = await closed.get('/api/audit-logs', {
      headers: bearer(token),
      params: { action: 'UserCreatedByAdmin', pageSize: 100 },
    });
    const text = await audit.text();
    expect(text).toContain('roles User');
    expect(text).not.toContain(temporary);
    expect(text).not.toContain(email);
    const register = await closed.post('/api/auth/register', {
      data: { fullName, email: uniqueEmail('closed'), password: newPassword(), role: 'User' },
    });
    expect(register.status()).toBe(403);
  } finally {
    await closed.dispose();
  }
});
