import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { t } from '../support/i18n';
import { expect, test } from '../support/fixtures';
import { runInfo } from '../support/run';

function staticConfigFailureMessage(): string {
  const main = readFileSync(fileURLToPath(new URL('../../src/main.ts', import.meta.url)), 'utf8');
  const match = /document\.body\.textContent\s*=\s*'([^']+)'/.exec(main);
  if (!match?.[1]) {
    throw new Error('The static config failure message was not found in src/main.ts.');
  }
  return match[1];
}

test.describe('runtime configuration', () => {
  test('loads config.json at runtime with no-store and calls the API it names', async ({
    page,
    issues,
  }) => {
    issues.allowHttpStatus(401, 'the sign-in attempt with an unknown account is expected to fail');
    const configResponse = page.waitForResponse((response) =>
      new URL(response.url()).pathname.endsWith('/config.json'),
    );

    await page.goto('/');

    const config = await configResponse;
    expect(new URL(config.url()).searchParams.get('ngsw-bypass')).toBe('true');
    expect(config.headers()['cache-control']).toBe('no-store');
    expect(await config.json()).toEqual({ apiUrl: runInfo().apiUrl });
    await expect(page).toHaveURL(/\/login/);
    await expect(page.getByRole('heading', { name: t('auth.login.title') })).toBeVisible();

    const login = page.waitForRequest((request) => request.url().includes('/api/auth/login'));
    await page.getByLabel(t('auth.login.email')).fill('e2e-nobody@example.test');
    await page.getByLabel(t('auth.login.password'), { exact: true }).fill('Wrong-password-1');
    await page.getByRole('button', { name: t('auth.login.submit') }).click();
    expect((await login).url()).toBe(`${runInfo().apiUrl}/api/auth/login`);
  });

  test('shows the static failure message when config.json is missing', async ({ page, issues }) => {
    issues.allowHttpStatus(404, 'config.json is answered with 404 on purpose');
    issues.allow(
      /^console: (ERROR )?AppConfigError: Failed to fetch application config: HTTP 404\./,
      'main.ts logs the bootstrap failure before showing the static message',
    );
    await page.route('**/config.json*', (route) => route.fulfill({ status: 404, body: '' }));

    await page.goto('/');

    await expect(page.locator('body')).toHaveText(staticConfigFailureMessage());
  });
});
