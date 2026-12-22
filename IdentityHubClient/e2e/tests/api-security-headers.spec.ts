import { expect, test } from '@playwright/test';
import { runInfo } from '../support/run';

test.describe('API security headers', () => {
  test('every answer carries the hardening headers', async ({ request }) => {
    const response = await request.get(`${runInfo().apiUrl}/health/live`);

    expect(response.status()).toBe(200);
    const headers = response.headers();
    expect(headers['x-content-type-options']).toBe('nosniff');
    expect(headers['referrer-policy']).toBe('no-referrer');
    expect(headers['x-frame-options']).toBe('DENY');
    expect(headers['content-security-policy']).toBe("default-src 'none'; frame-ancestors 'none'");
    expect(headers['permissions-policy']).toContain('camera=()');
    expect(headers['permissions-policy']).toContain('geolocation=()');
    expect(headers['permissions-policy']).toContain('microphone=()');
  });

  test('answers do not reveal the server technology', async ({ request }) => {
    const responses = await Promise.all([
      request.get(`${runInfo().apiUrl}/health/live`),
      request.post(`${runInfo().apiUrl}/api/auth/login`, {
        data: { email: 'e2e-nobody@example.test', password: 'Wrong-password-1' },
      }),
      request.get(`${runInfo().apiUrl}/api/e2e-route-that-does-not-exist`),
    ]);

    expect(responses.map((response) => response.status())).toEqual([200, 401, 404]);
    for (const response of responses) {
      const headers = response.headers();
      expect(headers).not.toHaveProperty('server');
      expect(headers).not.toHaveProperty('x-powered-by');
      expect(headers).not.toHaveProperty('x-aspnet-version');
      expect(headers).not.toHaveProperty('x-aspnetmvc-version');
    }
  });

  test('errors are ProblemDetails with a code and the correlation id', async ({ request }) => {
    const response = await request.post(`${runInfo().apiUrl}/api/auth/login`, {
      data: { email: 'e2e-nobody@example.test', password: 'Wrong-password-1' },
    });

    expect(response.status()).toBe(401);
    expect(response.headers()['content-type']).toContain('application/problem+json');
    const problem = (await response.json()) as { code?: string; correlationId?: string };
    expect(problem.code).toBe('invalid_credentials');
    expect(problem.correlationId).toBeTruthy();
    expect(problem.correlationId).toBe(response.headers()['x-correlation-id']);
  });
});
