import { AuthResponse, User } from '../app/core/models/auth.models';
import { AccessRequest } from '../app/core/models/access-request.models';
import { PagedResponse } from '../app/core/models/user-admin.models';
import { createFakeJwt } from './fake-jwt';

export const VALID_PASSWORD = 'Fake-Pass-1';
export const OTHER_PASSWORD = 'Other-Fake-2';

export function buildUser(overrides: Partial<User> = {}): User {
  return {
    id: 'user-1',
    fullName: 'Ana Teste',
    email: 'ana@example.test',
    phoneNumber: null,
    roles: ['User'],
    twoFactorEnabled: false,
    hasAvatar: false,
    avatarVersion: null,
    ...overrides,
  };
}

export function buildAuthResponse(overrides: Partial<AuthResponse> = {}): AuthResponse {
  return {
    accessToken: createFakeJwt({ sub: 'user-1' }),
    refreshToken: 'fake-refresh',
    expiresAt: '2030-01-01T00:15:00Z',
    user: buildUser(),
    mustChangePassword: false,
    ...overrides,
  };
}

export function buildAccessRequest(overrides: Partial<AccessRequest> = {}): AccessRequest {
  return {
    id: 'request-1',
    requesterId: 'user-2',
    requesterEmail: 'bruno@example.test',
    roleId: 'role-1',
    roleName: 'Support',
    requestedHours: 4,
    reason: 'Investigating a fictitious ticket',
    status: 'Pending',
    createdAt: '2030-01-01T00:00:00Z',
    decidedAt: null,
    deciderId: null,
    deciderEmail: null,
    decisionNote: null,
    grantedHours: null,
    grantStartsAt: null,
    grantExpiresAt: null,
    endedAt: null,
    isActive: false,
    remainingSeconds: null,
    permissions: [],
    ...overrides,
  };
}

export function buildPage<T>(items: T[]): PagedResponse<T> {
  return { items, page: 1, pageSize: 10, totalCount: items.length, totalPages: 1 };
}
