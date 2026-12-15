import { TestBed } from '@angular/core/testing';
import { AuthService } from '../../../core/services/auth.service';
import { Session } from '../../../core/models/session.models';
import { useTestEnvironment } from '../../../../testing/test-base';
import {
  buttons,
  clickButton,
  expectNoRequest,
  expectRequest,
  failWith,
  query,
  render,
  respond,
  setupComponentTest,
  signIn,
  spyOnNavigation,
} from '../../../../testing/test-utils';
import { SessionsComponent } from './sessions.component';

const DIALOG = '[role="dialog"]';

function session(sessionId: string, isCurrent = false): Session {
  return {
    sessionId,
    deviceName: 'Fake browser',
    ipAddress: null,
    createdAt: '2030-01-01T00:00:00Z',
    lastUsedAt: '2030-01-01T00:00:00Z',
    isCurrent,
  };
}

describe('SessionsComponent', () => {
  useTestEnvironment();

  function setup(sessions: Session[]) {
    const context = setupComponentTest();
    const fixture = render(SessionsComponent);
    respond(fixture, 'GET', '/api/sessions', sessions);
    return { ...context, fixture };
  }

  it('currentSession_CannotBeRevoked', () => {
    const { fixture } = setup([session('current', true)]);

    expect(buttons(fixture, 'sessions.revoke')).toHaveLength(0);
    expect(buttons(fixture, 'sessions.revokeOthers')).toHaveLength(0);
    expect(buttons(fixture, 'sessions.logout')).toHaveLength(1);
  });

  it.each([204, 401])('logout_WhenTheApiAnswers %i_EndsTheLocalSession', (status) => {
    const { fixture } = setup([session('current', true)]);
    signIn();
    const navigation = spyOnNavigation();

    clickButton(fixture, 'sessions.logout');
    expectRequest('DELETE', '/api/oidc/session').flush(null);
    const request = expectRequest('POST', '/api/auth/logout');
    if (status === 204) {
      request.flush(null);
    } else {
      failWith(request, status, { code: 'session_revoked' });
    }

    expect(TestBed.inject(AuthService).isAuthenticated()).toBe(false);
    expect(navigation.navigate).toHaveBeenCalledWith(['/login'], {});
  });

  it('revoke_HappensOnlyAfterConfirmation', () => {
    const { fixture, toastr } = setup([session('current', true), session('other')]);

    clickButton(fixture, 'sessions.revoke');
    expectNoRequest('/api/sessions/other');
    clickButton(fixture, 'sessions.revoke', DIALOG);
    respond(fixture, 'DELETE', '/api/sessions/other', null);
    respond(fixture, 'GET', '/api/sessions', [session('current', true)]);

    expect(toastr.success.mock.calls[0][0]).toBe('toast.sessionRevoked');
    expect(buttons(fixture, 'sessions.revoke')).toHaveLength(0);
  });

  it('revokeOthers_HappensOnlyAfterConfirmation', () => {
    const { fixture, toastr } = setup([session('current', true), session('other')]);

    clickButton(fixture, 'sessions.revokeOthers');
    expectNoRequest('/api/sessions/others');
    clickButton(fixture, 'sessions.revokeOthers', DIALOG);
    respond(fixture, 'DELETE', '/api/sessions/others', null);
    respond(fixture, 'GET', '/api/sessions', [session('current', true)]);

    expect(toastr.success.mock.calls[0][0]).toBe('toast.otherSessionsRevoked');
  });

  it('revoke_WhenCancelled_DoesNothing', () => {
    const { fixture } = setup([session('other')]);
    clickButton(fixture, 'sessions.revoke');

    clickButton(fixture, 'confirmDialog.cancel', DIALOG);

    expect(query(fixture, DIALOG)).toBeNull();
    expectNoRequest('/api/sessions/other');
  });

  it('revoke_WhenItFails_ShowsTheErrorAndReloadsTheList', () => {
    const { fixture, toastr } = setup([session('other')]);
    clickButton(fixture, 'sessions.revoke');
    clickButton(fixture, 'sessions.revoke', DIALOG);

    failWith(expectRequest('DELETE', '/api/sessions/other'), 404);
    respond(fixture, 'GET', '/api/sessions', []);

    expect(toastr.error.mock.calls[0][0]).toBe('Não encontrado');
    expect(query(fixture, DIALOG)).toBeNull();
  });
});
