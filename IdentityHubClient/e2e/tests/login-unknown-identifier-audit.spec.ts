import { type BrowserContext } from '@playwright/test';
import { randomBytes } from 'node:crypto';
import { bearer, uniqueName } from '../support/api';
import { t } from '../support/i18n';
import { expect, signInAsAdmin, test } from '../support/fixtures';
import { runInfo } from '../support/run';

const FORWARDED_FOR = 'x-forwarded-for';
const FLOOD_DETAILS = 'security.login_flood_detected';
const AUDIT_LIMIT = 5;

interface AuditRow {
  readonly action: string;
  readonly actorEmail?: string | null;
  readonly ipAddress?: string | null;
  readonly details?: string | null;
}

function randomPrefix(): string {
  const [a, b, c, d] = randomBytes(4);
  return `2001:db8:${((a << 8) | b).toString(16)}:${((c << 8) | d).toString(16)}`;
}

function typedSecret(): string {
  return `typed${randomBytes(6).toString('hex')}`;
}

async function pinOrigin(context: BrowserContext, address: string): Promise<void> {
  const { apiUrl } = runInfo();
  await context.route(
    (url) => url.origin === apiUrl,
    (route) =>
      route.continue({ headers: { ...route.request().headers(), [FORWARDED_FOR]: address } }),
  );
}

test('failed sign-ins with unknown identifiers are audited masked, and only up to the limit per connection', async ({
  page,
  api,
  openContext,
  issues,
}) => {
  issues.allowHttpStatus(401, 'the unknown identifiers are rejected on purpose');
  const prefix = randomPrefix();
  const origin = `${prefix}::1`;
  const domain = `${uniqueName('unknown')}.example.test`;
  const lateDomain = `${uniqueName('late')}.example.test`;
  const secrets: string[] = [];
  const signInFailed = async (identifier: string, expected = 401) => {
    const response = await api.http.post('/api/auth/login', {
      data: { email: identifier, password: 'Wrong-Password-1' },
      headers: { [FORWARDED_FOR]: origin },
    });
    expect(response.status()).toBe(expected);
    expect(await response.text()).not.toContain(identifier);
  };

  const uiSecret = typedSecret();
  secrets.push(uiSecret);
  const attackerContext = await openContext();
  await pinOrigin(attackerContext, origin);
  const attackerPage = await attackerContext.newPage();
  await attackerPage.goto('/login');
  await attackerPage.getByLabel(t('auth.login.email')).fill(`${uiSecret}@${domain}`);
  await attackerPage.getByLabel(t('auth.login.password'), { exact: true }).fill('Wrong-Password-1');
  const [uiResponse] = await Promise.all([
    attackerPage.waitForResponse((item) => new URL(item.url()).pathname === '/api/auth/login'),
    attackerPage.getByRole('button', { name: t('auth.login.submit') }).click(),
  ]);
  expect(uiResponse.status()).toBe(401);

  const withoutAt = `Pw ${typedSecret()}`;
  const notAnEmail = `Pw ${typedSecret()}@2024!`;
  secrets.push(withoutAt, notAnEmail);
  await signInFailed(withoutAt, 400);
  await signInFailed(notAnEmail);

  for (let attempt = 0; attempt < AUDIT_LIMIT - 2; attempt++) {
    const secret = typedSecret();
    secrets.push(secret);
    await signInFailed(`${secret}@${domain}`);
  }

  for (let attempt = 0; attempt < 3; attempt++) {
    const secret = typedSecret();
    secrets.push(secret);
    await signInFailed(`${secret}@${lateDomain}`);
  }

  const admin = await api.loginAdmin();
  const search = async (term: string): Promise<{ body: string; items: AuditRow[] }> => {
    const response = await api.http.get('/api/audit-logs', {
      headers: bearer(admin.accessToken),
      params: { search: term, pageSize: 100 },
    });
    expect(response.status()).toBe(200);
    const body = await response.text();
    return { body, items: (JSON.parse(body) as { items: AuditRow[] }).items };
  };

  const recorded = await search(domain);
  expect(recorded.items.map((item) => item.action)).toEqual(
    Array(AUDIT_LIMIT - 1).fill('LoginFailed'),
  );
  for (const item of recorded.items) {
    expect(item.actorEmail).toMatch(new RegExp(`^t\\*\\*\\*@${domain.replaceAll('.', '\\.')}$`));
  }
  expect((await search(lateDomain)).items).toEqual([]);

  const blocked = await api.http.get('/api/audit-logs', {
    headers: bearer(admin.accessToken),
    params: { action: 'LoginBlocked', pageSize: 100 },
  });
  const blockedBody = await blocked.text();
  const floods = (JSON.parse(blockedBody) as { items: AuditRow[] }).items.filter(
    (item) => item.details === FLOOD_DETAILS && item.ipAddress?.startsWith(`${prefix}:`),
  );
  expect(floods).toHaveLength(1);
  expect(floods[0].actorEmail ?? null).toBeNull();

  for (const secret of secrets) {
    expect(recorded.body).not.toContain(secret);
    expect(blockedBody).not.toContain(secret);
  }

  await signInAsAdmin(page);
  await page.goto('/audit');
  await page.getByLabel(t('audit.filters.search')).fill(domain);
  await expect(
    page.getByRole('row').filter({ hasText: t('audit.actions.LoginFailed') }),
  ).toHaveCount(AUDIT_LIMIT - 1);
  await expect(page.getByText(`t***@${domain}`).first()).toBeVisible();
  const screen = await page.locator('body').innerText();
  for (const secret of secrets) {
    expect(screen).not.toContain(secret);
  }

  await page.getByLabel(t('audit.filters.search')).fill(lateDomain);
  await expect(
    page.getByRole('row').filter({ hasText: t('audit.actions.LoginFailed') }),
  ).toHaveCount(0);
});
