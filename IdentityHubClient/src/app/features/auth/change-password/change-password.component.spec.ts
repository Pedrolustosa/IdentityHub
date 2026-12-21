import { TestBed } from '@angular/core/testing';
import { AuthService } from '../../../core/services/auth.service';
import { OTHER_PASSWORD, VALID_PASSWORD } from '../../../../testing/fixtures';
import { provideQueryParams, useTestEnvironment } from '../../../../testing/test-base';
import {
  clickButton,
  expectNoRequest,
  expectRequest,
  failWith,
  fill,
  query,
  render,
  setupComponentTest,
  signIn,
  submit,
  textOf,
} from '../../../../testing/test-utils';
import { ChangePasswordComponent } from './change-password.component';

const ENDPOINT = '/api/auth/change-password';
const FORM = {
  currentPassword: VALID_PASSWORD,
  newPassword: OTHER_PASSWORD,
  confirmNewPassword: OTHER_PASSWORD,
};

describe('ChangePasswordComponent', () => {
  useTestEnvironment();

  function setup(mustChangePassword = true) {
    const context = setupComponentTest(provideQueryParams({ returnUrl: '/users' }));
    signIn({ mustChangePassword });
    return { ...context, fixture: render(ChangePasswordComponent) };
  }

  it('page_SaysThatApiKeysAreRevoked', () => {
    const { fixture } = setup(false);

    expect(
      query(fixture, '[data-testid="change-password-api-keys-notice"]')?.textContent,
    ).toContain('changePassword.apiKeys');
  });

  it.each([
    [
      'empty values',
      { currentPassword: '', newPassword: '', confirmNewPassword: '' },
      'validation.passwordRequired',
    ],
    [
      'a weak password',
      { newPassword: 'weak', confirmNewPassword: 'weak' },
      'validation.passwordWeak',
    ],
    [
      'a different confirmation',
      { confirmNewPassword: 'Third-Fake-3' },
      'validation.passwordMismatch',
    ],
    [
      'the current password again',
      { newPassword: VALID_PASSWORD, confirmNewPassword: VALID_PASSWORD },
      'changePassword.unchanged',
    ],
  ])('submit_With %s_IsRejected', (_case, override, message) => {
    const { fixture } = setup();
    fill(fixture, { ...FORM, ...override });

    submit(fixture);

    expect(textOf(fixture)).toContain(message);
    expectNoRequest(ENDPOINT);
  });

  it('success_EndsTheSessionAndGoesToLogin', () => {
    const { fixture, navigation } = setup();
    fill(fixture, FORM);
    submit(fixture);

    const request = expectRequest('POST', ENDPOINT);
    expect(request.request.body).toEqual(FORM);
    request.flush(null);

    expect(TestBed.inject(AuthService).isAuthenticated()).toBe(false);
    expect(navigation.navigate).toHaveBeenCalledExactlyOnceWith(['/login'], {
      queryParams: { passwordChanged: 1, returnUrl: '/users' },
    });
  });

  it('failure_ShowsTheErrorAndKeepsTheSession', () => {
    const { fixture, toastr } = setup();
    fill(fixture, FORM);
    submit(fixture);

    failWith(expectRequest('POST', ENDPOINT), 400, { code: 'invalid_password' });

    expect(toastr.error).toHaveBeenCalledOnce();
    expect(TestBed.inject(AuthService).isAuthenticated()).toBe(true);
  });

  it('whenRequired_OffersSignOutInsteadOfGoingBack', () => {
    const { fixture } = setup();

    expect(query(fixture, '[role="status"]')).not.toBeNull();
    expect(query(fixture, 'a[routerLink="/profile"]')).toBeNull();
    clickButton(fixture, 'changePassword.signOut');

    expectRequest('POST', '/api/auth/logout').flush(null);
    expect(TestBed.inject(AuthService).isAuthenticated()).toBe(false);
  });

  it('whenVoluntary_OffersTheWayBackToTheProfile', () => {
    const { fixture } = setup(false);

    expect(query(fixture, '[role="status"]')).toBeNull();
    expect(query(fixture, 'a[routerLink="/profile"]')).not.toBeNull();
  });
});
