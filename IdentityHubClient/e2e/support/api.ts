import { type APIRequestContext, type APIResponse, expect, request } from '@playwright/test';
import { randomBytes } from 'node:crypto';
import { runInfo } from './run';

export interface SessionUser {
  readonly id: string;
  readonly email: string;
  readonly fullName: string;
  readonly roles: readonly string[];
}

export interface AuthTokens {
  readonly accessToken: string;
  readonly refreshToken: string;
  readonly user: SessionUser;
  readonly mustChangePassword: boolean;
}

export interface TestUser {
  readonly id: string;
  readonly email: string;
  readonly fullName: string;
  password: string;
}

export interface TestRole {
  readonly id: string;
  readonly name: string;
}

export interface AuditEntry {
  readonly action: string;
  readonly succeeded: boolean;
  readonly actorEmail?: string | null;
  readonly targetEmail?: string | null;
  readonly details?: string | null;
}

export function uniqueName(label: string): string {
  return `e2e-${label}-${Date.now().toString(36)}${randomBytes(3).toString('hex')}`;
}

export function uniqueEmail(label: string): string {
  return `${uniqueName(label)}@example.test`;
}

export function newPassword(): string {
  return `Aa1!${randomBytes(12).toString('hex')}`;
}

export function bearer(token: string): Record<string, string> {
  return { Authorization: `Bearer ${token}` };
}

async function expectStatus(
  response: APIResponse,
  expected: number,
  action: string,
): Promise<void> {
  expect(response.status(), `${action} should answer ${expected}`).toBe(expected);
}

export class Api {
  private constructor(readonly http: APIRequestContext) {}

  static async create(): Promise<Api> {
    return new Api(await request.newContext({ baseURL: runInfo().apiUrl }));
  }

  dispose(): Promise<void> {
    return this.http.dispose();
  }

  async login(email: string, password: string): Promise<AuthTokens> {
    const response = await this.http.post('/api/auth/login', { data: { email, password } });
    await expectStatus(response, 200, 'login');
    const body = (await response.json()) as { auth?: AuthTokens };
    expect(body.auth, 'login should return a session').toBeTruthy();
    return body.auth!;
  }

  loginAdmin(): Promise<AuthTokens> {
    const { admin } = runInfo();
    return this.login(admin.email, admin.password);
  }

  async register(label = 'user'): Promise<TestUser> {
    const user = {
      email: uniqueEmail(label),
      fullName: uniqueName(label),
      password: newPassword(),
    };
    const response = await this.http.post('/api/auth/register', {
      data: { ...user, role: 'User', language: 'pt' },
    });
    await expectStatus(response, 201, 'register');
    const created = (await response.json()) as { id: string };
    return { ...user, id: created.id };
  }

  async createRole(
    token: string,
    permissions: readonly string[],
    options: { readonly isRequestable?: boolean; readonly maxGrantHours?: number } = {},
  ): Promise<TestRole> {
    const name = uniqueName('role');
    const created = await this.http.post('/api/roles', {
      headers: bearer(token),
      data: { name, description: 'E2E role', ...options },
    });
    await expectStatus(created, 201, 'create role');
    const role = (await created.json()) as { id: string; name: string };
    const updated = await this.http.put(`/api/roles/${role.id}/permissions`, {
      headers: bearer(token),
      data: { permissions },
    });
    expect(updated.ok(), 'set role permissions should succeed').toBeTruthy();
    return { id: role.id, name: role.name };
  }

  async assignRole(token: string, userId: string, role: string): Promise<void> {
    const response = await this.http.post(`/api/users/${userId}/roles`, {
      headers: bearer(token),
      data: { role },
    });
    await expectStatus(response, 204, 'assign role');
  }

  async setActive(token: string, userId: string, isActive: boolean): Promise<void> {
    const response = await this.http.patch(`/api/users/${userId}/status`, {
      headers: bearer(token),
      data: { isActive },
    });
    await expectStatus(response, 200, 'set user status');
  }

  async findUserId(token: string, email: string): Promise<string> {
    const response = await this.http.get('/api/users', {
      headers: bearer(token),
      params: { search: email, pageSize: 10 },
    });
    await expectStatus(response, 200, 'list users');
    const body = (await response.json()) as { items: { id: string; email: string }[] };
    const user = body.items.find((item) => item.email === email);
    expect(user, 'user should be listed').toBeTruthy();
    return user!.id;
  }

  async auditEntries(token: string, action: string): Promise<AuditEntry[]> {
    const response = await this.http.get('/api/audit-logs', {
      headers: bearer(token),
      params: { action, pageSize: 100 },
    });
    await expectStatus(response, 200, 'list audit logs');
    return ((await response.json()) as { items: AuditEntry[] }).items;
  }
}
