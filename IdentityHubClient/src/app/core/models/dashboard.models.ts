import { AuditAction } from './audit.models';

export type DashboardPeriod = 7 | 30 | 90;

export const DASHBOARD_PERIODS: readonly DashboardPeriod[] = [7, 30, 90];

export interface DashboardSummary {
  totalUsers: number;
  activeUsers?: number;
  inactiveUsers?: number;
  newUsersInPeriod?: number;
  twoFactorEnabledPercent?: number;
  activeSessions?: number;
  activeApiKeys?: number;
  pendingAccessRequests?: number;
  activeTemporaryGrants?: number;
}

export interface RoleCount {
  role: string;
  count: number;
}

export interface DailyActivity {
  date: string;
  loginSuccess: number;
  loginFailed: number;
  registrations: number;
}

export interface FailedLogin {
  email: string;
  count: number;
}

export interface RecentActivity {
  occurredAt: string;
  action: AuditAction;
  actorEmail: string | null;
  succeeded: boolean;
}

export interface DashboardResponse {
  days: DashboardPeriod;
  generatedAt: string;
  summary: DashboardSummary;
  usersByRole: RoleCount[];
  dailyActivity?: DailyActivity[];
  topFailedLogins?: FailedLogin[];
  recentActivity?: RecentActivity[];
}
