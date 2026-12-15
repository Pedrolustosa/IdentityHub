import { TestBed } from '@angular/core/testing';
import { provideTestBase, useTestEnvironment } from '../../../testing/test-base';
import { expectRequest } from '../../../testing/test-utils';
import { OidcClientService } from './oidc-client.service';

describe('OidcClientService', () => {
  useTestEnvironment();

  let service: OidcClientService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideTestBase()] });
    service = TestBed.inject(OidcClientService);
  });

  const settings = {
    displayName: 'Fake app',
    consentType: 'Explicit' as const,
    redirectUris: ['https://app.example.test/callback'],
    postLogoutRedirectUris: [],
    allowedScopes: ['openid'],
  };
  const creation = { ...settings, clientId: 'fake-app', type: 'Public' as const };

  it('list_GetsTheClients', () => {
    const done = vi.fn();
    service.list().subscribe(done);

    expectRequest('GET', '/api/oidc/clients').flush(null);

    expect(done).toHaveBeenCalledOnce();
  });

  it('get_GetsTheClient', () => {
    const done = vi.fn();
    service.get('client-1').subscribe(done);

    expectRequest('GET', '/api/oidc/clients/client-1').flush(null);

    expect(done).toHaveBeenCalledOnce();
  });

  it('create_PostsTheClient', () => {
    service.create(creation).subscribe();

    expect(expectRequest('POST', '/api/oidc/clients').request.body).toEqual(creation);
  });

  it('update_PutsTheSettings', () => {
    service.update('client-1', settings).subscribe();

    expect(expectRequest('PUT', '/api/oidc/clients/client-1').request.body).toEqual(settings);
  });

  it('rotateSecret_PostsToTheClient', () => {
    service.rotateSecret('client-1').subscribe();

    expect(expectRequest('POST', '/api/oidc/clients/client-1/rotate-secret').request.body).toEqual(
      {},
    );
  });

  it('remove_DeletesTheClient', () => {
    const done = vi.fn();
    service.remove('client-1').subscribe(done);

    expectRequest('DELETE', '/api/oidc/clients/client-1').flush(null);

    expect(done).toHaveBeenCalledOnce();
  });
});
