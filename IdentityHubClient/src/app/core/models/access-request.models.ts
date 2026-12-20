import { Permission, TemporaryGrant } from './role.models';

export type { TemporaryGrant };

export const AccessRequestStatuses = [
  'Pending',
  'Approved',
  'Denied',
  'Cancelled',
  'Expired',
  'Revoked',
] as const;

export type AccessRequestStatus = (typeof AccessRequestStatuses)[number];

export type AccessRequestStatusFilter = AccessRequestStatus | 'Active' | 'History';

export const ACCESS_REQUEST_MIN_HOURS = 1;
export const ACCESS_REQUEST_MAX_HOURS = 72;
export const ACCESS_REQUEST_REASON_MIN = 10;
export const ACCESS_REQUEST_REASON_MAX = 500;
export const ACCESS_REQUEST_NOTE_MIN = 3;
export const ACCESS_REQUEST_NOTE_MAX = 500;

export interface AccessRequest {
  id: string;
  requesterId: string;
  requesterEmail: string;
  roleId: string;
  roleName: string;
  requestedHours: number;
  reason: string;
  status: AccessRequestStatus;
  createdAt: string;
  decidedAt: string | null;
  deciderId: string | null;
  deciderEmail: string | null;
  decisionNote: string | null;
  grantedHours: number | null;
  grantStartsAt: string | null;
  grantExpiresAt: string | null;
  endedAt: string | null;
  isActive: boolean;
  remainingSeconds: number | null;
  permissions: Permission[] | null;
}

export interface RequestableRole {
  id: string;
  name: string;
  description: string | null;
  maxGrantHours: number;
  permissions: Permission[];
}

export interface CreateAccessRequest {
  roleId: string;
  hours: number;
  reason: string;
}

export interface AccessRequestFilters {
  status: AccessRequestStatusFilter | null;
  search: string;
  roleId: string | null;
  page: number;
  pageSize: number;
}

export interface PendingCountResponse {
  count: number;
}
