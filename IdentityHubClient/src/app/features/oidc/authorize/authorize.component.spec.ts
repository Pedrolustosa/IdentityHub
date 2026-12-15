import { TestBed } from '@angular/core/testing';
import { AuthService } from '../../../core/services/auth.service';
import { provideQueryParams, useTestEnvironment } from '../../../../testing/test-base';
import {
  clickButton,
  expectNoRequest,
  expectRequest,
  failWith,
  get,
  render,
  respond,
  setupComponentTest,
  signIn,
  textOf,
} from '../../../../testing/test-utils';
import { OidcAuthorizeComponent } from './authorize.component';

const QUERY = '?client_id=fake-app&prompt=consent';
const INFO = {
  clientId: 'fake-app',
  clientName: 'Fake app',
  scopes: [{ name: 'openid', displayName: 'openid', description: 'openid' }],
  consentRequired: true,
};

describe('OidcAuthorizeComponent', () => {
  useTestEnvironment();

  function setup() {
    const context = setupComponentTest(
      provideQueryParams({ client_id: 'fake-app', prompt: 'consent' }),
    );
    signIn();
    const fixture = render(OidcAuthorizeComponent);
    respond(fixture, 'POST', '/api/oidc/session', null);
    return { ...context, fixture };
  }

  it('anonymous_GoesToLoginKeepingTheAuthorizationRequest', () => {
    const { navigation } = setupComponentTest(provideQueryParams({ client_id: 'fake-app' }));

    render(OidcAuthorizeComponent);

    expect(navigation.navigate).toHaveBeenCalledExactlyOnceWith(['/login'], {
      queryParams: { returnUrl: '/oidc/authorize?client_id=fake-app' },
      replaceUrl: true,
    });
    expectNoRequest('/api/oidc/session');
  });

  it('consentRequired_GrantsNothingBeforeTheUserAllows', () => {
    const { fixture } = setup();

    respond(fixture, 'GET', `/api/oidc/authorize-info${QUERY}`, INFO);

    expectNoRequest('/api/oidc/consents');
    clickButton(fixture, 'oidc.consent.allow');
    expect(expectRequest('POST', '/api/oidc/consents').request.body).toEqual({
      clientId: 'fake-app',
      scopes: ['openid'],
    });
  });

  it('deny_WhenItFails_ShowsTheError', () => {
    const { fixture } = setup();
    respond(fixture, 'GET', `/api/oidc/authorize-info${QUERY}`, INFO);
    clickButton(fixture, 'oidc.consent.deny');

    failWith(expectRequest('POST', `/api/oidc/consents/deny${QUERY}`), 500);
    fixture.detectChanges();

    expect(get(fixture, '[role="alert"]').textContent).toContain('Erro genérico');
  });

  it('invalidRequest_ShowsTheErrorInsteadOfTheConsent', () => {
    const { fixture } = setup();

    failWith(expectRequest('GET', `/api/oidc/authorize-info${QUERY}`), 400, {
      detail: 'Fictitious problem',
    });
    fixture.detectChanges();

    expect(get(fixture, '[role="alert"]').textContent).toContain('Fictitious problem');
    expect(textOf(fixture)).not.toContain('oidc.consent.allow');
  });

  it('notMe_SignsOutKeepingTheAuthorizationRequest', () => {
    const { fixture, navigation } = setup();
    respond(fixture, 'GET', `/api/oidc/authorize-info${QUERY}`, INFO);

    clickButton(fixture, 'oidc.consent.notMe');
    respond(fixture, 'DELETE', '/api/oidc/session', null);
    respond(fixture, 'POST', '/api/auth/logout', null);

    expect(TestBed.inject(AuthService).isAuthenticated()).toBe(false);
    expect(navigation.navigate).toHaveBeenCalledWith(['/login'], {
      queryParams: { returnUrl: `/oidc/authorize${QUERY}` },
    });
  });
});
