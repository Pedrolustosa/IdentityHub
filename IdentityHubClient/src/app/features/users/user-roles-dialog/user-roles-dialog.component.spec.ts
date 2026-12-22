import { Role } from '../../../core/models/role.models';
import { useTestEnvironment } from '../../../../testing/test-base';
import {
  clickButton,
  expectRequest,
  failWith,
  get,
  render,
  respond,
  setupComponentTest,
  signInWith,
} from '../../../../testing/test-utils';
import { UserRolesDialogComponent } from './user-roles-dialog.component';

const USER = {
  id: 'user-2',
  fullName: 'Bruno Teste',
  email: 'bruno@example.test',
  phoneNumber: null,
  roles: ['User'],
  isActive: true,
  hasAvatar: false,
  avatarVersion: null,
  twoFactorEnabled: false,
};

const ROLES = ['Admin', 'User', 'Support'].map((name): Role => ({
  id: name,
  name,
  description: null,
  isSystem: name !== 'Support',
  userCount: 0,
  permissions: [],
  isRequestable: false,
  maxGrantHours: null,
  canBeRequestable: true,
}));

describe('UserRolesDialogComponent', () => {
  useTestEnvironment();

  function setup(isAdmin = false) {
    const context = setupComponentTest();
    signInWith(['users.manage'], {}, { isAdmin });
    const fixture = render(UserRolesDialogComponent, { user: USER });
    const saved = vi.fn();
    const closed = vi.fn();
    fixture.componentInstance.saved.subscribe(saved);
    fixture.componentInstance.closed.subscribe(closed);
    respond(fixture, 'GET', '/api/roles', ROLES);
    const boxes = get(fixture, '[role="dialog"]').querySelectorAll<HTMLInputElement>(
      'input[type="checkbox"]',
    );
    return { ...context, fixture, saved, closed, boxes };
  }

  it.each([
    [false, true],
    [true, false],
  ])('adminRole_WhenTheManagerIsAdmin %s_IsLocked %s', (isAdmin, locked) => {
    const { boxes } = setup(isAdmin);

    expect([...boxes].map((box) => box.disabled)).toEqual([locked, false, false]);
  });

  it('save_SendsOnlyTheDifferences', () => {
    const { fixture, boxes, saved } = setup();
    boxes[1].click();
    boxes[2].click();

    clickButton(fixture, 'users.rolesDialog.save');
    const assign = expectRequest('POST', '/api/users/user-2/roles');
    expect(assign.request.body).toEqual({ role: 'Support' });
    assign.flush(null);
    expect(saved).not.toHaveBeenCalled();
    expectRequest('DELETE', '/api/users/user-2/roles/User').flush(null);

    expect(saved).toHaveBeenCalledOnce();
  });

  it('save_WithoutChanges_JustCloses', () => {
    const { fixture, closed, saved } = setup();

    clickButton(fixture, 'users.rolesDialog.save');

    expect(closed).toHaveBeenCalledOnce();
    expect(saved).not.toHaveBeenCalled();
  });

  it('save_WhenRejected_ShowsTheErrorAndStaysOpen', () => {
    const { fixture, boxes, saved, closed, toastr } = setup();
    boxes[2].click();
    clickButton(fixture, 'users.rolesDialog.save');

    failWith(expectRequest('POST', '/api/users/user-2/roles'), 403);

    expect(toastr.error.mock.calls[0][0]).toBe('Sem permissão');
    expect(saved).not.toHaveBeenCalled();
    expect(closed).not.toHaveBeenCalled();
  });
});
