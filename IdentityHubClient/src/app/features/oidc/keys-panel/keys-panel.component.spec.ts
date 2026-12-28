import { OidcKey, OidcKeys } from '../../../core/models/oidc.models';
import { useTestEnvironment } from '../../../../testing/test-base';
import {
  buttons,
  clickButton,
  expectNoRequest,
  expectRequest,
  expectScrollRegion,
  failWith,
  query,
  render,
  respond,
  setupComponentTest,
  signInWith,
  textOf,
} from '../../../../testing/test-utils';
import { OidcKeysPanelComponent } from './keys-panel.component';

const KEYS = '/api/oidc/keys';
const ROTATE = `${KEYS}/rotate`;
const DIALOG = '[role="dialog"]';

function key(id: string, status: OidcKey['status'] = 'Active'): OidcKey {
  return {
    id,
    type: 'Signing',
    createdAt: '2030-01-01T00:00:00Z',
    status,
    retiredAt: status === 'Active' ? null : '2030-02-01T00:00:00Z',
  };
}

function response(...keys: OidcKey[]): OidcKeys {
  return { keys, retentionDays: 35 };
}

describe('OidcKeysPanelComponent', () => {
  useTestEnvironment();

  function setup(permissions: string[]) {
    const context = setupComponentTest();
    signInWith(permissions);
    const fixture = render(OidcKeysPanelComponent);
    respond(fixture, 'GET', KEYS, response(key('fake-key-1')));
    return { ...context, fixture };
  }

  it('reader_SeesTheKeysWithoutTheRotateButton', () => {
    const { fixture } = setup(['oidc.clients.read']);

    expect(textOf(fixture)).toContain('fake-key-1');
    expect(textOf(fixture)).toContain('oidcKeys.status.Active');
    expect(buttons(fixture, 'oidcKeys.rotate')).toHaveLength(0);
  });

  it('table_CanBeScrolledWithTheKeyboard', () => {
    const { fixture } = setup(['oidc.clients.read']);

    expectScrollRegion(fixture, 'oidcKeys.table');
  });

  it('rotate_HappensOnlyAfterConfirmationAndUpdatesTheTable', () => {
    const { fixture, toastr } = setup(['oidc.clients.read', 'oidc.clients.manage']);

    clickButton(fixture, 'oidcKeys.rotate');
    expectNoRequest(ROTATE);
    expect(query(fixture, DIALOG)?.textContent).toContain('oidcKeys.confirm.message');
    clickButton(fixture, 'oidcKeys.rotate', DIALOG);
    respond(fixture, 'POST', ROTATE, response(key('fake-key-2'), key('fake-key-1', 'Retained')));

    expect(query(fixture, DIALOG)).toBeNull();
    expect(textOf(fixture)).toContain('fake-key-2');
    expect(textOf(fixture)).toContain('oidcKeys.status.Retained');
    expect(toastr.success.mock.calls[0][0]).toBe('toast.oidcKeysRotated');
  });

  it('rotate_WhenLimited_ShowsTheErrorAndKeepsTheTable', () => {
    const { fixture, toastr } = setup(['oidc.clients.manage']);
    clickButton(fixture, 'oidcKeys.rotate');
    clickButton(fixture, 'oidcKeys.rotate', DIALOG);

    failWith(expectRequest('POST', ROTATE), 429, null, { 'Retry-After': '40' });
    fixture.detectChanges();

    expect(toastr.error.mock.calls[0][0]).toBe('Aguarde 40 segundos');
    expect(textOf(fixture)).toContain('fake-key-1');
    expect(query(fixture, DIALOG)).toBeNull();
  });

  it('load_WhenItFails_OffersARetry', () => {
    setupComponentTest();
    signInWith(['oidc.clients.manage']);
    const fixture = render(OidcKeysPanelComponent);
    failWith(expectRequest('GET', KEYS), 403);
    fixture.detectChanges();

    expect(textOf(fixture)).toContain('Sem permissão');
    expect(buttons(fixture, 'oidcKeys.rotate')).toHaveLength(0);
    clickButton(fixture, 'oidcKeys.retry');
    respond(fixture, 'GET', KEYS, response(key('fake-key-1')));

    expect(textOf(fixture)).toContain('fake-key-1');
  });
});
