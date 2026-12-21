import { en, t } from '../support/i18n';
import { expect, loginViaUi, test } from '../support/fixtures';
import { runInfo } from '../support/run';

test.describe('sign-in and sign-out', () => {
  test('the Admin reaches the dashboard and signing out protects the routes again', async ({
    page,
  }) => {
    const { admin } = runInfo();

    await loginViaUi(page, admin.email, admin.password);
    await expect(page).toHaveURL(/\/dashboard$/);

    await page.getByRole('button', { name: t('nav.logout') }).click();
    await expect(page).toHaveURL(/\/login/);
    await expect(page.getByRole('heading', { name: t('auth.login.title') })).toBeVisible();

    await page.goto('/dashboard');
    await expect(page).toHaveURL(/\/login/);
    await expect(page.getByRole('heading', { name: t('auth.login.title') })).toBeVisible();
  });

  test('a wrong password shows the generic message', async ({ page, api, issues }) => {
    issues.allowHttpStatus(401, 'the wrong password is rejected on purpose');
    const user = await api.register('wrong-password');

    await loginViaUi(page, user.email, `${user.password}x`);

    await expect(page.getByText(t('errors.unauthorized'))).toBeVisible();
    await expect(page).toHaveURL(/\/login/);
  });

  test('the language chosen with the flags changes the texts and survives a reload', async ({
    page,
  }) => {
    await page.goto('/login');
    await expect(page.getByRole('heading', { name: t('auth.login.title') })).toBeVisible();

    await page.getByRole('radio', { name: 'English' }).click();
    await expect(page.getByRole('heading', { name: en('auth.login.title') })).toBeVisible();
    await expect(page.locator('html')).toHaveAttribute('lang', 'en');

    await page.reload();
    await expect(page.getByRole('heading', { name: en('auth.login.title') })).toBeVisible();
    await expect(page.getByRole('radio', { name: 'English' })).toHaveAttribute(
      'aria-checked',
      'true',
    );
  });
});
