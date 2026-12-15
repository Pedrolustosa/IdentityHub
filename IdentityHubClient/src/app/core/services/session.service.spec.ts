import { TestBed } from '@angular/core/testing';
import { provideTestBase, useTestEnvironment } from '../../../testing/test-base';
import { expectRequest } from '../../../testing/test-utils';
import { SessionService } from './session.service';

describe('SessionService', () => {
  useTestEnvironment();

  let service: SessionService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideTestBase()] });
    service = TestBed.inject(SessionService);
  });

  it('list_GetsTheSessions', () => {
    const done = vi.fn();
    service.list().subscribe(done);

    expectRequest('GET', '/api/sessions').flush(null);

    expect(done).toHaveBeenCalledOnce();
  });

  it('revoke_DeletesTheSessionWithEncodedId', () => {
    const done = vi.fn();
    service.revoke('a/b').subscribe(done);

    expectRequest('DELETE', '/api/sessions/a%2Fb').flush(null);

    expect(done).toHaveBeenCalledOnce();
  });

  it('revokeOthers_DeletesTheOtherSessions', () => {
    const done = vi.fn();
    service.revokeOthers().subscribe(done);

    expectRequest('DELETE', '/api/sessions/others').flush(null);

    expect(done).toHaveBeenCalledOnce();
  });
});
