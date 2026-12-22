import { TestBed } from '@angular/core/testing';
import { TranslateService } from '@ngx-translate/core';
import { UserListItem } from '../../../core/models/user-admin.models';
import { useTestEnvironment } from '../../../../testing/test-base';
import {
  clickButton,
  expectNoRequest,
  expectRequest,
  failWith,
  fill,
  get,
  render,
  setupComponentTest,
  signInWith,
  submit,
  textOf,
} from '../../../../testing/test-utils';
import { ResetTwoFactorDialogComponent } from './reset-two-factor-dialog.component';

const TARGET: UserListItem = {
  id: 'user-2',
  fullName: 'Bruno Teste',
  email: 'bruno@example.test',
  phoneNumber: null,
  roles: ['User'],
  isActive: true,
  hasAvatar: false,
  avatarVersion: null,
  twoFactorEnabled: true,
};

const CODES = {
  invalid_password: 'Senha incorreta',
  two_factor_not_enabled: '2FA desligado',
  cannot_reset_own_two_factor: 'Use o seu perfil',
  user_not_found: 'Usuário sumiu',
};

const URL = '/api/users/user-2/two-factor';
const PASSWORD = 'Admin-Pass-1';

describe('ResetTwoFactorDialogComponent', () => {
  useTestEnvironment();

  function setup() {
    const context = setupComponentTest();
    signInWith(['users.manage'], {}, { isAdmin: true });
    TestBed.inject(TranslateService).setTranslation('pt', { errors: { codes: CODES } }, true);
    const fixture = render(ResetTwoFactorDialogComponent, { user: TARGET });
    const reset = vi.fn();
    const closed = vi.fn();
    fixture.componentRef.instance['completed'].subscribe(reset);
    fixture.componentRef.instance['closed'].subscribe(closed);
    const password = () => get<HTMLInputElement>(fixture, '#reset-two-factor-password');

    return { ...context, fixture, reset, closed, password };
  }

  it('showsTheEffectsBeforeAskingForThePassword', () => {
    const { fixture } = setup();

    for (const key of ['effectFactor', 'effectCodes', 'effectSessions', 'effectNext']) {
      expect(textOf(fixture)).toContain(`users.resetTwoFactorDialog.${key}`);
    }
  });

  it('submit_SendsTheAdminPasswordAndClearsIt', () => {
    const { fixture, reset, password } = setup();
    fill(fixture, { password: PASSWORD });

    submit(fixture);

    const request = expectRequest('DELETE', URL);
    expect(request.request.body).toEqual({ password: PASSWORD, language: 'pt' });
    request.flush(null, { status: 204, statusText: 'No Content' });
    fixture.detectChanges();

    expect(reset).toHaveBeenCalled();
    expect(password().value).toBe('');
  });

  it('withoutPassword_SendsNothing', () => {
    const { fixture } = setup();

    submit(fixture);

    expect(textOf(fixture)).toContain('validation.currentPasswordRequired');
    expectNoRequest(URL);
  });

  it.each([
    [400, 'invalid_password', CODES.invalid_password],
    [409, 'two_factor_not_enabled', CODES.two_factor_not_enabled],
    [409, 'cannot_reset_own_two_factor', CODES.cannot_reset_own_two_factor],
    [403, 'admin_account_restricted', 'Conta Admin restrita'],
    [404, 'user_not_found', CODES.user_not_found],
  ])('error_%s_%s_IsShownByCodeAndClearsThePassword', (status, code, message) => {
    const { fixture, reset, password } = setup();
    fill(fixture, { password: PASSWORD });
    submit(fixture);

    failWith(expectRequest('DELETE', URL), status, { code });
    fixture.detectChanges();

    expect(get(fixture, '[role="alert"]').textContent).toContain(message);
    expect(password().value).toBe('');
    expect(reset).not.toHaveBeenCalled();
  });

  it('blocked_ShowsTheBlockMessageAndDisablesTheForm', () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
    const { fixture, password } = setup();
    fill(fixture, { password: PASSWORD });
    submit(fixture);

    failWith(
      expectRequest('DELETE', URL),
      429,
      { code: 'login_temporarily_blocked' },
      { 'Retry-After': '120' },
    );
    fixture.detectChanges();

    expect(get(fixture, '[role="alert"]').textContent).toContain('Bloqueado por 2 min');
    expect(password().disabled).toBe(true);

    vi.advanceTimersByTime(120_000);
    fixture.detectChanges();
    expect(password().disabled).toBe(false);
  });

  it('close_ClearsThePassword', () => {
    const { fixture, closed, password } = setup();
    fill(fixture, { password: PASSWORD });

    clickButton(fixture, 'confirmDialog.cancel');

    expect(closed).toHaveBeenCalled();
    expect(password().value).toBe('');
  });
});
