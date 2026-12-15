import { UserListItem } from '../../../core/models/user-admin.models';
import { buildPage } from '../../../../testing/fixtures';
import { useTestEnvironment } from '../../../../testing/test-base';
import {
  buttons,
  clickButton,
  expectNoRequest,
  expectRequest,
  failWith,
  get,
  query,
  render,
  respond,
  setupComponentTest,
  signInWith,
  textOf,
} from '../../../../testing/test-utils';
import { UsersListComponent } from './users-list.component';

const LIST = '/api/users?page=1&pageSize=10';
const DIALOG = '[role="dialog"]';

function item(overrides: Partial<UserListItem>): UserListItem {
  return {
    id: 'user-2',
    fullName: 'Bruno Teste',
    email: 'bruno@example.test',
    phoneNumber: null,
    roles: ['User'],
    isActive: true,
    hasAvatar: false,
    avatarVersion: null,
    ...overrides,
  };
}

describe('UsersListComponent', () => {
  useTestEnvironment();

  function setup(permissions: string[], users: UserListItem[]) {
    const context = setupComponentTest();
    signInWith(permissions);
    const fixture = render(UsersListComponent);
    respond(fixture, 'GET', LIST, buildPage(users));
    return { ...context, fixture };
  }

  it('reader_SeesTheUsersWithoutManagementButtons', () => {
    const { fixture } = setup(['users.read'], [item({})]);

    expect(textOf(fixture)).toContain('bruno@example.test');
    expect(buttons(fixture, 'users.actions.deactivate')).toHaveLength(0);
    expect(buttons(fixture, 'users.actions.manageRoles')).toHaveLength(0);
  });

  it('manager_CannotChangeTheirOwnAccount', () => {
    const { fixture } = setup(['users.read', 'users.manage'], [item({ id: 'user-1' })]);

    expect(buttons(fixture, 'users.actions.deactivate').map((button) => button.disabled)).toEqual([
      true,
    ]);
    expect(buttons(fixture, 'users.actions.manageRoles').map((button) => button.disabled)).toEqual([
      true,
    ]);
  });

  it.each([
    [true, 'users.actions.deactivate', 'toast.userDeactivated'],
    [false, 'users.actions.activate', 'toast.userActivated'],
  ])('statusChange_OfUserWithActive %s_HappensOnlyAfterConfirmation', (isActive, action, toast) => {
    const { fixture, toastr } = setup(['users.manage'], [item({ isActive })]);

    clickButton(fixture, action);
    expectNoRequest('/api/users/user-2/status');
    clickButton(fixture, action, DIALOG);

    const request = expectRequest('PATCH', '/api/users/user-2/status');
    expect(request.request.body).toEqual({ isActive: !isActive });
    request.flush(item({ isActive: !isActive }));
    respond(fixture, 'GET', LIST, buildPage([item({ isActive: !isActive })]));
    expect(toastr.success.mock.calls[0][0]).toBe(toast);
    expect(query(fixture, DIALOG)).toBeNull();
  });

  it('deactivate_WhenCancelled_DoesNothing', () => {
    const { fixture } = setup(['users.manage'], [item({})]);
    clickButton(fixture, 'users.actions.deactivate');

    clickButton(fixture, 'confirmDialog.cancel', DIALOG);

    expect(query(fixture, DIALOG)).toBeNull();
    expectNoRequest('/api/users/user-2/status');
  });

  it('search_WaitsForTheTypingToStop', () => {
    vi.useFakeTimers({
      toFake: ['setTimeout', 'clearTimeout', 'setInterval', 'clearInterval', 'Date'],
    });
    const { fixture } = setup(['users.read'], [item({})]);
    const input = get<HTMLInputElement>(fixture, '#users-search');

    for (const value of ['b', 'br']) {
      input.value = value;
      input.dispatchEvent(new Event('input'));
      vi.advanceTimersByTime(200);
    }
    expectNoRequest('/api/users');
    vi.advanceTimersByTime(200);
    respond(fixture, 'GET', `${LIST}&search=br`, buildPage([]));

    expect(textOf(fixture)).toContain('users.states.empty');
  });

  it('loadFailure_ShowsTheErrorAndAllowsRetry', () => {
    setupComponentTest();
    signInWith(['users.read']);
    const fixture = render(UsersListComponent);
    failWith(expectRequest('GET', LIST), 500);
    fixture.detectChanges();
    expect(textOf(fixture)).toContain('Erro genérico');

    clickButton(fixture, 'users.states.retry');
    respond(fixture, 'GET', LIST, buildPage([item({})]));

    expect(textOf(fixture)).toContain('Bruno Teste');
  });
});
