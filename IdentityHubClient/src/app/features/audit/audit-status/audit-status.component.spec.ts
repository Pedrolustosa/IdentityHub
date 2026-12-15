import { ComponentFixture } from '@angular/core/testing';
import { AuditIntegrity, AuditStatus } from '../../../core/models/audit.models';
import { useTestEnvironment } from '../../../../testing/test-base';
import {
  buttons,
  clickButton,
  expectRequest,
  failWith,
  get,
  query,
  render,
  respond,
  setupComponentTest,
  signInWith,
  textOf,
} from '../../../../testing/test-utils';
import { AuditStatusComponent } from './audit-status.component';

const STATUS = '/api/audit-logs/status';
const VERIFY = '/api/audit-logs/verify';
const VERIFIED_AT = '2030-01-02T12:00:00Z';
const FAILED_AT = '2031-05-06T12:00:00Z';

function auditStatus(
  integrity: Partial<AuditIntegrity> = {},
  overrides: Partial<AuditStatus> = {},
): AuditStatus {
  return {
    writeFailures: 0,
    lastWriteFailureAtUtc: null,
    lastWriteFailureEvent: null,
    integrity: {
      verified: true,
      lastVerifiedAtUtc: VERIFIED_AT,
      firstBrokenSequence: null,
      reason: null,
      ...integrity,
    },
    ...overrides,
  };
}

function stateOf(fixture: ComponentFixture<unknown>): string | undefined {
  return get(fixture, 'section').dataset['state'];
}

describe('AuditStatusComponent', () => {
  useTestEnvironment();

  function setup(status: AuditStatus, permissions: string[] = ['audit.read', 'audit.verify']) {
    const context = setupComponentTest();
    signInWith(permissions);
    const fixture = render(AuditStatusComponent);
    respond(fixture, 'GET', STATUS, status);
    return { ...context, fixture };
  }

  it('status_Verified_ShowsTheVerificationDate', () => {
    const { fixture } = setup(auditStatus());

    expect(stateOf(fixture)).toBe('verified');
    expect(textOf(fixture)).toMatch(/Íntegra em .*2030/);
    expect(get(fixture, 'section').className).toContain('emerald');
  });

  it('status_WithWriteFailures_ShowsTheCountAndTheLastDate', () => {
    const { fixture } = setup(
      auditStatus({}, { writeFailures: 3, lastWriteFailureAtUtc: FAILED_AT }),
    );

    expect(stateOf(fixture)).toBe('warning');
    expect(textOf(fixture)).toContain('Falhas: 3');
    expect(textOf(fixture)).toMatch(/Última falha: .*2031/);
    expect(get(fixture, 'section').className).toContain('amber');
  });

  it.each([
    ['hash_mismatch', 'hash_mismatch'],
    ['previous_hash_mismatch', 'previous_hash_mismatch'],
    ['sequence_gap', 'sequence_gap'],
    ['unknown_key', 'unknown_key'],
    ['never_seen', 'unknown'],
  ])('status_BrokenBy %s_ShowsTheRecordAndTheReason', (reason, key) => {
    const { fixture } = setup(
      auditStatus({ verified: false, firstBrokenSequence: 42, reason }, { writeFailures: 1 }),
    );

    expect(stateOf(fixture)).toBe('broken');
    expect(textOf(fixture)).toContain('Registro 42');
    expect(textOf(fixture)).toContain(`Motivo: audit.integrity.reason.${key}`);
    expect(textOf(fixture)).toContain('Falhas: 1');
    expect(get(fixture, 'section').className).toContain('red');
  });

  it('status_NeverVerified_IsNeutral', () => {
    const { fixture } = setup(auditStatus({ verified: null, lastVerifiedAtUtc: null }));

    expect(stateOf(fixture)).toBe('unverified');
    expect(textOf(fixture)).toContain('audit.status.unverified');
  });

  it('status_LoadFailure_CanBeRetried', () => {
    setupComponentTest();
    signInWith(['audit.read']);
    const fixture = render(AuditStatusComponent);
    failWith(expectRequest('GET', STATUS), 500);
    fixture.detectChanges();

    expect(textOf(fixture)).toContain('Erro genérico');
    expect(stateOf(fixture)).toBeUndefined();

    clickButton(fixture, 'audit.status.retry');
    respond(fixture, 'GET', STATUS, auditStatus());

    expect(stateOf(fixture)).toBe('verified');
    expect(textOf(fixture)).not.toContain('Erro genérico');
  });

  it('verify_WithoutPermission_HidesTheButton', () => {
    const { fixture } = setup(auditStatus(), ['audit.read']);

    expect(query(fixture, 'button')).toBeNull();
  });

  it('verify_Success_ReloadsTheStatusAndNotifiesTheParent', () => {
    const { fixture, toastr } = setup(auditStatus({ verified: null, lastVerifiedAtUtc: null }));
    const verified = vi.fn();
    fixture.componentInstance.verified.subscribe(verified);

    clickButton(fixture, 'audit.verify.action');
    const [button] = buttons(fixture, 'audit.verify.loading');
    expect(button.disabled).toBe(true);

    respond(fixture, 'POST', VERIFY, {
      verified: true,
      checked: 5,
      firstBrokenSequence: null,
      reason: null,
    });
    respond(fixture, 'GET', STATUS, auditStatus());

    expect(stateOf(fixture)).toBe('verified');
    expect(toastr.success).toHaveBeenCalledOnce();
    expect(verified).toHaveBeenCalledOnce();
    expect(buttons(fixture, 'audit.verify.action')[0].disabled).toBe(false);
  });

  it('verify_BrokenChain_ShowsAnErrorAndTheBrokenState', () => {
    const { fixture, toastr } = setup(auditStatus());
    const broken = { verified: false, firstBrokenSequence: 7, reason: 'hash_mismatch' };

    clickButton(fixture, 'audit.verify.action');
    respond(fixture, 'POST', VERIFY, { ...broken, checked: 6 });
    respond(fixture, 'GET', STATUS, auditStatus(broken));

    expect(toastr.error).toHaveBeenCalledOnce();
    expect(toastr.success).not.toHaveBeenCalled();
    expect(stateOf(fixture)).toBe('broken');
  });

  it('verify_RateLimited_ShowsTheWaitAndKeepsTheStatus', () => {
    const { fixture, toastr } = setup(auditStatus());

    clickButton(fixture, 'audit.verify.action');
    failWith(expectRequest('POST', VERIFY), 429, null, { 'Retry-After': '30' });
    fixture.detectChanges();

    expect(toastr.error.mock.calls[0][0]).toBe('Aguarde 30 segundos');
    expect(stateOf(fixture)).toBe('verified');
    expect(buttons(fixture, 'audit.verify.action')[0].disabled).toBe(false);
  });
});
