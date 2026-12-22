import { bearer, newPassword, uniqueEmail } from '../support/api';
import { t } from '../support/i18n';
import { apiPath, expect, signInPage, test } from '../support/fixtures';

test('a manager who is not Admin cannot create an Admin or grant permissions they lack', async ({
  page,
  api,
}) => {
  const admin = (await api.loginAdmin()).accessToken;
  const managerRole = await api.createRole(admin, ['users.read', 'users.manage', 'roles.read']);
  const strongRole = await api.createRole(admin, ['audit.read']);
  const weakRole = await api.createRole(admin, ['users.read']);
  const manager = await api.register('creator');
  await api.assignRole(admin, manager.id, managerRole.name);
  const token = (await api.login(manager.email, manager.password)).accessToken;

  await signInPage(page, manager.email, manager.password);
  await page.goto('/users');
  await page.getByRole('button', { name: t('users.actions.create') }).click();
  const dialog = page.getByRole('dialog', { name: t('users.createDialog.title') });

  await expect(dialog.getByRole('checkbox', { name: t('roles.Admin') })).toBeDisabled();
  await expect(dialog.getByText(t('users.rolesDialog.adminOnly'))).toBeVisible();
  await expect(dialog.getByRole('checkbox', { name: strongRole.name })).toBeDisabled();
  await expect(dialog.getByRole('checkbox', { name: weakRole.name })).toBeEnabled();
  await dialog.getByRole('button', { name: t('confirmDialog.cancel') }).click();

  const attempts = [
    { roles: ['Admin'], code: 'admin_role_restricted' },
    { roles: [weakRole.name, strongRole.name], code: 'privilege_escalation' },
  ];
  for (const attempt of attempts) {
    const email = uniqueEmail('blocked');
    const response = await page.request.post(apiPath('/api/users'), {
      headers: bearer(token),
      data: { fullName: 'Blocked', email, password: newPassword(), roles: attempt.roles },
    });
    expect(response.status()).toBe(403);
    expect(((await response.json()) as { code: string }).code).toBe(attempt.code);

    const listed = await page.request.get(apiPath('/api/users'), {
      headers: bearer(admin),
      params: { search: email },
    });
    expect(((await listed.json()) as { totalCount: number }).totalCount).toBe(0);
  }
});
