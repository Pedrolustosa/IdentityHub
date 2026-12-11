export type AuditAction = string;

export interface AuditLog {
  id: string;
  occurredAt: string;
  action: AuditAction;
  actorEmail: string | null;
  targetEmail: string | null;
  ipAddress: string | null;
  userAgent: string | null;
  details: string | null;
  succeeded: boolean;
}

export interface AuditFilters {
  search: string;
  action: AuditAction | null;
  succeeded: boolean | null;
  from: string | null;
  to: string | null;
  page: number;
  pageSize: number;
}
