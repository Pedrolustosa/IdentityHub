export const PermissionNames = {
  UsersRead: 'users.read',
  UsersManage: 'users.manage',
  RolesRead: 'roles.read',
  RolesManage: 'roles.manage',
  AuditRead: 'audit.read',
  DashboardRead: 'dashboard.read',
  AssistantUse: 'assistant.use',
  OidcClientsRead: 'oidc.clients.read',
  OidcClientsManage: 'oidc.clients.manage',
  AccessSimulate: 'access.simulate',
} as const;

export type Permission = string;

export interface Role {
  id: string;
  name: string;
  description: string | null;
  isSystem: boolean;
  userCount: number;
  permissions: Permission[];
}

export interface PermissionGroup {
  resource: string;
  permissions: Permission[];
}

export interface PermissionsResponse {
  isAdmin: boolean;
  permissions: Permission[];
}

export interface RoleFormRequest {
  name: string;
  description: string | null;
}
