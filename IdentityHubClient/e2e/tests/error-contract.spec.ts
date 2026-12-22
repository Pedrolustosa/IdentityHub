import { APIResponse, expect, test } from '@playwright/test';
import { runInfo } from '../support/run';

interface Problem {
  status?: number;
  code?: string;
  correlationId?: string;
  traceId?: string;
}

async function expectProblem(
  response: APIResponse,
  status: number,
  code: string,
): Promise<Problem> {
  expect(response.status()).toBe(status);
  expect(response.headers()['content-type']).toContain('application/problem+json');
  const problem = (await response.json()) as Problem;
  expect(problem.status).toBe(status);
  expect(problem.code).toBe(code);
  expect(problem.correlationId).toBeTruthy();
  expect(problem.correlationId).toBe(response.headers()['x-correlation-id']);
  return problem;
}

function stable(problem: Problem): Problem {
  const { correlationId: _correlationId, traceId: _traceId, ...rest } = problem;
  return rest;
}

test.describe('Error contract', () => {
  test('401 has the same ProblemDetails for every cause and keeps WWW-Authenticate', async ({
    request,
  }) => {
    const url = `${runInfo().apiUrl}/api/users/me`;
    const responses = [
      await request.get(url),
      await request.get(url, { headers: { Authorization: 'Bearer e2e-not-a-token' } }),
      await request.get(url, { headers: { 'X-Api-Key': `ihk_${'0'.repeat(32)}` } }),
    ];

    const problems = [];
    for (const response of responses) {
      problems.push(stable(await expectProblem(response, 401, 'authentication_required')));
    }

    expect(problems[1]).toEqual(problems[0]);
    expect(problems[2]).toEqual(problems[0]);
    expect(responses[0].headers()['www-authenticate']).toBe('Bearer');
    expect(responses[1].headers()['www-authenticate']).toBe('Bearer error="invalid_token"');
    expect(responses[2].headers()).not.toHaveProperty('www-authenticate');
  });

  test('404 of an unknown route has a code', async ({ request }) => {
    await expectProblem(
      await request.get(`${runInfo().apiUrl}/api/e2e-route-that-does-not-exist`),
      404,
      'not_found',
    );
  });

  test('409 of a repeated registration has the generic code', async ({ request }) => {
    const data = {
      fullName: 'E2E Error Contract',
      email: `e2e-error-contract-${Date.now()}@example.test`,
      password: 'E2e-Error-Contract-1',
      role: 'User',
    };

    const created = await request.post(`${runInfo().apiUrl}/api/auth/register`, { data });
    expect(created.status()).toBe(201);

    await expectProblem(
      await request.post(`${runInfo().apiUrl}/api/auth/register`, { data }),
      409,
      'registration_conflict',
    );
  });
});
