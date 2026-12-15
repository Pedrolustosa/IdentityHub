import { TestBed } from '@angular/core/testing';
import { provideTestBase, useTestEnvironment } from '../../../testing/test-base';
import { expectRequest, failWith } from '../../../testing/test-utils';
import { AccessService } from './access.service';

describe('AccessService', () => {
  useTestEnvironment();

  let service: AccessService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideTestBase()] });
    service = TestBed.inject(AccessService);
  });

  it('effective_GetsTheUserAccess', () => {
    const done = vi.fn();
    service.effective('user-1').subscribe(done);

    expectRequest('GET', '/api/access/users/user-1/effective').flush(null);

    expect(done).toHaveBeenCalledOnce();
  });

  it('check_PostsUserAndPermission', () => {
    service.check({ userId: 'user-1', permission: 'users.read' }).subscribe();

    expect(expectRequest('POST', '/api/access/check').request.body).toEqual({
      userId: 'user-1',
      permission: 'users.read',
    });
  });

  it('holders_SendsThePage', () => {
    const done = vi.fn();
    service.holders('users.read', 2, 10).subscribe(done);

    expectRequest('GET', '/api/access/permissions/users.read/holders?page=2&pageSize=10').flush(
      null,
    );

    expect(done).toHaveBeenCalledOnce();
  });

  it('simulate_PostsTheChanges', () => {
    service.simulate({ changes: [{ type: 'DeactivateUser', userId: 'user-1' }] }).subscribe();

    expect(expectRequest('POST', '/api/access/simulate').request.body).toEqual({
      changes: [{ type: 'DeactivateUser', userId: 'user-1' }],
    });
  });

  it.each([
    ['ai_disabled', false],
    ['ai_unavailable', true],
  ])('explain_FailingWith %s_LeavesAiAvailable %s', (code, available) => {
    const onError = vi.fn();
    service
      .explain({ language: 'pt', check: { userId: 'user-1', permission: 'users.read' } })
      .subscribe({ error: onError });

    failWith(expectRequest('POST', '/api/access/explain'), 503, { code });

    expect(onError).toHaveBeenCalledOnce();
    expect(service.aiAvailable()).toBe(available);
  });
});
