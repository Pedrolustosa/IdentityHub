import { TestBed } from '@angular/core/testing';
import { buildPage } from '../../../testing/fixtures';
import { provideTestBase, useTestEnvironment } from '../../../testing/test-base';
import { expectRequest, failWith } from '../../../testing/test-utils';
import { AccessRequestService } from './access-request.service';

describe('AccessRequestService', () => {
  useTestEnvironment();

  let service: AccessRequestService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideTestBase()] });
    service = TestBed.inject(AccessRequestService);
  });

  it('requestableRoles_GetsTheRoles', () => {
    const done = vi.fn();
    service.requestableRoles().subscribe(done);

    expectRequest('GET', '/api/access-requests/requestable-roles').flush(null);

    expect(done).toHaveBeenCalledOnce();
  });

  it('mine_GetsMyRequests', () => {
    const done = vi.fn();
    service.mine().subscribe(done);

    expectRequest('GET', '/api/access-requests/mine').flush(null);

    expect(done).toHaveBeenCalledOnce();
  });

  it('create_PostsTheRequest', () => {
    service.create({ roleId: 'role-1', hours: 2, reason: 'Fictitious reason' }).subscribe();

    expect(expectRequest('POST', '/api/access-requests').request.body).toEqual({
      roleId: 'role-1',
      hours: 2,
      reason: 'Fictitious reason',
    });
  });

  it('cancel_PostsToTheRequest', () => {
    service.cancel('request-1').subscribe();

    expect(expectRequest('POST', '/api/access-requests/request-1/cancel').request.body).toEqual({});
  });

  it('approve_PostsHoursAndNote', () => {
    service.approve('request-1', 2, null).subscribe();

    expect(expectRequest('POST', '/api/access-requests/request-1/approve').request.body).toEqual({
      hours: 2,
      note: null,
    });
  });

  it('deny_PostsTheNote', () => {
    service.deny('request-1', 'Not needed').subscribe();

    expect(expectRequest('POST', '/api/access-requests/request-1/deny').request.body).toEqual({
      note: 'Not needed',
    });
  });

  it('revoke_PostsTheNote', () => {
    service.revoke('request-1', null).subscribe();

    expect(expectRequest('POST', '/api/access-requests/request-1/revoke').request.body).toEqual({
      note: null,
    });
  });

  it('list_WithFilters_SendsThemAsQueryParams', () => {
    const done = vi.fn();
    service
      .list({ status: 'Pending', search: ' ana ', roleId: 'role-1', page: 2, pageSize: 10 })
      .subscribe(done);

    expectRequest(
      'GET',
      '/api/access-requests?page=2&pageSize=10&status=Pending&search=ana&roleId=role-1',
    ).flush(buildPage([]));

    expect(done).toHaveBeenCalledOnce();
  });

  it('list_WithoutFilters_SendsOnlyThePage', () => {
    const done = vi.fn();
    service
      .list({ status: null, search: '  ', roleId: null, page: 1, pageSize: 10 })
      .subscribe(done);

    expectRequest('GET', '/api/access-requests?page=1&pageSize=10').flush(buildPage([]));

    expect(done).toHaveBeenCalledOnce();
  });

  it('refreshPendingCount_UpdatesTheTotal', () => {
    service.refreshPendingCount();

    expectRequest('GET', '/api/access-requests/pending-count').flush({ count: 7 });

    expect(service.pendingTotal()).toBe(7);
  });

  it('refreshPendingCount_WhenItFails_KeepsTheLastTotal', () => {
    service.pendingTotal.set(3);
    service.refreshPendingCount();

    failWith(expectRequest('GET', '/api/access-requests/pending-count'), 500);

    expect(service.pendingTotal()).toBe(3);
  });
});
