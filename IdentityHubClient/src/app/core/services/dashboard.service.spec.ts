import { TestBed } from '@angular/core/testing';
import { provideTestBase, useTestEnvironment } from '../../../testing/test-base';
import { expectRequest } from '../../../testing/test-utils';
import { DashboardService } from './dashboard.service';

describe('DashboardService', () => {
  useTestEnvironment();

  let service: DashboardService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideTestBase()] });
    service = TestBed.inject(DashboardService);
  });

  it('get_SendsThePeriod', () => {
    const done = vi.fn();
    service.get(30).subscribe(done);

    expectRequest('GET', '/api/admin/dashboard?days=30').flush(null);

    expect(done).toHaveBeenCalledOnce();
  });
});
