import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, Router, RouterStateSnapshot } from '@angular/router';
import { provideTestBase, useTestEnvironment } from '../../../testing/test-base';
import { signIn } from '../../../testing/test-utils';
import { passwordChangeGuard } from './password-change.guard';

describe('passwordChangeGuard', () => {
  useTestEnvironment();

  beforeEach(() => TestBed.configureTestingModule({ providers: [provideTestBase()] }));

  function run(url: string) {
    return TestBed.runInInjectionContext(() =>
      passwordChangeGuard({} as ActivatedRouteSnapshot, { url } as RouterStateSnapshot),
    );
  }

  it('withoutPendingChange_AllowsTheRoute', () => {
    signIn();

    expect(run('/dashboard')).toBe(true);
  });

  it('withPendingChange_RedirectsToChangePasswordKeepingTheReturnUrl', () => {
    signIn({ mustChangePassword: true });
    const expected = TestBed.inject(Router).createUrlTree(['/change-password'], {
      queryParams: { returnUrl: '/dashboard' },
    });

    expect(String(run('/dashboard'))).toBe(String(expected));
  });
});
