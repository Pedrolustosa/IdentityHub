import { TestBed } from '@angular/core/testing';
import { Params, Router } from '@angular/router';
import { passwordChangeGuard } from '../../../core/guards/password-change.guard';
import { LoginResponse } from '../../../core/models/auth.models';
import { TokenStorageService } from '../../../core/services/token-storage.service';
import { VALID_PASSWORD, buildAuthResponse } from '../../../../testing/fixtures';
import { provideQueryParams, useTestEnvironment } from '../../../../testing/test-base';
import {
  buttons,
  clickButton,
  expectNoRequest,
  expectRequest,
  failWith,
  fill,
  flushAll,
  flushPermissions,
  get,
  render,
  setupComponentTest,
  submit,
  textOf,
} from '../../../../testing/test-utils';
import { LoginComponent } from './login.component';

const LOGIN = '/api/auth/login';
const RESEND = '/api/auth/resend-confirmation';
const OPTIONS = '/api/auth/registration-options';
const CREDENTIALS = { email: 'ana@example.test', password: VALID_PASSWORD };

function success(mustChangePassword = false): LoginResponse {
  return {
    requiresTwoFactor: false,
    challengeToken: null,
    auth: buildAuthResponse({ mustChangePassword }),
    mustChangePassword,
  };
}

const TWO_FACTOR: LoginResponse = {
  requiresTwoFactor: true,
  challengeToken: 'fake-challenge',
  auth: null,
  mustChangePassword: false,
};

