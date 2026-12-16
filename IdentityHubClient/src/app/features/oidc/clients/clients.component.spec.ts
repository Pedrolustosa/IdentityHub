import { OidcClient } from '../../../core/models/oidc.models';
import { useTestEnvironment } from '../../../../testing/test-base';
import {
  buttons,
  clickButton,
  expectNoRequest,
  render,
  respond,
  setupComponentTest,
  signInWith,
  textOf,
} from '../../../../testing/test-utils';
import { OidcClientsComponent } from './clients.component';

const LIST = '/api/oidc/clients';
const DIALOG = '[role="dialog"]';
const FAKE_SECRET = 'fake-client-secret';
const CLIENT: OidcClient = {
  id: 'client-1',
  clientId: 'fake-app',
  displayName: 'Fake app',
  type: 'Confidential',
  consentType: 'Explicit',
  redirectUris: ['https://app.example.test/callback'],
  postLogoutRedirectUris: [],
  allowedScopes: ['openid'],
};

describe('OidcClientsComponent', () => {
  useTestEnvironment();

  function setup(permissions: string[]) {
    const context = setupComponentTest();
    signInWith(permissions);
    const fixture = render(OidcClientsComponent);
    respond(fixture, 'GET', LIST, [CLIENT]);
    respond(fixture, 'GET', '/api/oidc/keys', { keys: [], retentionDays: 35 });
    return { ...context, fixture };
  }

  it('reader_SeesTheAppsWithoutManagementButtons', () => {
    const { fixture } = setup(['oidc.clients.read']);

    expect(textOf(fixture)).toContain('fake-app');
    ['new', 'edit', 'rotate', 'delete'].forEach((action) =>
      expect(buttons(fixture, `oidc.clients.${action}`)).toHaveLength(0),
    );
  });

  it('rotateSecret_AfterConfirmation_ShowsTheSecretOnlyOnce', () => {
    const { fixture, toastr } = setup(['oidc.clients.manage']);
    clickButton(fixture, 'oidc.clients.rotate');
    expectNoRequest(`${LIST}/client-1/rotate-secret`);
    clickButton(fixture, 'oidc.clients.rotate', DIALOG);
    respond(fixture, 'POST', `${LIST}/client-1/rotate-secret`, {
      client: CLIENT,
      secret: FAKE_SECRET,
    });
    expect(textOf(fixture)).toContain(FAKE_SECRET);
    clickButton(fixture, 'oidc.secret.done');

    expect(textOf(fixture)).not.toContain(FAKE_SECRET);
    expect(JSON.stringify(toastr.success.mock.calls)).not.toContain(FAKE_SECRET);
  });

  it('delete_HappensOnlyAfterConfirmation', () => {
    const { fixture } = setup(['oidc.clients.manage']);

    clickButton(fixture, 'oidc.clients.delete');
    expectNoRequest(`${LIST}/client-1`);
    clickButton(fixture, 'oidc.clients.delete', DIALOG);
    respond(fixture, 'DELETE', `${LIST}/client-1`, null);
    respond(fixture, 'GET', LIST, []);

    expect(textOf(fixture)).toContain('oidc.clients.empty');
  });
});
