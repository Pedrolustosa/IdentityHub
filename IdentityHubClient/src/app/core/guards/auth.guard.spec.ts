import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, Router, RouterStateSnapshot } from '@angular/router';
import { provideTestBase, useTestEnvironment } from '../../../testing/test-base';
import { signIn } from '../../../testing/test-utils';
import { authGuard } from './auth.guard';

describe('authGuard', () => {
  useTestEnvironment();

  beforeEach(() => TestBed.configureTestingModule({ providers: [provideTestBase()] }));

  function run(url: string) {
    return TestBed.runInInjectionContext(() =>
      authGuard({} as ActivatedRouteSnapshot, { url } as RouterStateSnapshot),
    );
  }

  it('authenticated_AllowsTheRoute', () => {
    signIn();

    expect(run('/users')).toBe(true);
  });

  it('anonymous_RedirectsToLoginKeepingTheReturnUrl', () => {
    const expected = TestBed.inject(Router).createUrlTree(['/login'], {
      queryParams: { returnUrl: '/users?page=2' },
    });

    expect(String(run('/users?page=2'))).toBe(String(expected));
  });
});
