import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, RouterStateSnapshot } from '@angular/router';
import { provideTestBase, useTestEnvironment } from '../../../testing/test-base';
import { signIn } from '../../../testing/test-utils';
import { guestGuard } from './guest.guard';

describe('guestGuard', () => {
  useTestEnvironment();

  beforeEach(() => TestBed.configureTestingModule({ providers: [provideTestBase()] }));

  function run() {
    return TestBed.runInInjectionContext(() =>
      guestGuard({} as ActivatedRouteSnapshot, { url: '/login' } as RouterStateSnapshot),
    );
  }

  it('anonymous_AllowsTheRoute', () => {
    expect(run()).toBe(true);
  });

  it('authenticated_RedirectsToProfile', () => {
    signIn();

    expect(String(run())).toBe('/profile');
  });
});
