import { expect, loginViaUi, test } from '../support/fixtures';
import { runInfo } from '../support/run';

test('signs in the Admin through the form', async ({ page }) => {
  const { admin } = runInfo();
  await loginViaUi(page, admin.email, admin.password);
  await expect(page).toHaveURL(/\/dashboard$/);
});
