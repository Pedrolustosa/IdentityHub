import { ADMIN_STATE } from '../support/env.mjs';
import { t } from '../support/i18n';
import { expect, loginViaUi, seedSession, test } from '../support/fixtures';

test.use({ storageState: ADMIN_STATE });

test('the Admin deactivates a signed-in user, who is signed out at once and cannot sign in again', async ({
  page,
  api,
  openContext,
  issues,
}) => {
  issues.allowHttpStatus(
    401,
    'the revoked session and the deactivated sign-in are rejected on purpose',
  );
  issues.allowHttpStatus(403, 'the deactivated account is refused on purpose');
  const user = await api.register('deactivate');
  const userPage = await (await openContext()).newPage();
  await seedSession(userPage, await api.login(user.email, user.password));
  await userPage.goto('/profile');
  await expect(userPage.getByLabel(t('profile.fullName'))).toHaveValue(user.fullName);

  await page.goto('/users');
  await page.getByLabel(t('users.filters.search')).fill(user.email);
  const row = page.getByRole('row').filter({ hasText: user.email });
  await expect(row).toHaveCount(1);
  await row.getByRole('button', { name: t('users.actions.deactivate') }).click();
  await page
    .getByRole('dialog')
    .getByRole('button', { name: t('users.actions.deactivate') })
    .click();
  await expect(page.getByText(t('toast.userDeactivated'))).toBeVisible();
  await expect(row.getByText(t('users.status.inactive'))).toBeVisible();

  await userPage.getByRole('link', { name: t('nav.sessions') }).click();
  await expect(userPage).toHaveURL(/\/login/);
  await expect(userPage.getByText(t('errors.sessionRevoked'))).toBeVisible();

  await loginViaUi(userPage, user.email, user.password);
  await expect(userPage.getByText(t('errors.codes.account_deactivated'))).toBeVisible();
  await expect(userPage).toHaveURL(/\/login/);

  await page.goto('/audit');
  await page.getByLabel(t('audit.filters.search')).fill(user.email);
  await expect(
    page.getByRole('row').filter({ hasText: t('audit.actions.UserDeactivated') }),
  ).toHaveCount(1);
});
