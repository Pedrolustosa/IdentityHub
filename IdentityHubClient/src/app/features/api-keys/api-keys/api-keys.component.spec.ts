import { ApiKey } from '../../../core/models/api-key.models';
import { useTestEnvironment } from '../../../../testing/test-base';
import {
  buttons,
  clickButton,
  expectNoRequest,
  expectRequest,
  expectScrollRegion,
  failWith,
  fill,
  query,
  render,
  respond,
  setupComponentTest,
  submit,
  textOf,
} from '../../../../testing/test-utils';
import { ApiKeysComponent } from './api-keys.component';

const LIST = '/api/api-keys';
const DIALOG = '[role="dialog"]';
const FAKE_KEY = 'fake-api-key-value';

function apiKey(overrides: Partial<ApiKey> = {}): ApiKey {
  return {
    id: 'key-1',
    name: 'Build',
    prefix: 'fake',
    scope: 'ReadOnly',
    createdAt: '2030-01-01T00:00:00Z',
    expiresAt: null,
    lastUsedAt: null,
    lastUsedIp: null,
    status: 'Active',
    ...overrides,
  };
}

describe('ApiKeysComponent', () => {
  useTestEnvironment();

  function setup(keys: ApiKey[] = []) {
    const context = setupComponentTest();
    const fixture = render(ApiKeysComponent);
    respond(fixture, 'GET', LIST, keys);
    return { ...context, fixture };
  }

  it('requestExample_CanBeScrolledWithTheKeyboard', () => {
    const { fixture } = setup();

    expectScrollRegion(fixture, 'apiKeys.usage.example');
  });

  it('create_ShowsTheKeyOnlyOnce', () => {
    const { fixture, toastr } = setup();
    clickButton(fixture, 'apiKeys.new');
    fill(fixture, { name: ' Build ' });
    submit(fixture);

    const request = expectRequest('POST', LIST);
    expect(request.request.body).toEqual({ name: 'Build', scope: 'ReadOnly', expiresInDays: 90 });
    request.flush({ apiKey: apiKey(), key: FAKE_KEY });
    respond(fixture, 'GET', LIST, [apiKey()]);
    expect(textOf(fixture)).toContain(FAKE_KEY);
    clickButton(fixture, 'apiKeys.reveal.acknowledge');
    expect(textOf(fixture)).not.toContain(FAKE_KEY);

    clickButton(fixture, 'apiKeys.new');
    expect(textOf(fixture)).not.toContain(FAKE_KEY);
    expect(JSON.stringify(toastr.success.mock.calls)).not.toContain(FAKE_KEY);
  });

  it('create_WithKeyOnScreen_DoesNotCloseByClickingOutside', () => {
    const { fixture } = setup();
    clickButton(fixture, 'apiKeys.new');
    fill(fixture, { name: 'Build' });
    submit(fixture);
    respond(fixture, 'POST', LIST, { apiKey: apiKey(), key: FAKE_KEY });
    respond(fixture, 'GET', LIST, [apiKey()]);

    query(fixture, DIALOG)!.parentElement!.click();
    fixture.detectChanges();

    expect(textOf(fixture)).toContain(FAKE_KEY);
  });

  it('create_WithNeverExpiring_SendsNoExpiration', () => {
    const { fixture } = setup();
    clickButton(fixture, 'apiKeys.new');
    fill(fixture, { name: 'Build', expiration: 'never' });

    submit(fixture);

    expect(expectRequest('POST', LIST).request.body.expiresInDays).toBeNull();
  });

  it.each([
    ['   ', 'apiKeys.form.errors.nameRequired'],
    ['ab', 'apiKeys.form.errors.nameLength'],
  ])('create_WithInvalidName "%s"_IsRejected', (name, message) => {
    const { fixture } = setup();
    clickButton(fixture, 'apiKeys.new');
    fill(fixture, { name });

    submit(fixture);

    expect(textOf(fixture)).toContain(message);
    expectNoRequest(LIST);
  });

  it('create_WhenRejected_ShowsTheErrorAndKeepsTheForm', () => {
    const { fixture, toastr } = setup();
    clickButton(fixture, 'apiKeys.new');
    fill(fixture, { name: 'Build' });
    submit(fixture);

    failWith(expectRequest('POST', LIST), 409);

    expect(toastr.error.mock.calls[0][0]).toBe('Conflito');
    expect(query(fixture, 'form')).not.toBeNull();
  });

  it('revoke_HappensOnlyAfterConfirmation', () => {
    const { fixture, toastr } = setup([apiKey()]);

    clickButton(fixture, 'apiKeys.revoke');
    expectNoRequest(`${LIST}/key-1`);
    clickButton(fixture, 'apiKeys.revoke', DIALOG);
    respond(fixture, 'DELETE', `${LIST}/key-1`, null);
    respond(fixture, 'GET', LIST, [apiKey({ status: 'Revoked' })]);

    expect(toastr.success.mock.calls[0][0]).toBe('toast.apiKeyRevoked');
    expect(buttons(fixture, 'apiKeys.revoke')).toHaveLength(0);
  });
});
