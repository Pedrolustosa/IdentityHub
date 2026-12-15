import { buildAccessRequest } from '../../../../testing/fixtures';
import { AccessRequest } from '../../../core/models/access-request.models';
import { useTestEnvironment } from '../../../../testing/test-base';
import {
  buttons,
  clickButton,
  expectNoRequest,
  expectRequest,
  fill,
  get,
  query,
  render,
  respond,
  setupComponentTest,
  submit,
  textOf,
} from '../../../../testing/test-utils';
import { MyAccessComponent } from './my-access.component';

const CREATE = '/api/access-requests';
const DIALOG = '[role="dialog"]';
const ROLE = {
  id: 'role-1',
  name: 'Support',
  description: null,
  maxGrantHours: 8,
  permissions: ['users.read'],
};
const REASON = 'A fictitious reason';

describe('MyAccessComponent', () => {
  useTestEnvironment();

  function setup(requests: AccessRequest[] = []) {
    const context = setupComponentTest();
    const fixture = render(MyAccessComponent);
    load(fixture, requests);
    return { ...context, fixture };
  }

  function load(
    fixture: ReturnType<typeof render<MyAccessComponent>>,
    requests: AccessRequest[],
  ): void {
    respond(fixture, 'GET', `${CREATE}/requestable-roles`, [ROLE]);
    respond(fixture, 'GET', `${CREATE}/mine`, requests);
  }

  it('submit_WithValidForm_SendsTheRequestAndReloads', () => {
    const { fixture, toastr } = setup();
    fill(fixture, { roleId: 'role-1' });
    fill(fixture, { hours: '4', reason: `  ${REASON} ` });
    submit(fixture);

    const request = expectRequest('POST', CREATE);
    expect(request.request.body).toEqual({ roleId: 'role-1', hours: 4, reason: REASON });
    request.flush(buildAccessRequest());
    load(fixture, [buildAccessRequest()]);

    expect(toastr.success.mock.calls[0][0]).toBe('toast.accessRequested');
    expect(get<HTMLTextAreaElement>(fixture, '[formControlName="reason"]').value).toBe('');
  });

  it.each([
    [
      'more hours than the role allows',
      { hours: '9', reason: REASON },
      'accessRequests.form.errors.hoursRange',
    ],
    ['a short reason', { hours: '4', reason: 'short' }, 'accessRequests.form.errors.reasonLength'],
  ])('submit_With %s_IsRejected', (_case, values, message) => {
    const { fixture } = setup();
    fill(fixture, { roleId: 'role-1' });
    fill(fixture, values);

    submit(fixture);

    expect(textOf(fixture)).toContain(message);
    expectNoRequest(CREATE);
  });

  it('cancel_HappensOnlyAfterConfirmation', () => {
    const { fixture } = setup([buildAccessRequest()]);

    clickButton(fixture, 'accessRequests.mine.cancel');
    expectNoRequest(`${CREATE}/request-1/cancel`);
    clickButton(fixture, 'accessRequests.mine.cancel', DIALOG);
    respond(
      fixture,
      'POST',
      `${CREATE}/request-1/cancel`,
      buildAccessRequest({ status: 'Cancelled' }),
    );
    load(fixture, [buildAccessRequest({ status: 'Cancelled' })]);

    expect(query(fixture, DIALOG)).toBeNull();
    expect(buttons(fixture, 'accessRequests.mine.cancel')).toHaveLength(0);
  });
});
