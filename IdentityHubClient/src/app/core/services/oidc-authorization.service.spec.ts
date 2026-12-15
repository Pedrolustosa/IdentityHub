import { TestBed } from '@angular/core/testing';
import { provideTestBase, useTestEnvironment } from '../../../testing/test-base';
import { expectRequest } from '../../../testing/test-utils';
import { OidcAuthorizationService } from './oidc-authorization.service';

describe('OidcAuthorizationService', () => {
  useTestEnvironment();

  let service: OidcAuthorizationService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideTestBase()] });
    service = TestBed.inject(OidcAuthorizationService);
  });

  it('list_GetsTheConnectedApps', () => {
    const done = vi.fn();
    service.list().subscribe(done);

    expectRequest('GET', '/api/oidc/my-authorizations').flush(null);

    expect(done).toHaveBeenCalledOnce();
  });

  it('revoke_DeletesTheAuthorization', () => {
    const done = vi.fn();
    service.revoke('grant-1').subscribe(done);

    expectRequest('DELETE', '/api/oidc/my-authorizations/grant-1').flush(null);

    expect(done).toHaveBeenCalledOnce();
  });
});
