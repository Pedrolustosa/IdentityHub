import { TestBed } from '@angular/core/testing';
import { VALID_PASSWORD } from '../../../testing/fixtures';
import { provideTestBase, useTestEnvironment } from '../../../testing/test-base';
import { expectRequest } from '../../../testing/test-utils';
import { TwoFactorService } from './two-factor.service';

describe('TwoFactorService', () => {
  useTestEnvironment();

  let service: TwoFactorService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideTestBase()] });
    service = TestBed.inject(TwoFactorService);
  });

  it('status_GetsTheStatus', () => {
    const done = vi.fn();
    service.status().subscribe(done);

    expectRequest('GET', '/api/two-factor/status').flush(null);

    expect(done).toHaveBeenCalledOnce();
  });

  it('setup_PostsAnEmptyBody', () => {
    service.setup().subscribe();

    expect(expectRequest('POST', '/api/two-factor/setup').request.body).toEqual({});
  });

  it('enable_PostsTheCode', () => {
    service.enable('123456').subscribe();

    expect(expectRequest('POST', '/api/two-factor/enable').request.body).toEqual({
      code: '123456',
    });
  });

  it('disable_PostsPasswordAndCode', () => {
    service.disable(VALID_PASSWORD, '123456').subscribe();

    expect(expectRequest('POST', '/api/two-factor/disable').request.body).toEqual({
      password: VALID_PASSWORD,
      code: '123456',
    });
  });

  it('regenerateRecoveryCodes_PostsTheCode', () => {
    service.regenerateRecoveryCodes('123456').subscribe();

    expect(expectRequest('POST', '/api/two-factor/recovery-codes').request.body).toEqual({
      code: '123456',
    });
  });
});
