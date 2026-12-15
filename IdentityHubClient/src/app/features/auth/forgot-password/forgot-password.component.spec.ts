import { useTestEnvironment } from '../../../../testing/test-base';
import {
  expectNoRequest,
  expectRequest,
  failWith,
  fill,
  query,
  render,
  respond,
  setupComponentTest,
  submit,
  textOf,
} from '../../../../testing/test-utils';
import { ForgotPasswordComponent } from './forgot-password.component';

const ENDPOINT = '/api/auth/forgot-password';

describe('ForgotPasswordComponent', () => {
  useTestEnvironment();

  function setup() {
    const context = setupComponentTest();
    return { ...context, fixture: render(ForgotPasswordComponent) };
  }

  it('submit_WithInvalidEmail_DoesNotCallTheApi', () => {
    const { fixture } = setup();
    fill(fixture, { email: 'not-an-email' });

    submit(fixture);

    expect(textOf(fixture)).toContain('validation.emailInvalid');
    expectNoRequest(ENDPOINT);
  });

  it('success_ShowsTheNeutralMessageWithoutRevealingTheEmail', () => {
    const { fixture, toastr } = setup();
    fill(fixture, { email: 'ana@example.test' });
    submit(fixture);

    respond(fixture, 'POST', ENDPOINT, { message: 'server text' });

    expect(textOf(fixture)).toContain('auth.forgot.sent');
    expect(textOf(fixture)).not.toContain('ana@example.test');
    expect(textOf(fixture)).not.toContain('server text');
    expect(query(fixture, 'form')).toBeNull();
    expect(toastr.error).not.toHaveBeenCalled();
  });

  it('rateLimited_ShowsTheWaitingTimeAndKeepsTheForm', () => {
    const { fixture, toastr } = setup();
    fill(fixture, { email: 'ana@example.test' });
    submit(fixture);

    failWith(expectRequest('POST', ENDPOINT), 429, null, { 'Retry-After': '42' });
    fixture.detectChanges();

    expect(toastr.error.mock.calls[0][0]).toBe('Aguarde 42 segundos');
    expect(query(fixture, 'form')).not.toBeNull();
  });
});
