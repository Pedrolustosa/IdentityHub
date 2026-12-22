import { ComponentFixture, TestBed } from '@angular/core/testing';
import { TranslateService } from '@ngx-translate/core';
import { Role } from '../../../core/models/role.models';
import { UserListItem } from '../../../core/models/user-admin.models';
import { useTestEnvironment } from '../../../../testing/test-base';
import {
  clickButton,
  expectNoRequest,
  expectRequest,
  failWith,
  fill,
  get,
  query,
  render,
  respond,
  setupComponentTest,
  signInWith,
  submit,
  textOf,
} from '../../../../testing/test-utils';
import { CreateUserDialogComponent } from './create-user-dialog.component';

const PASSWORD = 'Temp0rary-Value';

const ROLES = [
  { name: 'Admin', permissions: [] },
  { name: 'User', permissions: [] },
  { name: 'Support', permissions: ['users.read'] },
  { name: 'Auditor', permissions: ['audit.read', 'audit.verify'] },
].map(({ name, permissions }): Role => ({
  id: name,
  name,
  description: null,
  isSystem: name === 'Admin' || name === 'User',
  userCount: 0,
  permissions,
  isRequestable: false,
  maxGrantHours: null,
  canBeRequestable: true,
}));

const CODES = {
  user_already_exists: 'Usuário já existe',
  admin_role_restricted: 'Só Admin concede Admin',
  role_not_found: 'Perfil inexistente',
};

const CREATED: UserListItem = {
  id: 'user-9',
  fullName: 'Nova Pessoa',
  email: 'nova@example.test',
  phoneNumber: null,
  roles: ['Support', 'User'],
  isActive: true,
  hasAvatar: false,
  avatarVersion: null,
  twoFactorEnabled: false,
};

function checkbox(fixture: ComponentFixture<unknown>, role: string): HTMLInputElement {
  return get<HTMLInputElement>(fixture, `input[name="create-user-role-${role}"]`);
}

function toggle(fixture: ComponentFixture<unknown>, role: string): void {
  checkbox(fixture, role).click();
  fixture.detectChanges();
}

function fillValid(fixture: ComponentFixture<unknown>): void {
  fill(fixture, {
    fullName: ' Nova Pessoa ',
    email: 'nova@example.test',
    phoneNumber: '',
    password: PASSWORD,
    confirmPassword: PASSWORD,
  });
}

