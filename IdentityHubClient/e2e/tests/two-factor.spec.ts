import type { Page } from '@playwright/test';
import { t } from '../support/i18n';
import { expect, loginViaUi, seedSession, test } from '../support/fixtures';
import { base32Decode, secondsLeftInStep, totp } from '../support/totp';

async function currentCode(secret: Buffer): Promise<string> {
  const left = secondsLeftInStep();
  if (left < 2) {
    await new Promise((resolve) => setTimeout(resolve, left * 1000 + 100));
  }
  return totp(secret);
}

async function sharedKey(page: Page): Promise<Buffer> {
  const key = page.getByTestId('two-factor-shared-key');
  await expect(key).not.toBeEmpty();
  return base32Decode((await key.textContent()) ?? '');
}

test('enables two-factor with the manual key and then requires a code to sign in', async ({
  page,
  api,
  issues,
}) => {
  issues.allowHttpStatus(400, 'the wrong two-factor code is rejected on purpose');
  issues.allowHttpStatus(401, 'the wrong two-factor code is rejected on purpose');
  const user = await api.register('two-factor');
  await seedSession(page, await api.login(user.email, user.password));
  await page.goto('/profile');
  await expect(page.getByText(t('profile.twoFactor.status.disabled'))).toBeVisible();

  await page.getByRole('button', { name: t('profile.twoFactor.enable') }).click();
  const secret = await sharedKey(page);
  await page.getByLabel(t('profile.twoFactor.setup.code')).fill(await currentCode(secret));
  await page.getByRole('button', { name: t('profile.twoFactor.setup.confirm') }).click();

  const codes = page.getByRole('dialog', { name: t('profile.twoFactor.codes.title') });
  await expect(codes).toBeVisible();
  const recovery = (await codes.getByRole('listitem').allTextContents()).map((code) => code.trim());
  expect(recovery.length).toBeGreaterThan(0);
  await codes.getByRole('button', { name: t('profile.twoFactor.codes.acknowledge') }).click();
  await expect(codes).toBeHidden();
  await expect(page.getByText(t('profile.twoFactor.status.enabled'))).toBeVisible();

  await page.reload();
  await expect(page.getByText(t('profile.twoFactor.status.enabled'))).toBeVisible();
  await expect(page.getByText(recovery[0]!, { exact: true })).toHaveCount(0);

  await page.getByRole('button', { name: t('nav.logout') }).click();
  await loginViaUi(page, user.email, user.password);
  await expect(page).toHaveURL(/\/login\/two-factor/);

  const valid = await currentCode(secret);
  const wrong = valid === '000000' ? '111111' : '000000';
  await page.getByRole('textbox', { name: t('auth.twoFactor.code') }).fill(wrong);
  await page.getByRole('button', { name: t('auth.twoFactor.submit') }).click();
  await expect(page.getByText(t('errors.codes.invalid_two_factor_code'))).toBeVisible();
  await expect(page).toHaveURL(/\/login\/two-factor/);

  await page
    .getByRole('textbox', { name: t('auth.twoFactor.code') })
    .fill(await currentCode(secret));
  await page.getByRole('button', { name: t('auth.twoFactor.submit') }).click();
  await expect(page).toHaveURL(/\/profile$/);
});
