export const PermissionNames = {
  UsersRead: 'users.read',
  UsersManage: 'users.manage',
  RolesRead: 'roles.read',
  RolesManage: 'roles.manage',
  AuditRead: 'audit.read',
  AuditVerify: 'audit.verify',
  DashboardRead: 'dashboard.read',
  AssistantUse: 'assistant.use',
  OidcClientsRead: 'oidc.clients.read',
  OidcClientsManage: 'oidc.clients.manage',
  AccessSimulate: 'access.simulate',
  AccessReview: 'access.review',
} as const;

export type Permission = string;

export interface Role {
  id: string;
  name: string;
  description: string | null;
  isSystem: boolean;
  userCount: number;
  permissions: Permission[];
  isRequestable: boolean;
  maxGrantHours: number | null;
  canBeRequestable: boolean;
}

export interface PermissionGroup {
  resource: string;
  permissions: Permission[];
}

export interface TemporaryGrant {
  roleName: string;
  expiresAt: string;
}

export interface PermissionsResponse {
  isAdmin: boolean;
  permissions: Permission[];
  temporaryGrants: TemporaryGrant[];
}

export interface RoleFormRequest {
  name: string;
  description: string | null;
  isRequestable: boolean;
  maxGrantHours: number | null;
}
