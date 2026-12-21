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

test('a limited manager cannot change the public registration role', async ({ page, api }) => {
  const admin = await api.loginAdmin();
  const role = await api.createRole(admin.accessToken, MANAGER_PERMISSIONS);
  const manager = await api.register('public-manager');
  await api.assignRole(admin.accessToken, manager.id, role.name);
  const session = await api.login(manager.email, manager.password);
  await seedSession(page, session);

  await page.goto('/roles');
  await page
    .getByRole('button', { name: new RegExp(`^${t('roles.User')} ${t('roles.page.system')}`) })
    .click();
  await expect(page.getByTestId('public-role-notice')).toHaveText(
    t('roles.permissionsPanel.publicRole'),
  );
  await expect(
    page.getByRole('checkbox', { name: t('permissions.items.users.read') }),
  ).toBeDisabled();

  const roles = (await (
    await page.request.get(apiPath('/api/roles'), { headers: bearer(admin.accessToken) })
  ).json()) as { id: string; name: string }[];
  const publicRole = roles.find((item) => item.name === 'User')!;
  const change = await page.request.put(apiPath(`/api/roles/${publicRole.id}/permissions`), {
    headers: bearer(session.accessToken),
    data: { permissions: ['roles.read'] },
  });
  expect(change.status()).toBe(403);
  expect((await change.json()).code).toBe('public_role_restricted');

  const fresh = await api.loginAdmin();
  const protectedRole = await api.auditEntries(fresh.accessToken, 'PublicRoleProtected');
  expect(protectedRole.filter((entry) => entry.actorEmail === manager.email)).toHaveLength(1);
});

test('a limited manager cannot deactivate a user who holds more than they do', async ({
  page,
  api,
}) => {
  const admin = await api.loginAdmin();
  const role = await api.createRole(admin.accessToken, MANAGER_PERMISSIONS);
  const stronger = await api.createRole(admin.accessToken, ['audit.read']);
  const manager = await api.register('status-manager');
  const target = await api.register('status-target');
  const plain = await api.register('status-plain');
  await api.assignRole(admin.accessToken, manager.id, role.name);
  await api.assignRole(admin.accessToken, target.id, stronger.name);
  const headers = bearer((await api.login(manager.email, manager.password)).accessToken);

  const blocked = await page.request.patch(apiPath(`/api/users/${target.id}/status`), {
    headers,
    data: { isActive: false },
  });
  expect(blocked.status()).toBe(403);
  expect((await blocked.json()).code).toBe('privilege_escalation');
  await api.login(target.email, target.password);

  const allowed = await page.request.patch(apiPath(`/api/users/${plain.id}/status`), {
    headers,
    data: { isActive: false },
  });
  expect(allowed.status()).toBe(200);
});

test('an approver who holds a permission only temporarily cannot approve it', async ({
  page,
  api,
  issues,
}) => {
  issues.allowHttpStatus(403, 'the approval without permanent possession is refused on purpose');
  const admin = await api.loginAdmin();
  const requestable = await api.createRole(admin.accessToken, ['audit.read'], {
    isRequestable: true,
    maxGrantHours: 2,
  });
  const reviewer = await api.createRole(admin.accessToken, ['access.review']);
  const approver = await api.register('temp-approver');
  const requester = await api.register('temp-requester');
  await api.assignRole(admin.accessToken, approver.id, reviewer.name);
  const reason = 'E2E temporary approver check';

  const own = await page.request.post(apiPath('/api/access-requests'), {
    headers: bearer((await api.login(approver.email, approver.password)).accessToken),
    data: { roleId: requestable.id, hours: 2, reason },
  });
  expect(own.status()).toBe(201);
  const granted = await page.request.post(
    apiPath(`/api/access-requests/${(await own.json()).id}/approve`),
    { headers: bearer(admin.accessToken), data: { hours: 2, note: null } },
  );
  expect(granted.status()).toBe(200);

  const pending = await page.request.post(apiPath('/api/access-requests'), {
    headers: bearer((await api.login(requester.email, requester.password)).accessToken),
    data: { roleId: requestable.id, hours: 2, reason },
  });
  expect(pending.status()).toBe(201);

  const session = await api.login(approver.email, approver.password);
  const audit = await page.request.get(apiPath('/api/audit-logs'), {
    headers: bearer(session.accessToken),
  });
  expect(audit.status()).toBe(200);
  await seedSession(page, session);
  await page.goto('/access-requests/review');
  const item = page
    .getByRole('listitem')
    .filter({ hasText: requester.email })
    .filter({ has: page.getByRole('button', { name: t('accessRequests.review.approve') }) });
  await item.getByRole('button', { name: t('accessRequests.review.approve') }).click();
  await page
    .getByRole('dialog')
    .getByRole('button', { name: t('accessRequests.review.approve') })
    .click();
  await expect(page.getByText(t('accessRequests.approve.permanentOnly'))).toBeVisible();
  await expect(item).toHaveCount(1);
});
