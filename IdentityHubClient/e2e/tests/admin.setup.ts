import { mkdirSync } from 'node:fs';
import { ADMIN_STATE, AUTH_DIR } from '../support/env.mjs';
import { expect, loginViaUi, test } from '../support/fixtures';
import { runInfo } from '../support/run';

test('signs in the Admin and saves the session', async ({ page }) => {
  const { admin } = runInfo();
  await loginViaUi(page, admin.email, admin.password);
  await expect(page).toHaveURL(/\/dashboard$/);
  mkdirSync(AUTH_DIR, { recursive: true });
  await page.context().storageState({ path: ADMIN_STATE });
});
