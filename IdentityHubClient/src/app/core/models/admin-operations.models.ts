export type HealthStatus = 'Healthy' | 'Degraded' | 'Unhealthy';

export interface HealthCheck {
  name: string;
  status: HealthStatus;
  durationMs: number;
  description: string | null;
}

export interface HealthReport {
  status: HealthStatus;
  checkedAtUtc: string;
  checks: HealthCheck[];
}
