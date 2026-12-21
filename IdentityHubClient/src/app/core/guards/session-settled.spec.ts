import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, Router, RouterStateSnapshot, UrlTree } from '@angular/router';
import { Observable, isObservable } from 'rxjs';
import { buildAuthResponse } from '../../../testing/fixtures';
import { provideTestBase, useTestEnvironment } from '../../../testing/test-base';
import { expectRequest, failWith } from '../../../testing/test-utils';
import { AuthService } from '../services/auth.service';
import { SESSION_FLAG_KEY } from '../services/token-storage.service';
import { authGuard } from './auth.guard';
import { guestGuard } from './guest.guard';
import { passwordChangeGuard } from './password-change.guard';

type Guard = typeof authGuard;

describe('guards while the session is restored', () => {
  useTestEnvironment();

  let auth: AuthService;

  beforeEach(() => {
    localStorage.setItem(SESSION_FLAG_KEY, '1');
    TestBed.configureTestingModule({ providers: [provideTestBase()] });
    auth = TestBed.inject(AuthService);
  });

  function run(guard: Guard, url = '/sessions') {
    const decision = vi.fn();
    const result = TestBed.runInInjectionContext(() =>
      guard({} as ActivatedRouteSnapshot, { url } as RouterStateSnapshot),
    );

    expect(isObservable(result)).toBe(true);
    (result as Observable<unknown>).subscribe(decision);
    return decision;
  }

  it.each([
    ['authGuard', authGuard],
    ['guestGuard', guestGuard],
    ['passwordChangeGuard', passwordChangeGuard],
  ])('%s_WaitsUntilTheRestoreAnswers', (_name, guard) => {
    const decision = run(guard);

    expect(decision).not.toHaveBeenCalled();
    auth.restoreSession();
    expect(decision).not.toHaveBeenCalled();
    expectRequest('POST', '/api/auth/refresh-token').flush(buildAuthResponse());

    expect(decision).toHaveBeenCalledOnce();
  });

  it('authGuard_AfterARestoredSession_AllowsTheRoute', () => {
    const decision = run(authGuard);

    auth.restoreSession();
    expectRequest('POST', '/api/auth/refresh-token').flush(buildAuthResponse());

    expect(decision).toHaveBeenCalledExactlyOnceWith(true);
  });

  it('authGuard_AfterARejectedRestore_GoesToLoginWithTheReturnUrl', () => {
    const decision = run(authGuard, '/users?page=2');

    auth.restoreSession();
    failWith(expectRequest('POST', '/api/auth/refresh-token'), 401);

    const expected = TestBed.inject(Router).createUrlTree(['/login'], {
      queryParams: { returnUrl: '/users?page=2' },
    });
    expect(String(decision.mock.calls[0][0] as UrlTree)).toBe(String(expected));
  });

  it('authGuard_WhileTheServerIsUnavailable_KeepsWaiting', () => {
    const decision = run(authGuard);

    auth.restoreSession();
    failWith(expectRequest('POST', '/api/auth/refresh-token'), 503);
    expect(decision).not.toHaveBeenCalled();

    auth.restoreSession();
    expectRequest('POST', '/api/auth/refresh-token').flush(buildAuthResponse());
    expect(decision).toHaveBeenCalledExactlyOnceWith(true);
  });

  it('guestGuard_AfterARejectedRestore_AllowsTheLoginPage', () => {
    const decision = run(guestGuard, '/login');

    auth.restoreSession();
    failWith(expectRequest('POST', '/api/auth/refresh-token'), 401);

    expect(decision).toHaveBeenCalledExactlyOnceWith(true);
  });
});