describe('CreateUserDialogComponent', () => {
  useTestEnvironment();

  function setup(permissions: string[], isAdmin = false, roles: Role[] = ROLES) {
    const context = setupComponentTest();
    signInWith(permissions, {}, { isAdmin });
    TestBed.inject(TranslateService).setTranslation('pt', { errors: { codes: CODES } }, true);
    const fixture = render(CreateUserDialogComponent);

    if (permissions.includes('roles.read') || isAdmin) {
      respond(fixture, 'GET', '/api/roles', roles);
    }

    const created = vi.fn();
    const closed = vi.fn();
    fixture.componentRef.instance['created'].subscribe(created);
    fixture.componentRef.instance['closed'].subscribe(closed);

    return { ...context, fixture, created, closed };
  }

  it('admin_CreatesTheUserWithTheSelectedRoles', () => {
    const { fixture, created } = setup(['users.manage', 'roles.read'], true);
    fillValid(fixture);
    toggle(fixture, 'Support');

    submit(fixture);

    const request = expectRequest('POST', '/api/users');
    expect(request.request.body).toEqual({
      fullName: 'Nova Pessoa',
      email: 'nova@example.test',
      phoneNumber: null,
      password: PASSWORD,
      roles: ['User', 'Support'],
    });
    request.flush(CREATED);
    fixture.detectChanges();

    expect(created).toHaveBeenCalledWith(CREATED);
    expect(get<HTMLInputElement>(fixture, '#create-user-password').value).toBe('');
    expect(get<HTMLInputElement>(fixture, '#create-user-confirm').value).toBe('');
  });

  it('nonAdmin_CannotPickAdminOrRolesWithPermissionsTheyLack', () => {
    const { fixture } = setup(['users.manage', 'users.read', 'roles.read']);

    expect(checkbox(fixture, 'Admin').disabled).toBe(true);
    expect(checkbox(fixture, 'Auditor').disabled).toBe(true);
    expect(checkbox(fixture, 'Support').disabled).toBe(false);
    expect(checkbox(fixture, 'User').disabled).toBe(false);
    expect(textOf(fixture)).toContain('users.rolesDialog.adminOnly');
    expect(textOf(fixture)).toContain('users.rolesDialog.notOwned');
  });

  it('admin_CanPickTheAdminRole', () => {
    const { fixture } = setup(['users.manage', 'roles.read'], true);

    expect(checkbox(fixture, 'Admin').disabled).toBe(false);
    expect(checkbox(fixture, 'Auditor').disabled).toBe(false);
  });

  it('withoutRolesRead_OffersTheSystemRolesWithAdminLocked', () => {
    const { fixture } = setup(['users.manage']);

    expectNoRequest('/api/roles');
    expect(checkbox(fixture, 'Admin').disabled).toBe(true);
    expect(checkbox(fixture, 'User').checked).toBe(true);
  });

  it('roleListFailure_FallsBackToTheSystemRoles', () => {
    setupComponentTest();
    signInWith(['users.manage', 'roles.read']);
    const fixture = render(CreateUserDialogComponent);
    failWith(expectRequest('GET', '/api/roles'), 500);
    fixture.detectChanges();

    expect(checkbox(fixture, 'User').disabled).toBe(false);
    expect(checkbox(fixture, 'Admin').disabled).toBe(true);
  });

  it('showsTheNoticeAboutTheFirstSignIn', () => {
    const { fixture } = setup(['users.manage', 'roles.read'], true);

    expect(get(fixture, '#create-user-notice').textContent).toContain('users.createDialog.notice');
  });

  it('policyIndicator_FollowsThePassword', () => {
    const { fixture } = setup(['users.manage', 'roles.read'], true);
    const met = () =>
      [...(fixture.nativeElement as HTMLElement).querySelectorAll('#create-user-policy li')].map(
        (item) => item.getAttribute('data-met'),
      );

    expect(met()).toEqual(['false', 'false', 'false', 'false']);
    fill(fixture, { password: 'abc' });
    expect(met()).toEqual(['false', 'true', 'false', 'false']);
    fill(fixture, { password: PASSWORD });
    expect(met()).toEqual(['true', 'true', 'true', 'true']);
  });

  it.each([
    [{ password: 'weakpassword', confirmPassword: 'weakpassword' }, 'validation.passwordWeak'],
    [{ password: PASSWORD, confirmPassword: 'Different1' }, 'validation.passwordMismatch'],
    [{ email: 'not-an-email' }, 'validation.emailInvalid'],
    [{ fullName: '' }, 'validation.fullNameRequired'],
  ])('invalidForm_%o_ShowsTheErrorAndSendsNothing', (values, message) => {
    const { fixture } = setup(['users.manage', 'roles.read'], true);
    fillValid(fixture);
    fill(fixture, values);

    submit(fixture);

    expect(textOf(fixture)).toContain(message);
    expectNoRequest('/api/users');
  });

  it('withoutRoles_AsksForOneAndSendsNothing', () => {
    const { fixture } = setup(['users.manage', 'roles.read'], true);
    fillValid(fixture);
    toggle(fixture, 'User');

    submit(fixture);

    expect(textOf(fixture)).toContain('users.createDialog.rolesRequired');
    expectNoRequest('/api/users');
  });

  it.each([
    [409, 'user_already_exists', CODES.user_already_exists],
    [403, 'admin_role_restricted', CODES.admin_role_restricted],
    [403, 'privilege_escalation', 'Escalada de privilégio bloqueada'],
    [400, 'role_not_found', CODES.role_not_found],
  ])('serverError_%s_%s_IsShownByCode', (status, code, message) => {
    const { fixture, toastr, created } = setup(['users.manage', 'roles.read'], true);
    fillValid(fixture);
    submit(fixture);

    failWith(expectRequest('POST', '/api/users'), status, { code, detail: 'server detail' });
    fixture.detectChanges();

    expect(toastr.error.mock.calls[0][0]).toBe(message);
    expect(created).not.toHaveBeenCalled();
    expect(query(fixture, 'form')).not.toBeNull();
  });

  it('close_ClearsTheFormAndTellsTheParent', () => {
    const { fixture, closed } = setup(['users.manage', 'roles.read'], true);
    fillValid(fixture);

    clickButton(fixture, 'confirmDialog.cancel');

    expect(closed).toHaveBeenCalled();
    expect(get<HTMLInputElement>(fixture, '#create-user-password').value).toBe('');
    expect(get<HTMLInputElement>(fixture, '#create-user-email').value).toBe('');
  });
});
