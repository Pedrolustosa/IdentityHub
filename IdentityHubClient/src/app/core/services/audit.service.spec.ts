import { TestBed } from '@angular/core/testing';
import { AuditFilters } from '../models/audit.models';
import { provideTestBase, useTestEnvironment } from '../../../testing/test-base';
import { expectRequest } from '../../../testing/test-utils';
import { AuditService } from './audit.service';

describe('AuditService', () => {
  useTestEnvironment();

  let service: AuditService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideTestBase()] });
    service = TestBed.inject(AuditService);
  });

  const filters: AuditFilters = {
    search: '',
    action: null,
    succeeded: null,
    from: null,
    to: null,
    page: 1,
    pageSize: 20,
  };

  it('list_WithoutFilters_SendsOnlyThePage', () => {
    const done = vi.fn();
    service.list(filters).subscribe(done);

    expectRequest('GET', '/api/audit-logs?page=1&pageSize=20').flush(null);

    expect(done).toHaveBeenCalledOnce();
  });

  it('list_WithFailedOnly_SendsSucceededFalse', () => {
    const done = vi.fn();
    service
      .list({ ...filters, search: ' ana ', action: 'LoginFailed', succeeded: false })
      .subscribe(done);

    expectRequest(
      'GET',
      '/api/audit-logs?page=1&pageSize=20&search=ana&action=LoginFailed&succeeded=false',
    ).flush(null);

    expect(done).toHaveBeenCalledOnce();
  });

  it('actions_GetsTheActions', () => {
    const done = vi.fn();
    service.actions().subscribe(done);

    expectRequest('GET', '/api/audit-logs/actions').flush(null);

    expect(done).toHaveBeenCalledOnce();
  });

  it('status_GetsTheAuditStatus', () => {
    const done = vi.fn();
    service.status().subscribe(done);

    expectRequest('GET', '/api/audit-logs/status').flush(null);

    expect(done).toHaveBeenCalledOnce();
  });

  it('verify_PostsWithoutABody', () => {
    const done = vi.fn();
    service.verify().subscribe(done);

    const request = expectRequest('POST', '/api/audit-logs/verify');
    expect(request.request.body).toBeNull();
    request.flush(null);

    expect(done).toHaveBeenCalledOnce();
  });

  it('list_WithDateRange_CoversTheWholeLocalDays', () => {
    const done = vi.fn();
    service.list({ ...filters, from: '2030-01-01', to: '2030-01-02' }).subscribe(done);
    const from = new Date(2030, 0, 1).toISOString();
    const to = new Date(2030, 0, 2, 23, 59, 59, 999).toISOString();

    expectRequest('GET', `/api/audit-logs?page=1&pageSize=20&from=${from}&to=${to}`).flush(null);

    expect(done).toHaveBeenCalledOnce();
  });
});
