import { TestBed } from '@angular/core/testing';
import { AuthService } from '../../../core/services/auth.service';
import { VALID_PASSWORD, buildAuthResponse } from '../../../../testing/fixtures';
import { provideQueryParams, useTestEnvironment } from '../../../../testing/test-base';
import {
  clickButton,
  expectNoRequest,
  expectRequest,
  failWith,
  fill,
  flushPermissions,
  get,
  render,
  setupComponentTest,
  submit,
  textOf,
} from '../../../../testing/test-utils';
import { TwoFactorLoginComponent } from './two-factor-login.component';

const ENDPOINT = '/api/auth/login/two-factor';

describe('TwoFactorLoginComponent', () => {
  useTestEnvironment();

  function setup(params: Record<string, string> = {}) {
    const context = setupComponentTest(provideQueryParams(params));
    TestBed.inject(AuthService)
      .login({ email: 'ana@example.test', password: VALID_PASSWORD })
      .subscribe();
    expectRequest('POST', '/api/auth/login').flush({
      requiresTwoFactor: true,
      challengeToken: 'fake-challenge',
      auth: null,
      mustChangePassword: false,
    });
    return { ...context, fixture: render(TwoFactorLoginComponent) };
  }

  it('open_WithoutChallenge_GoesBackToLogin', () => {
    const { navigation } = setupComponentTest(provideQueryParams({}));

    render(TwoFactorLoginComponent);

    expect(navigation.navigate).toHaveBeenCalledExactlyOnceWith(['/login'], { replaceUrl: true });
  });

  it('submit_WithIncompleteCode_ShowsTheErrorAndDoesNotCallTheApi', () => {
    const { fixture } = setup();
    fill(fixture, { code: '123' });

    submit(fixture);

    expect(textOf(fixture)).toContain('auth.twoFactor.codeInvalid');
    expectNoRequest(ENDPOINT);
  });

  it('submit_WhenTheUserIsBlocked_ShowsTheMinutesAndLocksTheCodeUntilTheEnd', () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });

    try {
      const { fixture, toastr } = setup();
      fill(fixture, { code: '123456' });
      submit(fixture);

      failWith(
        expectRequest('POST', ENDPOINT),
        429,
        { code: 'login_temporarily_blocked' },
        { 'Retry-After': '300' },
      );
      fixture.detectChanges();
      expect(get(fixture, '[data-testid="login-blocked"]').textContent?.trim()).toBe(
        'Bloqueado por 5 min',
      );
      expect(toastr.error).not.toHaveBeenCalled();
      expect(get<HTMLInputElement>(fixture, '[formControlName="code"]').disabled).toBe(true);
      expect(get<HTMLButtonElement>(fixture, 'button[type="submit"]').disabled).toBe(true);

      submit(fixture);
      expectNoRequest(ENDPOINT);

      vi.advanceTimersByTime(300_000);
      fixture.detectChanges();
      expect(fixture.nativeElement.querySelector('[data-testid="login-blocked"]')).toBeNull();
      expect(get<HTMLInputElement>(fixture, '[formControlName="code"]').disabled).toBe(false);
    } finally {
      vi.useRealTimers();
    }
  });

  it('codeInput_DropsNonDigits', () => {
    const { fixture } = setup();

    fill(fixture, { code: '12a 34' });

    expect(get<HTMLInputElement>(fixture, '[formControlName="code"]').value).toBe('1234');
  });

  it('submit_WithValidCode_SignsInAndGoesToTheReturnUrl', () => {
    const { fixture, navigation } = setup({ returnUrl: '/sessions' });
    fill(fixture, { code: '123456' });
    submit(fixture);

    const request = expectRequest('POST', ENDPOINT);
    expect(request.request.body).toEqual({ code: '123456', challengeToken: 'fake-challenge' });
    request.flush(buildAuthResponse());
    flushPermissions([]);

    expect(TestBed.inject(AuthService).isAuthenticated()).toBe(true);
    expect(navigation.navigateByUrl).toHaveBeenCalledExactlyOnceWith('/sessions');
  });

  it('submit_WithRecoveryCode_SendsIt', () => {
    const { fixture } = setup();
    clickButton(fixture, 'auth.twoFactor.useRecoveryCode');
    fill(fixture, { recoveryCode: 'FAKE-CODE' });

    submit(fixture);

    expect(expectRequest('POST', ENDPOINT).request.body).toEqual({
      recoveryCode: 'FAKE-CODE',
      challengeToken: 'fake-challenge',
    });
  });

  it('submit_WithWrongCode_ClearsTheFieldAndKeepsTheChallenge', () => {
    const { fixture, toastr } = setup();
    fill(fixture, { code: '123456' });
    submit(fixture);

    failWith(expectRequest('POST', ENDPOINT), 401, { code: 'invalid_two_factor_code' });

    expect(get<HTMLInputElement>(fixture, '[formControlName="code"]').value).toBe('');
    expect(toastr.error).toHaveBeenCalledOnce();
    expect(TestBed.inject(AuthService).hasPendingChallenge()).toBe(true);
  });

  it('submit_WithExpiredChallenge_GoesBackToLogin', () => {
    const { fixture, navigation } = setup();
    fill(fixture, { code: '123456' });
    submit(fixture);

    failWith(expectRequest('POST', ENDPOINT), 401, { code: 'invalid_challenge' });

    expect(TestBed.inject(AuthService).hasPendingChallenge()).toBe(false);
    expect(navigation.navigate).toHaveBeenCalledExactlyOnceWith(['/login'], {
      queryParams: { challengeExpired: 1 },
      replaceUrl: true,
    });
  });
});
