import { HealthReport, HealthStatus } from '../../../core/models/admin-operations.models';
import { useTestEnvironment } from '../../../../testing/test-base';
import {
  clickButton,
  expectRequest,
  failWith,
  get,
  render,
  respond,
  setupComponentTest,
  textOf,
} from '../../../../testing/test-utils';
import { HealthCardComponent } from './health-card.component';

const HEALTH = '/api/admin/health';

function report(status: HealthStatus): HealthReport {
  return {
    status,
    checkedAtUtc: '2030-01-01T00:00:00Z',
    checks: [{ name: 'backup', status, durationMs: 1, description: null }],
  };
}

describe('HealthCardComponent', () => {
  useTestEnvironment();

  it.each(['Healthy', 'Degraded', 'Unhealthy'] as const)('report_%s_ShowsTheState', (status) => {
    setupComponentTest();
    const fixture = render(HealthCardComponent);
    respond(fixture, 'GET', HEALTH, report(status));

    expect(get(fixture, '[data-status]').dataset['status']).toBe(status);
    expect(textOf(fixture)).toContain('adminHealth.checks.backup');
  });

  it('refresh_AfterAFailure_LoadsAgain', () => {
    setupComponentTest();
    const fixture = render(HealthCardComponent);
    failWith(expectRequest('GET', HEALTH), 403);
    fixture.detectChanges();
    expect(textOf(fixture)).toContain('Sem permissão');

    clickButton(fixture, 'adminHealth.refresh');
    respond(fixture, 'GET', HEALTH, report('Healthy'));

    expect(textOf(fixture)).toContain('adminHealth.status.Healthy');
  });
});
