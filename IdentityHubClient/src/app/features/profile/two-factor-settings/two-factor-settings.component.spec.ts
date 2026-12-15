import { TestBed } from '@angular/core/testing';
import { AuthService } from '../../../core/services/auth.service';
import { VALID_PASSWORD, buildUser } from '../../../../testing/fixtures';
import { useTestEnvironment } from '../../../../testing/test-base';
import {
  clickButton,
  expectNoRequest,
  expectRequest,
  failWith,
  fill,
  query,
  render,
  respond,
  setupComponentTest,
  signIn,
  submit,
  textOf,
} from '../../../../testing/test-utils';
import { TwoFactorSettingsComponent } from './two-factor-settings.component';

const STATUS = '/api/two-factor/status';
const DIALOG = '[role="dialog"]';
const CODES = ['FAKE-0001', 'FAKE-0002'];

describe('TwoFactorSettingsComponent', () => {
  useTestEnvironment();

  function setup(enabled: boolean) {
    vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockReturnValue(null);
    const context = setupComponentTest();
    signIn({ user: buildUser({ twoFactorEnabled: enabled }), mustChangePassword: true });
    const fixture = render(TwoFactorSettingsComponent);
    respond(fixture, 'GET', STATUS, { enabled, recoveryCodesLeft: enabled ? 8 : 0 });
    return { ...context, fixture };
  }

  function isEnabledForUser(): boolean | undefined {
    return TestBed.inject(AuthService).currentUser()?.twoFactorEnabled;
  }

  function startSetup(fixture: ReturnType<typeof setup>['fixture']): void {
    clickButton(fixture, 'profile.twoFactor.enable');
    respond(fixture, 'POST', '/api/two-factor/setup', {
      sharedKey: 'fake shared key',
      otpAuthUri: 'otpauth://totp/Fake:ana@example.test?secret=FAKE',
    });
  }

  it('enable_WithInvalidCode_DoesNotCallTheApi', () => {
    const { fixture } = setup(false);
    startSetup(fixture);
    fill(fixture, { code: '12' });

    submit(fixture);

    expect(textOf(fixture)).toContain('profile.twoFactor.codeInvalid');
    expectNoRequest('/api/two-factor/enable');
  });

  it('enable_WithValidCode_ShowsTheRecoveryCodesOnlyOnce', () => {
    const { fixture } = setup(false);
    startSetup(fixture);
    expect(textOf(fixture)).toContain('fake shared key');
    fill(fixture, { code: '123456' });
    submit(fixture);

    respond(fixture, 'POST', '/api/two-factor/enable', { recoveryCodes: CODES });
    respond(fixture, 'GET', STATUS, { enabled: true, recoveryCodesLeft: 2 });
    expect(textOf(fixture)).not.toContain('fake shared key');
    CODES.forEach((code) => expect(textOf(fixture)).toContain(code));
    clickButton(fixture, 'profile.twoFactor.codes.acknowledge');

    CODES.forEach((code) => expect(textOf(fixture)).not.toContain(code));
    expect(isEnabledForUser()).toBe(true);
  });

  it('enable_WithRejectedCode_KeepsTwoFactorDisabled', () => {
    const { fixture, toastr } = setup(false);
    startSetup(fixture);
    fill(fixture, { code: '123456' });
    submit(fixture);

    failWith(expectRequest('POST', '/api/two-factor/enable'), 400, {
      code: 'invalid_two_factor_code',
    });

    expect(toastr.error).toHaveBeenCalledOnce();
    expect(isEnabledForUser()).toBe(false);
  });

  it('disable_AsksForConfirmationBeforeCallingTheApi', () => {
    const { fixture } = setup(true);
    clickButton(fixture, 'profile.twoFactor.disable');
    fill(fixture, { password: VALID_PASSWORD, code: '123456' });

    submit(fixture);
    expect(query(fixture, DIALOG)).not.toBeNull();
    expectNoRequest('/api/two-factor/disable');
    clickButton(fixture, 'profile.twoFactor.disable', DIALOG);

    const request = expectRequest('POST', '/api/two-factor/disable');
    expect(request.request.body).toEqual({ password: VALID_PASSWORD, code: '123456' });
    request.flush(null);
    respond(fixture, 'GET', STATUS, { enabled: false, recoveryCodesLeft: 0 });
    expect(isEnabledForUser()).toBe(false);
  });

  it('disable_WhenCancelled_DoesNotCallTheApi', () => {
    const { fixture } = setup(true);
    clickButton(fixture, 'profile.twoFactor.disable');
    fill(fixture, { password: VALID_PASSWORD, code: '123456' });
    submit(fixture);

    clickButton(fixture, 'confirmDialog.cancel', DIALOG);

    expect(query(fixture, DIALOG)).toBeNull();
    expectNoRequest('/api/two-factor/disable');
    expect(isEnabledForUser()).toBe(true);
  });

  it('regenerate_AfterConfirmation_ShowsTheNewCodes', () => {
    const { fixture } = setup(true);
    clickButton(fixture, 'profile.twoFactor.regenerate.open');
    fill(fixture, { code: '123456' });
    submit(fixture);
    expectNoRequest('/api/two-factor/recovery-codes');

    clickButton(fixture, 'profile.twoFactor.regenerate.submit', DIALOG);
    respond(fixture, 'POST', '/api/two-factor/recovery-codes', { recoveryCodes: CODES });
    respond(fixture, 'GET', STATUS, { enabled: true, recoveryCodesLeft: 2 });

    CODES.forEach((code) => expect(textOf(fixture)).toContain(code));
  });
});
