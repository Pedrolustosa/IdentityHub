import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, RouterStateSnapshot } from '@angular/router';
import { Observable } from 'rxjs';
import { provideTestBase, useTestEnvironment } from '../../../testing/test-base';
import { expectRequest, failWith, flushPermissions, signIn } from '../../../testing/test-utils';
import { permissionGuard } from './permission.guard';

describe('permissionGuard', () => {
  useTestEnvironment();

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideTestBase()] });
    signIn();
  });

  function run() {
    const decision = vi.fn();
    const result$ = TestBed.runInInjectionContext(() =>
      permissionGuard('users.read')(
        {} as ActivatedRouteSnapshot,
        { url: '/users' } as RouterStateSnapshot,
      ),
    ) as Observable<unknown>;
    result$.subscribe(decision);
    return decision;
  }

  it('whilePermissionsAreLoading_DoesNotDecide', () => {
    const decision = run();

    expect(decision).not.toHaveBeenCalled();
    flushPermissions([]);
  });

  it('withPermission_AllowsTheRoute', () => {
    const decision = run();

    flushPermissions(['users.read']);

    expect(decision).toHaveBeenCalledExactlyOnceWith(true);
  });

  it('withoutPermission_RedirectsToProfile', () => {
    const decision = run();

    flushPermissions(['users.manage']);

    expect(String(decision.mock.calls[0][0])).toBe('/profile');
  });

  it('whenPermissionsFailToLoad_RedirectsToProfile', () => {
    const decision = run();

    failWith(expectRequest('GET', '/api/users/me/permissions'), 500);

    expect(String(decision.mock.calls[0][0])).toBe('/profile');
  });
});
