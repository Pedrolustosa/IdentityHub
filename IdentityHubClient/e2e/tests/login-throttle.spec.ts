import { type BrowserContext, type Page } from '@playwright/test';
import { randomBytes } from 'node:crypto';
import { t } from '../support/i18n';
import { expect, loginViaUi, test } from '../support/fixtures';
import { runInfo } from '../support/run';

const FORWARDED_FOR = 'x-forwarded-for';

function randomPrefixAddress(): string {
  const [a, b, c, d] = randomBytes(4);
  return `2001:db8:${((a << 8) | b).toString(16)}:${((c << 8) | d).toString(16)}::1`;
}

async function pinOrigin(context: BrowserContext, address: string): Promise<void> {
  const { apiUrl } = runInfo();
  await context.route(
    (url) => url.origin === apiUrl,
    (route) =>
      route.continue({ headers: { ...route.request().headers(), [FORWARDED_FOR]: address } }),
  );
}

async function attempt(page: Page, email: string, password: string): Promise<number> {
  await page.getByLabel(t('auth.login.email')).fill(email);
  await page.getByLabel(t('auth.login.password'), { exact: true }).fill(password);
  const [response] = await Promise.all([
    page.waitForResponse((item) => new URL(item.url()).pathname === '/api/auth/login'),
    page.getByRole('button', { name: t('auth.login.submit') }).click(),
  ]);
  return response.status();
}

test.describe('sign-in blocking per connection', () => {
  test('five wrong passwords block the Admin only from that connection', async ({
    page,
    context,
    api,
    openContext,
    issues,
  }) => {
    issues.allowHttpStatus(401, 'the wrong passwords are rejected on purpose');
    issues.allowHttpStatus(429, 'the blocked connection is refused on purpose');
    const { admin } = runInfo();
    const attacker = randomPrefixAddress();
    await pinOrigin(context, attacker);

    await page.goto('/login');
    for (let failure = 0; failure < 5; failure++) {
      expect(await attempt(page, admin.email, `${admin.password}x`)).toBe(401);
    }
    expect(await attempt(page, admin.email, admin.password)).toBe(429);

    const blocked = page.getByTestId('login-blocked');
    await expect(blocked).toHaveText(t('errors.loginTemporarilyBlocked', { minutes: 1 }));
    await expect(page.getByLabel(t('auth.login.email'))).toBeDisabled();
    await expect(page.getByLabel(t('auth.login.password'), { exact: true })).toBeDisabled();
    await expect(page.getByRole('button', { name: t('auth.login.submit') })).toBeDisabled();

    const direct = await api.http.post('/api/auth/login', {
      data: { email: admin.email, password: admin.password },
      headers: { [FORWARDED_FOR]: attacker },
    });
    expect(direct.status()).toBe(429);
    expect(Number(direct.headers()['retry-after'])).toBeGreaterThan(0);
    expect(((await direct.json()) as { code?: string }).code).toBe('login_temporarily_blocked');

    const ownerContext = await openContext();
    await pinOrigin(ownerContext, randomPrefixAddress());
    const ownerPage = await ownerContext.newPage();
    await loginViaUi(ownerPage, admin.email, admin.password);
    await expect(ownerPage).toHaveURL(/\/dashboard$/);
  });
});
