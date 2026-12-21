import { AccessRequest } from '../../../core/models/access-request.models';
import { buildAccessRequest, buildPage } from '../../../../testing/fixtures';
import { useTestEnvironment } from '../../../../testing/test-base';
import {
  buttons,
  clickButton,
  expectNoRequest,
  expectRequest,
  failWith,
  fill,
  query,
  render,
  respond,
  setupComponentTest,
  signInWith,
  submit,
  textOf,
} from '../../../../testing/test-utils';
import { AccessReviewComponent } from './review.component';

const BASE = '/api/access-requests';
const LIST = `${BASE}?page=1&pageSize=10&status=Pending`;
const DIALOG = '[role="dialog"]';
const APPROVE = 'accessRequests.review.approve';
const DENY = 'accessRequests.review.deny';
const REVOKE = 'accessRequests.review.revoke';

describe('AccessReviewComponent', () => {
  useTestEnvironment();

  function setup(request: AccessRequest, permissions = ['access.review']) {
    vi.useFakeTimers({ now: new Date('2030-01-01T01:00:00Z'), toFake: ['Date'] });
    const context = setupComponentTest();
    signInWith(permissions);
    const fixture = render(AccessReviewComponent);
    respond(fixture, 'GET', LIST, buildPage([request]));
    return { ...context, fixture };
  }

  function reload(fixture: ReturnType<typeof setup>['fixture']): void {
    respond(fixture, 'GET', LIST, buildPage([]));
    respond(fixture, 'GET', `${BASE}/pending-count`, { count: 0 });
  }

  it('ownRequest_OffersNoDecision', () => {
    const { fixture } = setup(buildAccessRequest({ requesterId: 'user-1' }));

    expect(textOf(fixture)).toContain('accessRequests.review.own');
    expect(buttons(fixture, APPROVE)).toHaveLength(0);
    expect(buttons(fixture, DENY)).toHaveLength(0);
  });

  it('ownActiveGrant_OffersNoRevocation', () => {
    const grant = {
      status: 'Approved',
      isActive: true,
      grantExpiresAt: '2030-01-01T02:00:00Z',
    } as const;

    expect(
      buttons(setup(buildAccessRequest({ ...grant, requesterId: 'user-1' })).fixture, REVOKE),
    ).toHaveLength(0);
  });

  it('approve_SendsTheChosenHoursAfterTheDialog', () => {
    const { fixture, toastr } = setup(buildAccessRequest());
    clickButton(fixture, APPROVE);
    expectNoRequest(`${BASE}/request-1/approve`);
    fill(fixture, { hours: '2' });
    submit(fixture);

    const request = expectRequest('POST', `${BASE}/request-1/approve`);
    expect(request.request.body).toEqual({ hours: 2, note: null });
    request.flush(buildAccessRequest({ status: 'Approved' }));
    reload(fixture);

    expect(toastr.success.mock.calls[0][0]).toBe('toast.accessApproved');
    expect(query(fixture, DIALOG)).toBeNull();
  });

  it('approve_WithMoreHoursThanRequested_IsRejected', () => {
    const { fixture } = setup(buildAccessRequest({ requestedHours: 4 }));
    clickButton(fixture, APPROVE);
    fill(fixture, { hours: '5' });

    submit(fixture);

    expect(textOf(fixture)).toContain('accessRequests.form.errors.hoursRange');
    expectNoRequest(`${BASE}/request-1/approve`);
  });

  it('approve_WithoutPermanentPossession_ShowsTheSpecificMessageAndKeepsTheDialog', () => {
    const { fixture, toastr } = setup(buildAccessRequest());
    clickButton(fixture, APPROVE);
    submit(fixture);

    failWith(expectRequest('POST', `${BASE}/request-1/approve`), 403, {
      code: 'privilege_escalation',
    });
    fixture.detectChanges();

    expect(toastr.error.mock.calls[0][0]).toBe('accessRequests.approve.permanentOnly');
    expect(query(fixture, DIALOG)).not.toBeNull();
  });

  it('deny_RequiresANote', () => {
    const { fixture } = setup(buildAccessRequest());
    clickButton(fixture, DENY);
    submit(fixture);
    expect(textOf(fixture)).toContain('accessRequests.deny.noteError');
    expectNoRequest(`${BASE}/request-1/deny`);

    fill(fixture, { note: 'Not needed' });
    submit(fixture);
    const request = expectRequest('POST', `${BASE}/request-1/deny`);
    expect(request.request.body).toEqual({ note: 'Not needed' });
    request.flush(buildAccessRequest({ status: 'Denied' }));
    reload(fixture);
  });

  it('deny_WhenTheServerRejects_ShowsTheErrorAndKeepsTheDialog', () => {
    const { fixture, toastr } = setup(buildAccessRequest());
    clickButton(fixture, DENY);
    fill(fixture, { note: 'Not needed' });
    submit(fixture);

    failWith(expectRequest('POST', `${BASE}/request-1/deny`), 403, {
      code: 'insufficient_privileges',
    });

    expect(toastr.error).toHaveBeenCalledOnce();
    expect(query(fixture, DIALOG)).not.toBeNull();
  });

  it('revoke_HappensOnlyAfterConfirmation', () => {
    const { fixture } = setup(
      buildAccessRequest({
        status: 'Approved',
        isActive: true,
        grantExpiresAt: '2030-01-01T02:00:00Z',
      }),
    );

    clickButton(fixture, REVOKE);
    expectNoRequest(`${BASE}/request-1/revoke`);
    clickButton(fixture, REVOKE, DIALOG);
    const request = expectRequest('POST', `${BASE}/request-1/revoke`);
    request.flush(buildAccessRequest({ status: 'Revoked' }));
    reload(fixture);

    expect(request.request.body).toEqual({ note: null });
    expect(query(fixture, DIALOG)).toBeNull();
  });

  it('withoutReviewPermission_LeavesThePage', () => {
    const { navigation } = setup(buildAccessRequest(), []);

    expect(navigation.navigate).toHaveBeenCalledWith(['/profile']);
  });
});
