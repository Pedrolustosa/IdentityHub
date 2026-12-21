import type { Page } from '@playwright/test';
import { bearer, type TestRole } from '../support/api';
import { ADMIN_STATE } from '../support/env.mjs';
import { t } from '../support/i18n';
import { apiPath, expect, seedSession, test } from '../support/fixtures';

test.use({ storageState: ADMIN_STATE });

const REASON = 'E2E temporary access check';

async function requestRole(page: Page, role: TestRole): Promise<void> {
  await page.goto('/access-requests');
  await page.getByLabel(t('accessRequests.form.role')).selectOption({ label: role.name });
  await page.getByLabel(t('accessRequests.form.reason')).fill(REASON);
  await page.getByRole('button', { name: t('accessRequests.form.submit') }).click();
}

function pendingItem(page: Page, email: string) {
  return page
    .getByRole('listitem')
    .filter({ hasText: email })
    .filter({ has: page.getByRole('button', { name: t('accessRequests.review.approve') }) });
}

test('an approved request grants the permission and a denied one does not', async ({
  page,
  api,
  openContext,
  issues,
}) => {
  issues.allowHttpStatus(403, 'the permission check before approval is refused on purpose');
  issues.allowHttpStatus(401, 'the approval revokes the tokens issued before it');
  const admin = await api.loginAdmin();
  const role = await api.createRole(admin.accessToken, ['audit.read'], {
    isRequestable: true,
    maxGrantHours: 2,
  });
  const approved = await api.register('jit-approved');
  const denied = await api.register('jit-denied');
  const auditFor = async (token: string) =>
    (await page.request.get(apiPath('/api/audit-logs'), { headers: bearer(token) })).status();

  const sessions = new Map<string, string>();
  for (const user of [approved, denied]) {
    const userPage = await (await openContext()).newPage();
    const session = await api.login(user.email, user.password);
    sessions.set(user.email, session.accessToken);
    await seedSession(userPage, session);
    await requestRole(userPage, role);
    await expect(userPage.getByText(REASON)).toBeVisible();
    expect(await auditFor(session.accessToken)).toBe(403);
  }

  await page.goto('/access-requests/review');
  await pendingItem(page, approved.email)
    .getByRole('button', { name: t('accessRequests.review.approve') })
    .click();
  await page
    .getByRole('dialog')
    .getByRole('button', { name: t('accessRequests.review.approve') })
    .click();
  await expect(pendingItem(page, approved.email)).toHaveCount(0);

  await pendingItem(page, denied.email)
    .getByRole('button', { name: t('accessRequests.review.deny') })
    .click();
  const denyDialog = page.getByRole('dialog');
  await denyDialog.getByLabel(t('accessRequests.deny.note')).fill('E2E denial');
  await denyDialog.getByRole('button', { name: t('accessRequests.review.deny') }).click();
  await expect(pendingItem(page, denied.email)).toHaveCount(0);

  expect(await auditFor(sessions.get(approved.email)!)).toBe(401);
  const renewed = await api.login(approved.email, approved.password);
  expect(await auditFor(renewed.accessToken)).toBe(200);
  expect(await auditFor(sessions.get(denied.email)!)).toBe(403);
});
