import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, RouterStateSnapshot, UrlTree } from '@angular/router';
import { Observable } from 'rxjs';
import { useTestEnvironment } from '../../../testing/test-base';
import { expectRequest, failWith, setupComponentTest } from '../../../testing/test-utils';
import { registrationOpenGuard } from './registration-open.guard';

const OPTIONS = '/api/auth/registration-options';

describe('registrationOpenGuard', () => {
  useTestEnvironment();

  function run() {
    const context = setupComponentTest();
    const results: (boolean | UrlTree)[] = [];
    const result = TestBed.runInInjectionContext(() =>
      registrationOpenGuard(
        {} as ActivatedRouteSnapshot,
        { url: '/register' } as RouterStateSnapshot,
      ),
    ) as Observable<boolean | UrlTree>;

    result.subscribe((value) => results.push(value));
    return { ...context, results };
  }

  it('open_AllowsTheRoute', () => {
    const { results, toastr } = run();

    expectRequest('GET', OPTIONS).flush({
      roles: ['User'],
      requireEmailConfirmation: false,
      open: true,
    });

    expect(results).toEqual([true]);
    expect(toastr.error).not.toHaveBeenCalled();
  });

  it('closed_ShowsTheMessageAndRedirectsToLogin', () => {
    const { results, toastr } = run();

    expectRequest('GET', OPTIONS).flush({
      roles: ['User'],
      requireEmailConfirmation: false,
      open: false,
    });

    expect(String(results[0])).toBe('/login');
    expect(toastr.error.mock.calls[0][0]).toBe('Cadastro fechado');
  });

  it('optionsUnavailable_LeavesTheDecisionToTheServer', () => {
    const { results } = run();

    failWith(expectRequest('GET', OPTIONS), 500);

    expect(results).toEqual([true]);
  });
});
