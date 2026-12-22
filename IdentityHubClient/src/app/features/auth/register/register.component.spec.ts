import { OTHER_PASSWORD, VALID_PASSWORD, buildUser } from '../../../../testing/fixtures';
import { useTestEnvironment } from '../../../../testing/test-base';
import {
  expectNoRequest,
  expectRequest,
  failWith,
  fill,
  get,
  query,
  render,
  respond,
  setupComponentTest,
  submit,
  textOf,
} from '../../../../testing/test-utils';
import { RegisterComponent } from './register.component';

const FORM = {
  fullName: 'Ana Teste',
  email: 'ana@example.test',
  phoneNumber: '',
  password: VALID_PASSWORD,
  confirmPassword: VALID_PASSWORD,
};

describe('RegisterComponent', () => {
  useTestEnvironment();

  function setup(roles: string[] = ['User'], requireEmailConfirmation = false) {
    const context = setupComponentTest();
    const fixture = render(RegisterComponent);
    respond(fixture, 'GET', '/api/auth/registration-options', {
      roles,
      requireEmailConfirmation,
      open: true,
    });
    return { ...context, fixture };
  }

  function roleOptions(fixture: ReturnType<typeof setup>['fixture']): string[] {
    const select = get<HTMLSelectElement>(fixture, '[formControlName="role"]');
    return [...select.options].map((option) => option.value);
  }

  it('submit_WhenRegistrationClosed_ShowsTheMessageAndGoesToLogin', () => {
    const { fixture, toastr, navigation } = setup();
    fill(fixture, FORM);
    submit(fixture);

    failWith(expectRequest('POST', '/api/auth/register'), 403, { code: 'registration_closed' });

    expect(toastr.error.mock.calls[0][0]).toBe('Cadastro fechado');
    expect(navigation.navigate).toHaveBeenCalledExactlyOnceWith(['/login'], { replaceUrl: true });
  });

  it('submit_WithEmptyForm_ShowsTheErrorsAndDoesNotCallTheApi', () => {
    const { fixture } = setup();

    submit(fixture);

    ['validation.fullNameRequired', 'validation.emailInvalid', 'validation.passwordWeak'].forEach(
      (key) => expect(textOf(fixture)).toContain(key),
    );
    expectNoRequest('/api/auth/register');
  });

  it.each([
    [
      'weak',
      { password: 'weakpassword', confirmPassword: 'weakpassword' },
      'validation.passwordWeak',
    ],
    ['mismatched', { confirmPassword: OTHER_PASSWORD }, 'validation.passwordMismatch'],
  ])('submit_With %s password_IsRejected', (_case, override, message) => {
    const { fixture } = setup();
    fill(fixture, { ...FORM, ...override });

    submit(fixture);

    expect(textOf(fixture)).toContain(message);
    expectNoRequest('/api/auth/register');
  });

  it('roles_WithSeveralAllowed_CanBeChosen', () => {
    const { fixture } = setup(['User', 'Guest']);

    expect(roleOptions(fixture)).toEqual(['User', 'Guest']);
    expect(get<HTMLSelectElement>(fixture, '[formControlName="role"]').disabled).toBe(false);
  });

  it('roles_WithOneAllowed_AreLocked', () => {
    const { fixture } = setup(['Guest']);

    expect(roleOptions(fixture)).toEqual(['Guest']);
    expect(get<HTMLSelectElement>(fixture, '[formControlName="role"]').disabled).toBe(true);
  });

  it('roles_WhenTheApiFails_KeepTheDefaultRole', () => {
    setupComponentTest();
    const fixture = render(RegisterComponent);

    failWith(expectRequest('GET', '/api/auth/registration-options'), 500);
    fixture.detectChanges();

    expect(roleOptions(fixture)).toEqual(['User']);
  });

  it('submit_WithValidForm_SendsTheChosenRoleAndGoesToLogin', () => {
    const { fixture, navigation } = setup(['User', 'Guest']);
    fill(fixture, { ...FORM, role: 'Guest' });
    submit(fixture);

    const request = expectRequest('POST', '/api/auth/register');
    expect(request.request.body).toEqual({
      fullName: 'Ana Teste',
      email: 'ana@example.test',
      phoneNumber: null,
      password: VALID_PASSWORD,
      role: 'Guest',
      language: 'pt',
    });
    request.flush(buildUser());

    expect(navigation.navigate).toHaveBeenCalledExactlyOnceWith(['/login'], {
      queryParams: { registered: 1 },
    });
    expect(textOf(fixture)).not.toContain('auth.register.neutralMessage');
  });

  it('submit_WhenConfirmationIsRequired_ShowsTheNeutralMessageAndStays', () => {
    const { fixture, navigation, toastr } = setup(['User'], true);
    fill(fixture, FORM);
    submit(fixture);

    expectRequest('POST', '/api/auth/register').flush(
      { message: 'accepted' },
      { status: 202, statusText: 'Accepted' },
    );
    fixture.detectChanges();

    expect(textOf(fixture)).toContain('auth.register.neutralMessage');
    expect(query(fixture, 'form')).toBeNull();
    expect(navigation.navigate).not.toHaveBeenCalled();
    expect(toastr.success).not.toHaveBeenCalled();
  });

  it('submit_WhenTheServerAcceptsWithoutAnAccount_StaysNeutralEvenIfTheOptionsFailed', () => {
    const { navigation } = setupComponentTest();
    const fixture = render(RegisterComponent);
    failWith(expectRequest('GET', '/api/auth/registration-options'), 500);
    fixture.detectChanges();
    fill(fixture, FORM);
    submit(fixture);

    expectRequest('POST', '/api/auth/register').flush(
      { message: 'accepted' },
      { status: 202, statusText: 'Accepted' },
    );
    fixture.detectChanges();

    expect(textOf(fixture)).toContain('auth.register.neutralMessage');
    expect(navigation.navigate).not.toHaveBeenCalled();
  });

  it('submit_WithRoleNotAllowed_ShowsTheError', () => {
    const { fixture, toastr, navigation } = setup();
    fill(fixture, FORM);
    submit(fixture);

    failWith(expectRequest('POST', '/api/auth/register'), 400, { code: 'role_not_allowed' });

    expect(toastr.error.mock.calls[0][0]).toBe('Perfil não permitido');
    expect(navigation.navigate).not.toHaveBeenCalled();
  });
});
