import { Role } from '../../../core/models/role.models';
import { useTestEnvironment } from '../../../../testing/test-base';
import {
  buttons,
  clickButton,
  expectNoRequest,
  expectRequest,
  failWith,
  query,
  render,
  respond,
  setupComponentTest,
  signInWith,
  textOf,
} from '../../../../testing/test-utils';
import { RolesComponent } from './roles.component';

const DIALOG = '[role="dialog"]';

function role(name: string, isSystem = false): Role {
  return {
    id: name,
    name,
    description: null,
    isSystem,
    userCount: 0,
    permissions: [],
    isRequestable: false,
    maxGrantHours: null,
    canBeRequestable: false,
  };
}

describe('RolesComponent', () => {
  useTestEnvironment();

  function setup(
    permissions: string[],
    roles: Role[],
    publicRoles: string[] = [],
    isAdmin = false,
  ) {
    const context = setupComponentTest();
    signInWith(permissions, {}, { isAdmin });
    const fixture = render(RolesComponent);
    respond(fixture, 'GET', '/api/roles', roles);
    respond(fixture, 'GET', '/api/permissions', [
      { resource: 'users', permissions: ['users.read', 'users.manage'] },
    ]);
    respond(fixture, 'GET', '/api/auth/registration-roles', publicRoles);
    return { ...context, fixture };
  }

  function permissionBoxes(fixture: ReturnType<typeof setup>['fixture']): HTMLInputElement[] {
    return Array.from(
      (fixture.nativeElement as HTMLElement).querySelectorAll<HTMLInputElement>(
        'app-role-permissions input[type="checkbox"]',
      ),
    );
  }

  it('publicRole_ForANonAdminManager_ShowsTheNoticeAndLocksThePermissions', () => {
    const { fixture } = setup(['roles.manage', 'users.read'], [role('Customer')], ['Customer']);

    expect(query(fixture, '[data-testid="public-role-notice"]')?.textContent).toContain(
      'roles.permissionsPanel.publicRole',
    );
    expect(permissionBoxes(fixture).every((box) => box.disabled)).toBe(true);
  });

  it('publicRole_ForAnAdmin_ShowsTheNoticeButKeepsThePermissionsEditable', () => {
    const { fixture } = setup(['roles.manage'], [role('customer')], ['Customer'], true);

    expect(query(fixture, '[data-testid="public-role-notice"]')).not.toBeNull();
    expect(permissionBoxes(fixture).some((box) => !box.disabled)).toBe(true);
  });

  it('permissionTheManagerDoesNotHold_CannotBeRemoved', () => {
    const { fixture } = setup(
      ['roles.manage', 'users.read'],
      [{ ...role('Support'), permissions: ['users.manage'] }],
    );

    const boxes = permissionBoxes(fixture);
    expect(query(fixture, '[data-testid="public-role-notice"]')).toBeNull();
    expect(boxes.map((box) => box.disabled)).toEqual([false, false, true]);
  });

  it('registrationRolesFailure_StillShowsTheRoles', () => {
    setupComponentTest();
    signInWith(['roles.read']);
    const fixture = render(RolesComponent);
    respond(fixture, 'GET', '/api/roles', [role('Support')]);
    respond(fixture, 'GET', '/api/permissions', []);
    failWith(expectRequest('GET', '/api/auth/registration-roles'), 500);
    fixture.detectChanges();

    expect(textOf(fixture)).toContain('Support');
    expect(query(fixture, '[data-testid="public-role-notice"]')).toBeNull();
  });

  it('reader_SeesTheRolesWithoutManagementButtons', () => {
    const { fixture } = setup(['roles.read'], [role('Support')]);

    expect(textOf(fixture)).toContain('Support');
    ['roles.page.new', 'roles.page.edit', 'roles.page.delete'].forEach((label) =>
      expect(buttons(fixture, label)).toHaveLength(0),
    );
  });

  it('systemRole_CannotBeDeleted', () => {
    const { fixture } = setup(['roles.manage'], [role('User', true)]);

    expect(buttons(fixture, 'roles.page.new')).toHaveLength(1);
    expect(buttons(fixture, 'roles.page.delete')).toHaveLength(0);
  });

  it('delete_HappensOnlyAfterConfirmation', () => {
    const { fixture, toastr } = setup(['roles.manage'], [role('Support')]);

    clickButton(fixture, 'roles.page.delete');
    expectNoRequest('/api/roles/Support');
    clickButton(fixture, 'roles.page.delete', DIALOG);
    respond(fixture, 'DELETE', '/api/roles/Support', null);
    respond(fixture, 'GET', '/api/roles', []);

    expect(toastr.success.mock.calls[0][0]).toBe('toast.roleDeleted');
    expect(textOf(fixture)).toContain('roles.states.empty');
  });

  it('delete_WhenRejected_ShowsTheErrorAndKeepsTheRole', () => {
    const { fixture, toastr } = setup(['roles.manage'], [role('Support')]);
    clickButton(fixture, 'roles.page.delete');
    clickButton(fixture, 'roles.page.delete', DIALOG);

    failWith(expectRequest('DELETE', '/api/roles/Support'), 409);
    fixture.detectChanges();

    expect(toastr.error.mock.calls[0][0]).toBe('Conflito');
    expect(textOf(fixture)).toContain('Support');
  });
});
