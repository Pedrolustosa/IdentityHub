import { TestBed } from '@angular/core/testing';
import { TokenStorageService } from '../../core/services/token-storage.service';
import { useTestEnvironment } from '../../../testing/test-base';
import {
  expectNoRequest,
  get,
  render,
  respond,
  setupComponentTest,
  signInWith,
  textOf,
} from '../../../testing/test-utils';
import { SidebarComponent } from './sidebar.component';

const PENDING = '/api/access-requests/pending-count';
const COMMON = ['/profile', '/sessions', '/api-keys', '/access-requests'];

describe('SidebarComponent', () => {
  useTestEnvironment();

  function setup(permissions: string[]) {
    setupComponentTest();
    signInWith(permissions);
    return render(SidebarComponent, { open: true });
  }

  function routes(fixture: ReturnType<typeof setup>): (string | null)[] {
    return [...get(fixture, 'nav').querySelectorAll('a')].map((link) => link.getAttribute('href'));
  }

  it('commonUser_SeesOnlyTheUnrestrictedItems', () => {
    expect(routes(setup([]))).toEqual(COMMON);
  });

  it.each([
    ['dashboard.read', '/dashboard'],
    ['users.read', '/users'],
    ['roles.read', '/roles'],
    ['oidc.clients.read', '/oidc/clients'],
    ['access.simulate', '/access-simulator'],
    ['audit.read', '/audit'],
    ['assistant.use', '/assistant'],
  ])('permission %s_AddsOnlyTheItem %s', (permission, route) => {
    const items = routes(setup([permission]));

    expect(items).toHaveLength(COMMON.length + 1);
    expect(items).toContain(route);
  });

  it('reviewer_SeesApprovalsWithThePendingCount', () => {
    const fixture = setup(['access.review']);

    respond(fixture, 'GET', PENDING, { count: 3 });

    expect(routes(fixture)).toContain('/access-requests/review');
    expect(get(fixture, 'a[href="/access-requests/review"]').textContent).toContain('3');
  });

  it('reviewer_PollsThePendingCountEveryMinute', () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] });
    const fixture = setup(['access.review']);
    respond(fixture, 'GET', PENDING, { count: 1 });

    vi.advanceTimersByTime(60_000);
    respond(fixture, 'GET', PENDING, { count: 120 });

    expect(textOf(fixture)).toContain('99+');
    fixture.destroy();
    vi.advanceTimersByTime(60_000);
    expectNoRequest(PENDING);
  });

  it('signOut_RemovesTheRestrictedItems', () => {
    const fixture = setup(['users.read']);

    TestBed.inject(TokenStorageService).clear();
    fixture.detectChanges();

    expect(routes(fixture)).toEqual(COMMON);
  });
});
