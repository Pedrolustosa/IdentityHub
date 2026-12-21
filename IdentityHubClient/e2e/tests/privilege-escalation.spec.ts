import { bearer } from '../support/api';
import { t } from '../support/i18n';
import { apiPath, expect, seedSession, test } from '../support/fixtures';

const MANAGER_PERMISSIONS = ['users.read', 'users.manage', 'roles.read', 'roles.manage'];

test('a limited manager cannot grant what they lack, assign a stronger role or touch an Admin', async ({
  page,
  api,
}) => {
  const admin = await api.loginAdmin();
  const role = await api.createRole(admin.accessToken, MANAGER_PERMISSIONS);
  const stronger = await api.createRole(admin.accessToken, ['audit.read']);
  const manager = await api.register('manager');
  const target = await api.register('target');
  await api.assignRole(admin.accessToken, manager.id, role.name);
  const session = await api.login(manager.email, manager.password);
  await seedSession(page, session);

  await page.goto('/roles');
  await page.getByRole('button', { name: role.name }).click();
  await expect(
    page.getByRole('heading', { name: t('roles.permissionsPanel.title', { name: role.name }) }),
  ).toBeVisible();
  const notOwned = page.getByRole('checkbox', { name: t('permissions.items.audit.read') });
  await expect(notOwned).toBeDisabled();
  await expect(notOwned).toHaveAttribute('title', t('roles.permissionsPanel.notOwned'));
  await expect(
    page.getByRole('checkbox', { name: t('permissions.items.users.manage') }),
  ).toBeEnabled();

  const headers = bearer(session.accessToken);
  const grant = await page.request.put(apiPath(`/api/roles/${role.id}/permissions`), {
    headers,
    data: { permissions: [...MANAGER_PERMISSIONS, 'audit.read'] },
  });
  expect(grant.status()).toBe(403);
  expect((await grant.json()).code).toBe('privilege_escalation');

  const assign = await page.request.post(apiPath(`/api/users/${target.id}/roles`), {
    headers,
    data: { role: stronger.name },
  });
  expect(assign.status()).toBe(403);
  expect((await assign.json()).code).toBe('privilege_escalation');

  const assignAdmin = await page.request.post(apiPath(`/api/users/${target.id}/roles`), {
    headers,
    data: { role: 'Admin' },
  });
  expect(assignAdmin.status()).toBe(409);
  expect((await assignAdmin.json()).code).toBe('admin_role_restricted');

  const deactivate = await page.request.patch(apiPath(`/api/users/${admin.user.id}/status`), {
    headers,
    data: { isActive: false },
  });
  expect(deactivate.status()).toBe(403);
  expect((await deactivate.json()).code).toBe('admin_account_restricted');

  const fresh = await api.loginAdmin();
  const blocked = await api.auditEntries(fresh.accessToken, 'PrivilegeEscalationBlocked');
  expect(blocked.filter((entry) => entry.actorEmail === manager.email)).toHaveLength(2);
  const protectedAdmin = await api.auditEntries(fresh.accessToken, 'AdminAccountProtected');
  expect(protectedAdmin.filter((entry) => entry.actorEmail === manager.email)).toHaveLength(1);
});
