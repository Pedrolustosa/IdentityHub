import { TestBed } from '@angular/core/testing';
import { provideTestBase, useTestEnvironment } from '../../../testing/test-base';
import { api, expectRequest } from '../../../testing/test-utils';
import { OidcAuthorizeService } from './oidc-authorize.service';

describe('OidcAuthorizeService', () => {
  useTestEnvironment();

  let service: OidcAuthorizeService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideTestBase()] });
    service = TestBed.inject(OidcAuthorizeService);
  });

  it('createSession_SendsCookies', () => {
    service.createSession().subscribe();

    expect(expectRequest('POST', '/api/oidc/session').request.withCredentials).toBe(true);
  });

  it('deleteSession_SendsCookies', () => {
    service.deleteSession().subscribe();

    expect(expectRequest('DELETE', '/api/oidc/session').request.withCredentials).toBe(true);
  });

  it('authorizeInfo_ForwardsTheQuery', () => {
    const done = vi.fn();
    service.authorizeInfo('?client_id=fake-app').subscribe(done);

    expectRequest('GET', '/api/oidc/authorize-info?client_id=fake-app').flush(null);

    expect(done).toHaveBeenCalledOnce();
  });

  it('grant_PostsClientAndScopes', () => {
    service.grant('fake-app', ['openid']).subscribe();

    expect(expectRequest('POST', '/api/oidc/consents').request.body).toEqual({
      clientId: 'fake-app',
      scopes: ['openid'],
    });
  });

  it('deny_ForwardsTheQuery', () => {
    service.deny('?client_id=fake-app').subscribe();

    expect(
      expectRequest('POST', '/api/oidc/consents/deny?client_id=fake-app').request.body,
    ).toEqual({});
  });

  it('connectUrl_PointsToTheAuthorizeEndpoint', () => {
    expect(service.connectUrl('?client_id=fake-app')).toBe(
      api('/connect/authorize?client_id=fake-app'),
    );
  });
});
