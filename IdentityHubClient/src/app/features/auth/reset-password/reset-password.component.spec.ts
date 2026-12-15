import { OTHER_PASSWORD, VALID_PASSWORD } from '../../../../testing/fixtures';
import { provideQueryParams, useTestEnvironment } from '../../../../testing/test-base';
import {
  expectNoRequest,
  expectRequest,
  failWith,
  fill,
  query,
  render,
  setupComponentTest,
  submit,
  textOf,
} from '../../../../testing/test-utils';
import { ResetPasswordComponent } from './reset-password.component';

const ENDPOINT = '/api/auth/reset-password';
const LINK = { email: 'ana@example.test', token: 'fake-reset' };
const FORM = { newPassword: VALID_PASSWORD, confirmPassword: VALID_PASSWORD };

describe('ResetPasswordComponent', () => {
  useTestEnvironment();

  function setup(params: Record<string, string> = LINK) {
    const context = setupComponentTest(provideQueryParams(params));
    return { ...context, fixture: render(ResetPasswordComponent) };
  }

  it.each([
    ['token', { email: LINK.email }],
    ['email', { token: LINK.token }],
  ])('open_WithoutThe %s_ShowsTheInvalidLinkInsteadOfTheForm', (_missing, params) => {
    const { fixture } = setup(params as Record<string, string>);

    expect(textOf(fixture)).toContain('auth.reset.invalidLink');
    expect(query(fixture, 'form')).toBeNull();
    expect(query(fixture, 'a[routerLink="/forgot-password"]')).not.toBeNull();
  });

  it.each([
    ['weak', { newPassword: 'weak', confirmPassword: 'weak' }, 'validation.passwordWeak'],
    ['mismatched', { confirmPassword: OTHER_PASSWORD }, 'validation.passwordMismatch'],
  ])('submit_With %s password_IsRejected', (_case, override, message) => {
    const { fixture } = setup();
    fill(fixture, { ...FORM, ...override });

    submit(fixture);

    expect(textOf(fixture)).toContain(message);
    expectNoRequest(ENDPOINT);
  });

  it('success_SendsTheLinkDataAndGoesToLogin', () => {
    const { fixture, navigation } = setup();
    fill(fixture, FORM);
    submit(fixture);

    const request = expectRequest('POST', ENDPOINT);
    expect(request.request.body).toEqual({ ...LINK, newPassword: VALID_PASSWORD });
    request.flush({ message: 'ok' });

    expect(navigation.navigate).toHaveBeenCalledExactlyOnceWith(['/login'], {
      queryParams: { passwordReset: 1 },
    });
  });

  it('failure_ShowsTheErrorOnThePage', () => {
    const { fixture, navigation } = setup();
    fill(fixture, FORM);
    submit(fixture);

    failWith(expectRequest('POST', ENDPOINT), 404);
    fixture.detectChanges();

    expect(textOf(fixture)).toContain('Não encontrado');
    expect(navigation.navigate).not.toHaveBeenCalled();
  });
});
