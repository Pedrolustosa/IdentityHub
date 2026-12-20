import { TestBed } from '@angular/core/testing';
import { AuthService } from '../../../core/services/auth.service';
import { buildUser } from '../../../../testing/fixtures';
import { useTestEnvironment } from '../../../../testing/test-base';
import {
  expectNoRequest,
  expectRequest,
  failWith,
  fill,
  get,
  render,
  respond,
  setupComponentTest,
  signInWith,
  submit,
  textOf,
} from '../../../../testing/test-utils';
import { ProfileComponent } from './profile.component';

const ME = '/api/users/me';

describe('ProfileComponent', () => {
  useTestEnvironment();

  function setup() {
    const context = setupComponentTest();
    signInWith([]);
    return { ...context, fixture: render(ProfileComponent) };
  }

  function setupLoaded() {
    const context = setup();
    respond(context.fixture, 'GET', ME, buildUser({ phoneNumber: '555-0100' }));
    respond(context.fixture, 'GET', '/api/two-factor/status', {
      enabled: false,
      recoveryCodesLeft: 0,
    });
    respond(context.fixture, 'GET', '/api/oidc/my-authorizations', []);
    return context;
  }

  function isSaveDisabled(fixture: ReturnType<typeof setup>['fixture']): boolean {
    return get<HTMLButtonElement>(fixture, 'form button[type="submit"]').disabled;
  }

  it('open_LoadsTheProfileIntoTheForm', () => {
    const { fixture } = setupLoaded();

    expect(get<HTMLInputElement>(fixture, '[formControlName="fullName"]').value).toBe('Ana Teste');
    expect(get<HTMLInputElement>(fixture, '[formControlName="phoneNumber"]').value).toBe(
      '555-0100',
    );
    expect(get<HTMLInputElement>(fixture, '#email').disabled).toBe(true);
  });

  it('open_ShowsTheChangePasswordLinkAndNoPasswordFields', () => {
    const { fixture } = setupLoaded();

    expect(
      get<HTMLAnchorElement>(fixture, 'a[routerLink="/change-password"]').getAttribute(
        'routerLink',
      ),
    ).toBe('/change-password');
    expect(fixture.nativeElement.querySelector('[formControlName="currentPassword"]')).toBeNull();
    expect(fixture.nativeElement.querySelector('[formControlName="newPassword"]')).toBeNull();
  });

  it('open_WhenLoadingFails_ShowsTheError', () => {
    const { fixture } = setup();

    failWith(expectRequest('GET', ME), 500);
    fixture.detectChanges();

    expect(textOf(fixture)).toContain('Erro genérico');
    expectRequest('GET', '/api/two-factor/status');
    expectRequest('GET', '/api/oidc/my-authorizations');
  });

  it('submit_WithAnEmptyName_IsRejected', () => {
    const { fixture } = setupLoaded();
    fill(fixture, { fullName: '' });

    submit(fixture);

    expect(textOf(fixture)).toContain('validation.fullNameRequired');
    expectNoRequest(ME);
  });

  it('submit_WithNewName_UpdatesTheProfileAndTheSessionUser', () => {
    const { fixture, toastr } = setupLoaded();
    fill(fixture, { fullName: 'Ana Nova', phoneNumber: ' ' });
    submit(fixture);

    const request = expectRequest('PUT', ME);
    expect(request.request.body).toEqual({
      fullName: 'Ana Nova',
      phoneNumber: null,
    });
    expect(isSaveDisabled(fixture)).toBe(true);
    request.flush(buildUser({ fullName: 'Ana Nova' }));
    fixture.detectChanges();

    expect(TestBed.inject(AuthService).currentUser()?.fullName).toBe('Ana Nova');
    expect(toastr.success.mock.calls[0][0]).toBe('toast.profileUpdated');
    expect(isSaveDisabled(fixture)).toBe(false);
  });

  it('submit_WhenTheServerRejects_ShowsTheErrorAndKeepsTheForm', () => {
    const { fixture, toastr } = setupLoaded();
    fill(fixture, { fullName: 'Ana Nova' });
    submit(fixture);

    failWith(expectRequest('PUT', ME), 400, { errors: { FullName: ['Fictitious rejection'] } });
    fixture.detectChanges();

    expect(toastr.error.mock.calls[0][0]).toBe('Fictitious rejection');
    expect(get<HTMLInputElement>(fixture, '[formControlName="fullName"]').value).toBe('Ana Nova');
    expect(TestBed.inject(AuthService).currentUser()?.fullName).toBe('Ana Teste');
  });
});
