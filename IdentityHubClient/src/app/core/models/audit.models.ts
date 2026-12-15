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
  sequence: number | null;
  hash: string | null;
}

export interface AuditIntegrity {
  verified: boolean | null;
  lastVerifiedAtUtc: string | null;
  firstBrokenSequence: number | null;
  reason: string | null;
}

export interface AuditStatus {
  writeFailures: number;
  lastWriteFailureAtUtc: string | null;
  lastWriteFailureEvent: string | null;
  integrity: AuditIntegrity;
}

export interface AuditVerification {
  verified: boolean;
  checked: number;
  firstBrokenSequence: number | null;
  reason: string | null;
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
