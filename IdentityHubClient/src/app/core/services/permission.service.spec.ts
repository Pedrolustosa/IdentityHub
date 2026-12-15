import { TestBed } from '@angular/core/testing';
import { buildUser } from '../../../testing/fixtures';
import { provideTestBase, useTestEnvironment } from '../../../testing/test-base';
import {
  expectNoRequest,
  expectRequest,
  flushPermissions,
  signIn,
} from '../../../testing/test-utils';
import { PermissionService } from './permission.service';
import { TokenStorageService } from './token-storage.service';

const URL = '/api/users/me/permissions';
const NOW = new Date('2030-01-01T00:00:00Z');

describe('PermissionService', () => {
  useTestEnvironment();

  let service: PermissionService;

  beforeEach(() => {
    vi.useFakeTimers({
      now: NOW,
      toFake: ['setTimeout', 'clearTimeout', 'setInterval', 'clearInterval', 'Date'],
    });
    TestBed.configureTestingModule({ providers: [provideTestBase()] });
    service = TestBed.inject(PermissionService);
  });

  it('anonymous_LoadsNothingAndDeniesEverything', () => {
    TestBed.tick();

    expectNoRequest(URL);
    expect(service.loaded()).toBe(false);
    expect(service.can('users.read')).toBe(false);
  });

  it('signIn_LoadsPermissionsAutomatically', () => {
    signIn();

    flushPermissions(['users.read'], { isAdmin: true });

    expect(service.loaded()).toBe(true);
    expect(service.isAdmin()).toBe(true);
    expect(service.can('users.read')).toBe(true);
    expect(service.can('users.manage')).toBe(false);
  });

  it('pendingPasswordChange_DoesNotLoadPermissions', () => {
    signIn({ mustChangePassword: true });
    TestBed.tick();

    expectNoRequest(URL);
    expect(service.loaded()).toBe(false);
  });

  it('signOut_DropsThePermissions', () => {
    signIn();
    flushPermissions(['users.read']);

    TestBed.inject(TokenStorageService).clear();

    expect(service.can('users.read')).toBe(false);
  });

  it('roleChange_InvalidatesAndReloadsThePermissions', () => {
    signIn();
    flushPermissions(['users.read']);

    TestBed.inject(TokenStorageService).updateUser(buildUser({ roles: ['Support'] }));

    expect(service.can('users.read')).toBe(false);
    flushPermissions(['audit.read']);
    expect(service.can('audit.read')).toBe(true);
  });

  it('ensureLoaded_WhenAlreadyLoaded_DoesNotCallTheApiAgain', () => {
    signIn();
    flushPermissions([]);
    const done = vi.fn();

    service.ensureLoaded().subscribe(done);

    expect(done).toHaveBeenCalledOnce();
    expectNoRequest(URL);
  });

  it('temporaryGrant_WhenItExpires_ReloadsThePermissions', () => {
    signIn();
    flushPermissions(['users.read'], {
      temporaryGrants: [{ roleName: 'Support', expiresAt: '2030-01-01T00:01:00Z' }],
    });

    vi.advanceTimersByTime(59_000);
    expectNoRequest(URL);
    vi.advanceTimersByTime(2_000);
    expectRequest('GET', URL).flush({ isAdmin: false, permissions: [], temporaryGrants: [] });

    expect(service.can('users.read')).toBe(false);
    expect(service.temporaryGrants()).toEqual([]);
  });
});
