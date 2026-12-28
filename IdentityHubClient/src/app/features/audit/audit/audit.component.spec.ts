import { AuditLog } from '../../../core/models/audit.models';
import { useTestEnvironment } from '../../../../testing/test-base';
import {
  clickButton,
  expectScrollRegion,
  render,
  respond,
  setupComponentTest,
  signInWith,
  textOf,
} from '../../../../testing/test-utils';
import { AuditComponent } from './audit.component';

const LIST = '/api/audit-logs?page=1&pageSize=20';
const STATUS = '/api/audit-logs/status';
const HASH = 'abcdef123456'.padEnd(64, '9');

const UNVERIFIED = {
  writeFailures: 0,
  lastWriteFailureAtUtc: null,
  lastWriteFailureEvent: null,
  integrity: { verified: null, lastVerifiedAtUtc: null, firstBrokenSequence: null, reason: null },
};

function log(overrides: Partial<AuditLog> = {}): AuditLog {
  return {
    id: 'log-1',
    occurredAt: '2030-01-01T00:00:00Z',
    action: 'RoleCreated',
    actorEmail: 'ana@example.test',
    targetEmail: null,
    ipAddress: null,
    userAgent: null,
    details: null,
    succeeded: true,
    sequence: 12,
    hash: HASH,
    ...overrides,
  };
}

function page(items: AuditLog[]) {
  return { items, page: 1, pageSize: 20, totalCount: items.length, totalPages: 1 };
}

describe('AuditComponent', () => {
  useTestEnvironment();

  function setup(items: AuditLog[]) {
    setupComponentTest();
    signInWith(['audit.read', 'audit.verify']);
    const fixture = render(AuditComponent);
    respond(fixture, 'GET', '/api/audit-logs/actions', []);
    respond(fixture, 'GET', STATUS, UNVERIFIED);
    respond(fixture, 'GET', LIST, page(items));
    return fixture;
  }

  it('details_OfASealedRecord_ShowTheSequenceAndTheShortHash', () => {
    const fixture = setup([log()]);

    expect(textOf(fixture)).toContain('#12');
    expect(textOf(fixture)).toContain('abcdef123456');
    expect((fixture.nativeElement as HTMLElement).innerHTML).not.toContain('abcdef1234569');
  });

  it('searchField_ExplainsTheDefaultWindow', () => {
    const fixture = setup([]);
    const element = fixture.nativeElement as HTMLElement;
    const hint = element.querySelector('#audit-search-hint');

    expect(hint?.textContent).toContain('audit.filters.searchHint');
    expect(element.querySelector('#audit-search')?.getAttribute('aria-describedby')).toBe(
      'audit-search-hint',
    );
  });

  it('table_CanBeScrolledWithTheKeyboard', () => {
    expectScrollRegion(setup([log()]), 'audit.table');
  });

  it('details_OfAnUnsealedRecord_OmitTheHash', () => {
    const fixture = setup([log({ sequence: null, hash: null })]);

    expect(textOf(fixture)).toContain('ana@example.test');
    expect(textOf(fixture)).not.toContain('audit.integrity.hash');
  });

  it('verify_Finished_ReloadsTheList', () => {
    const fixture = setup([log()]);

    clickButton(fixture, 'audit.verify.action');
    respond(fixture, 'POST', '/api/audit-logs/verify', {
      verified: true,
      checked: 1,
      firstBrokenSequence: null,
      reason: null,
    });
    respond(fixture, 'GET', STATUS, UNVERIFIED);
    respond(fixture, 'GET', LIST, page([log(), log({ id: 'log-2', sequence: 13 })]));

    expect(textOf(fixture)).toContain('#13');
  });
});
