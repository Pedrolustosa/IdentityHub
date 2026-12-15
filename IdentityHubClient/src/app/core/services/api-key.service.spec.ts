import { TestBed } from '@angular/core/testing';
import { provideTestBase, useTestEnvironment } from '../../../testing/test-base';
import { expectRequest } from '../../../testing/test-utils';
import { ApiKeyService } from './api-key.service';

describe('ApiKeyService', () => {
  useTestEnvironment();

  let service: ApiKeyService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideTestBase()] });
    service = TestBed.inject(ApiKeyService);
  });

  it('list_GetsTheKeys', () => {
    const done = vi.fn();
    service.list().subscribe(done);

    expectRequest('GET', '/api/api-keys').flush(null);

    expect(done).toHaveBeenCalledOnce();
  });

  it('create_PostsNameScopeAndExpiration', () => {
    service.create({ name: 'Build', scope: 'ReadOnly', expiresInDays: 30 }).subscribe();

    expect(expectRequest('POST', '/api/api-keys').request.body).toEqual({
      name: 'Build',
      scope: 'ReadOnly',
      expiresInDays: 30,
    });
  });

  it('revoke_DeletesTheKey', () => {
    const done = vi.fn();
    service.revoke('key-1').subscribe(done);

    expectRequest('DELETE', '/api/api-keys/key-1').flush(null);

    expect(done).toHaveBeenCalledOnce();
  });
});
