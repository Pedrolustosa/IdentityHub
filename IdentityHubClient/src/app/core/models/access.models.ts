import { Permission, TemporaryGrant } from './role.models';

export interface EffectivePermission {
  permission: Permission;
  sources: string[];
  implicit: boolean;
  temporarySources?: TemporaryGrant[] | null;
}

export interface EffectiveAccess {
  userId: string;
  fullName: string;
  email: string;
  isActive: boolean;
  isAdmin: boolean;
  roles: string[];
  permissions: EffectivePermission[];
  temporaryGrants?: TemporaryGrant[] | null;
}

export type AccessDecision = 'granted' | 'denied_no_role' | 'denied_account_deactivated';

export interface CheckAccessRequest {
  userId: string;
  permission: Permission;
}

export interface AccessTraceStep {
  role: string;
  grants: boolean;
  temporary?: boolean;
  expiresAt?: string | null;
}

export interface CheckAccessResponse {
  allowed: boolean;
  decision: AccessDecision;
  trace: AccessTraceStep[];
  grantableBy: string[];
}

export type PermissionAccessSourceType = 'Role' | 'Temporary';

export interface PermissionAccessSource {
  type: PermissionAccessSourceType;
  roleName: string | null;
  requestId: string | null;
  expiresAt: string | null;
}

export interface PermissionHolder {
  userId: string;
  fullName: string;
  email: string;
  viaRoles: string[];
  isActive: boolean;
  sources: PermissionAccessSource[];
}

export const ScenarioChangeTypes = [
  'AssignRole',
  'RemoveRole',
  'GrantPermission',
  'RevokePermission',
  'DeleteRole',
  'DeactivateUser',
] as const;

export type ScenarioChangeType = (typeof ScenarioChangeTypes)[number];

export const MaxScenarioChanges = 20;

export type ScenarioChange =
  | { type: 'AssignRole'; userId: string; roleName: string }
  | { type: 'RemoveRole'; userId: string; roleName: string }
  | { type: 'GrantPermission'; roleName: string; permission: Permission }
  | { type: 'RevokePermission'; roleName: string; permission: Permission }
  | { type: 'DeleteRole'; roleName: string }
  | { type: 'DeactivateUser'; userId: string };

export interface SimulateRequest {
  changes: ScenarioChange[];
}

export type ScenarioChangeStatus = 'Applied' | 'Rejected';

export interface ScenarioChangeResult {
  type: ScenarioChangeType;
  userId: string | null;
  roleName: string | null;
  permission: Permission | null;
  status: ScenarioChangeStatus;
  code: string | null;
}

export interface SimulationSummary {
  affectedUsers: number;
  usersGainingAccess: number;
  usersLosingAccess: number;
  rejectedChanges: number;
}

export interface AffectedUser {
  userId: string;
  fullName: string;
  email: string;
  rolesBefore: string[];
  rolesAfter: string[];
  gained: Permission[];
  lost: Permission[];
}

export type RiskSeverity = 'critical' | 'warning' | 'info';

export interface AccessRisk {
  code: string;
  severity: RiskSeverity;
  subjects: string[];
}

export interface SimulationResponse {
  changes: ScenarioChangeResult[];
  summary: SimulationSummary;
  affectedUsers: AffectedUser[];
  truncatedCount: number;
  risks: AccessRisk[];
}

export type ExplainRequest =
  | { language: 'pt' | 'en'; check: CheckAccessRequest }
  | { language: 'pt' | 'en'; simulate: SimulateRequest };

export interface ExplainResponse {
  explanation: string;
}

export interface PickedUser {
  id: string;
  fullName: string;
  email: string;
}
