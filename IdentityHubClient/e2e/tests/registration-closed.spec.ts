import { request } from '@playwright/test';
import { CLOSED_API_ORIGIN } from '../support/env.mjs';
import { newPassword, uniqueEmail } from '../support/api';
import { t } from '../support/i18n';
import { expect, test } from '../support/fixtures';
import { runInfo } from '../support/run';

const REGISTRATION_PATHS = /^\/api\/auth\/(register|registration-options|registration-roles)$/;

function stripTrace(body: Record<string, unknown>): Record<string, unknown> {
  const { traceId: _traceId, correlationId: _correlationId, ...rest } = body;
  return rest;
}

test.describe('registration closed by configuration', () => {
  test('a closed instance hides the link, sends the route back to sign-in and refuses accounts', async ({
    page,
    context,
  }) => {
    const { apiUrl, admin } = runInfo();
    await context.route(
      (url) => url.origin === apiUrl && REGISTRATION_PATHS.test(url.pathname),
      async (route) => {
        const response = await route.fetch({
          url: route.request().url().replace(apiUrl, CLOSED_API_ORIGIN),
        });
        await route.fulfill({ response });
      },
    );

    await Promise.all([
      page.waitForResponse((item) => item.url().endsWith('/api/auth/registration-options')),
      page.goto('/login'),
    ]);
    await expect(page.getByRole('heading', { name: t('auth.login.title') })).toBeVisible();
    await expect(page.getByTestId('register-link')).toHaveCount(0);

    await page.goto('/register');
    await expect(page).toHaveURL(/\/login$/);
    await expect(page.getByText(t('errors.registrationClosed'))).toBeVisible();

    const closed = await request.newContext({ baseURL: CLOSED_API_ORIGIN });
    try {
      const answers = [];
      for (const email of [uniqueEmail('closed'), admin.email]) {
        const response = await closed.post('/api/auth/register', {
          data: {
            fullName: 'Closed',
            email,
            password: newPassword(),
            role: 'User',
            language: 'pt',
          },
        });
        expect(response.status()).toBe(403);
        answers.push(stripTrace((await response.json()) as Record<string, unknown>));
      }
      expect(answers[0]['code']).toBe('registration_closed');
      expect(answers[1]).toEqual(answers[0]);
    } finally {
      await closed.dispose();
    }
  });

  test('the open instance keeps the link and the screen', async ({ page }) => {
    await page.goto('/login');
    await expect(page.getByTestId('register-link')).toBeVisible();

    await page.getByRole('link', { name: t('auth.login.createAccount') }).click();
    await expect(page).toHaveURL(/\/register$/);
    await expect(page.getByLabel(t('auth.register.email'))).toBeVisible();
  });
});