describe('LoginComponent', () => {
  useTestEnvironment();

  function setup(params: Params = {}, open: boolean | null = true) {
    const context = setupComponentTest(provideQueryParams(params));
    const fixture = render(LoginComponent);
    const options = expectRequest('GET', OPTIONS);

    if (open === null) {
      failWith(options, 500);
    } else {
      options.flush({ roles: ['User'], requireEmailConfirmation: false, open });
    }

    fixture.detectChanges();
    return { ...context, fixture };
  }

  it.each([
    [true, true],
    [false, false],
    [null, false],
  ])('registrationLink_WhenOpenIs %s_IsShown %s', (open, shown) => {
    const { fixture } = setup({}, open);

    expect(fixture.nativeElement.querySelector('[data-testid="register-link"]') !== null).toBe(
      shown,
    );
  });

  it('submit_WhenTheOriginIsBlocked_ShowsTheMinutesAndLocksTheFormUntilTheEnd', () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });

    try {
      const { fixture, toastr } = setup();
      fill(fixture, CREDENTIALS);
      submit(fixture);

      failWith(
        expectRequest('POST', LOGIN),
        429,
        { code: 'login_temporarily_blocked' },
        { 'Retry-After': '90' },
      );
      fixture.detectChanges();

      const alert = get(fixture, '[data-testid="login-blocked"]');
      expect(alert.textContent?.trim()).toBe('Bloqueado por 2 min');
      expect(toastr.error).not.toHaveBeenCalled();
      expect(get<HTMLInputElement>(fixture, '#email').disabled).toBe(true);
      expect(get<HTMLInputElement>(fixture, '#password').disabled).toBe(true);
      expect(get<HTMLButtonElement>(fixture, 'button[type="submit"]').disabled).toBe(true);

      submit(fixture);
      expectNoRequest(LOGIN);

      vi.advanceTimersByTime(89_000);
      fixture.detectChanges();
      expect(get<HTMLInputElement>(fixture, '#email').disabled).toBe(true);

      vi.advanceTimersByTime(1_000);
      fixture.detectChanges();
      expect(fixture.nativeElement.querySelector('[data-testid="login-blocked"]')).toBeNull();
      expect(get<HTMLInputElement>(fixture, '#email').disabled).toBe(false);
      expect(get<HTMLButtonElement>(fixture, 'button[type="submit"]').disabled).toBe(false);
    } finally {
      vi.useRealTimers();
    }
  });

  it('submit_WithEmptyForm_ShowsTheErrorsAndDoesNotCallTheApi', () => {
    const { fixture } = setup();

    submit(fixture);

    expect(textOf(fixture)).toContain('validation.emailInvalid');
    expect(textOf(fixture)).toContain('validation.passwordRequired');
    expectNoRequest(LOGIN);
  });

  it('submit_WithInvalidEmail_DoesNotCallTheApi', () => {
    const { fixture } = setup();
    fill(fixture, { email: 'not-an-email', password: VALID_PASSWORD });

    submit(fixture);

    expect(textOf(fixture)).toContain('validation.emailInvalid');
    expectNoRequest(LOGIN);
  });

  it('submit_WithValidForm_SendsTheValuesAndBlocksTheButtonWhileLoading', () => {
    const { fixture } = setup();
    fill(fixture, CREDENTIALS);
    submit(fixture);

    const request = expectRequest('POST', LOGIN);
    expect(request.request.body).toEqual(CREDENTIALS);
    expect(get<HTMLButtonElement>(fixture, 'button[type="submit"]').disabled).toBe(true);

    failWith(request, 500);
    fixture.detectChanges();
    expect(get<HTMLButtonElement>(fixture, 'button[type="submit"]').disabled).toBe(false);
  });

  it('submit_WithWrongCredentials_ShowsTheErrorAndStaysOnThePage', () => {
    const { fixture, toastr, navigation } = setup();
    fill(fixture, CREDENTIALS);
    submit(fixture);

    failWith(expectRequest('POST', LOGIN), 401);

    expect(toastr.error.mock.calls[0][0]).toBe('Não autenticado');
    expect(navigation.navigateByUrl).not.toHaveBeenCalled();
    expect(TestBed.inject(TokenStorageService).user()).toBeNull();
  });

  it.each([
    [['dashboard.read'], '/dashboard'],
    [[], '/profile'],
  ])('success_WithPermissions %j_GoesTo %s', (permissions, target) => {
    const { fixture, navigation } = setup();
    fill(fixture, CREDENTIALS);
    submit(fixture);

    expectRequest('POST', LOGIN).flush(success());
    flushPermissions(permissions);

    expect(navigation.navigateByUrl).toHaveBeenCalledExactlyOnceWith(target);
  });

  it('success_WithLocalReturnUrl_GoesBackToIt', () => {
    const { fixture, navigation } = setup({ returnUrl: '/users?page=2' });
    fill(fixture, CREDENTIALS);
    submit(fixture);

    expectRequest('POST', LOGIN).flush(success());
    flushPermissions([]);

    expect(navigation.navigateByUrl).toHaveBeenCalledExactlyOnceWith('/users?page=2');
  });

  it.each(['//evil.example.test', 'https://evil.example.test'])(
    'success_WithExternalReturnUrl %s_IgnoresIt',
    (returnUrl) => {
      const { fixture, navigation } = setup({ returnUrl });
      fill(fixture, CREDENTIALS);
      submit(fixture);

      expectRequest('POST', LOGIN).flush(success());
      flushPermissions([]);

      expect(navigation.navigateByUrl).toHaveBeenCalledExactlyOnceWith('/profile');
    },
  );

  it('success_WithPendingPasswordChange_EndsUpOnChangePassword', async () => {
    const { fixture, navigation } = setup();
    navigation.navigateByUrl.mockRestore();
    const router = TestBed.inject(Router);
    router.resetConfig([
      { path: 'profile', canActivate: [passwordChangeGuard], children: [] },
      { path: 'change-password', children: [] },
    ]);
    fill(fixture, CREDENTIALS);
    submit(fixture);

    expectRequest('POST', LOGIN).flush(success(true));
    await flushAll();

    expect(router.url).toBe('/change-password?returnUrl=%2Fprofile');
  });

  it('success_WhenTwoFactorIsRequired_GoesToTheSecondStepKeepingTheReturnUrl', () => {
    const { fixture, navigation } = setup({ returnUrl: '/users' });
    fill(fixture, CREDENTIALS);
    submit(fixture);

    expectRequest('POST', LOGIN).flush(TWO_FACTOR);

    expect(navigation.navigate).toHaveBeenCalledExactlyOnceWith(['/login/two-factor'], {
      queryParams: { returnUrl: '/users' },
    });
    expect(TestBed.inject(TokenStorageService).user()).toBeNull();
  });

  it('submit_WithUnconfirmedEmail_ExplainsAndOffersToResend', () => {
    const { fixture, toastr, navigation } = setup();
    fill(fixture, CREDENTIALS);
    submit(fixture);

    failWith(expectRequest('POST', LOGIN), 403, { code: 'email_not_confirmed' });
    fixture.detectChanges();

    expect(textOf(fixture)).toContain('errors.emailNotConfirmed');
    expect(buttons(fixture, 'auth.login.resendConfirmation.button')).toHaveLength(1);
    expect(toastr.error).not.toHaveBeenCalled();
    expect(navigation.navigateByUrl).not.toHaveBeenCalled();

    clickButton(fixture, 'auth.login.resendConfirmation.button');
    const resend = expectRequest('POST', RESEND);
    expect(resend.request.body).toEqual({ email: CREDENTIALS.email, language: 'pt' });
    expect(buttons(fixture, 'auth.login.resendConfirmation.sending')[0].disabled).toBe(true);
    resend.flush({ message: 'neutral' }, { status: 202, statusText: 'Accepted' });
    fixture.detectChanges();

    expect(toastr.success).toHaveBeenCalledOnce();
    expect(toastr.success.mock.calls[0][0]).toBe('auth.login.resendConfirmation.sent');
    expect(buttons(fixture, 'auth.login.resendConfirmation.button')[0].disabled).toBe(false);
  });

  it('resend_WhenRateLimited_ShowsTheWaitTime', () => {
    const { fixture, toastr } = setup();
    fill(fixture, CREDENTIALS);
    submit(fixture);
    failWith(expectRequest('POST', LOGIN), 403, { code: 'email_not_confirmed' });
    fixture.detectChanges();

    clickButton(fixture, 'auth.login.resendConfirmation.button');
    failWith(expectRequest('POST', RESEND), 429, { code: 'rate_limited' }, { 'Retry-After': '30' });
    fixture.detectChanges();

    expect(toastr.error.mock.calls[0][0]).toBe('Aguarde 30 segundos');
    expect(toastr.success).not.toHaveBeenCalled();
  });

  it('submit_AfterAnUnconfirmedEmail_HidesTheResendOptionAgain', () => {
    const { fixture } = setup();
    fill(fixture, CREDENTIALS);
    submit(fixture);
    failWith(expectRequest('POST', LOGIN), 403, { code: 'email_not_confirmed' });
    fixture.detectChanges();

    submit(fixture);

    expect(buttons(fixture, 'auth.login.resendConfirmation.button')).toHaveLength(0);
    failWith(expectRequest('POST', LOGIN), 401);
  });

  it.each([
    ['sessionCompromised', 'error', 'errors.sessionCompromised'],
    ['challengeExpired', 'warning', 'toast.challengeExpired'],
    ['passwordReset', 'success', 'toast.passwordReset'],
    ['passwordChanged', 'success', 'changePassword.success'],
    ['registered', 'success', 'toast.registered'],
  ] as const)('open_AfterRedirectWith %s_ShowsTheMessage', (param, type, key) => {
    const { toastr } = setup({ [param]: '1' });

    expect(toastr[type]).toHaveBeenCalledOnce();
    expect(toastr[type].mock.calls[0][0]).toBe(key);
  });
});
