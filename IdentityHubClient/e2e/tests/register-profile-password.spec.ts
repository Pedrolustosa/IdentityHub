import { newPassword, uniqueEmail, uniqueName } from '../support/api';
import { t } from '../support/i18n';
import { expect, loginViaUi, test } from '../support/fixtures';

test.describe('registration, profile and password change', () => {
  test('a new User registers, edits the profile and changes the password through the single flow', async ({
    page,
    api,
    openContext,
    issues,
  }) => {
    issues.allowHttpStatus(401, 'the old password and the ended session are rejected on purpose');
    const email = uniqueEmail('register');
    const fullName = uniqueName('register');
    const password = newPassword();

    await page.goto('/register');
    await page.getByLabel(t('auth.register.fullName')).fill(fullName);
    await page.getByLabel(t('auth.register.email')).fill(email);
    const role = page.getByLabel(t('auth.register.role'));
    await expect(role).toHaveValue('User');
    await expect(role.locator('option:checked')).toHaveText(t('roles.User'));
    await page.getByLabel(t('auth.register.password'), { exact: true }).fill(password);
    await page.getByLabel(t('auth.register.confirmPassword')).fill(password);
    await page.getByRole('button', { name: t('auth.register.submit') }).click();
    await expect(page).toHaveURL(/\/login/);

    const other = await (await openContext()).newPage();
    await loginViaUi(other, email, password);
    await expect(other).toHaveURL(/\/profile$/);

    await loginViaUi(page, email, password);
    await expect(page).toHaveURL(/\/profile$/);
    await expect(page.locator('input[type="password"]')).toHaveCount(0);

    const renamed = uniqueName('renamed');
    await page.getByLabel(t('profile.fullName')).fill(renamed);
    await page.getByRole('button', { name: t('profile.save') }).click();
    await expect(page.getByText(t('toast.profileUpdated'))).toBeVisible();
    await page.reload();
    await expect(page.getByLabel(t('profile.fullName'))).toHaveValue(renamed);

    const changed = newPassword();
    const request = page.waitForRequest((r) => r.url().endsWith('/api/auth/change-password'));
    await page.getByRole('link', { name: t('profile.changePassword') }).click();
    await page.getByLabel(t('changePassword.currentPassword')).fill(password);
    await page.getByLabel(t('changePassword.newPassword'), { exact: true }).fill(changed);
    await page.getByLabel(t('changePassword.confirmNewPassword')).fill(changed);
    await page.getByRole('button', { name: t('changePassword.submit') }).click();
    expect((await request).method()).toBe('POST');
    await expect(page).toHaveURL(/\/login/);
    await expect(page.getByText(t('changePassword.success'))).toBeVisible();

    const oldLogin = await api.http.post('/api/auth/login', { data: { email, password } });
    expect(oldLogin.status()).toBe(401);
    await api.login(email, changed);

    await other.getByRole('link', { name: t('nav.sessions') }).click();
    await expect(other).toHaveURL(/\/login/);
  });
});
