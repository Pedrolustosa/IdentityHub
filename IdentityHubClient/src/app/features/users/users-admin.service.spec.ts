import { TestBed } from '@angular/core/testing';
import { provideTestBase, useTestEnvironment } from '../../../testing/test-base';
import { expectRequest } from '../../../testing/test-utils';
import { UsersAdminService } from './users-admin.service';

describe('UsersAdminService', () => {
  useTestEnvironment();

  let service: UsersAdminService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideTestBase()] });
    service = TestBed.inject(UsersAdminService);
  });

  it('list_WithoutFilters_SendsOnlyThePage', () => {
    const done = vi.fn();
    service
      .list({ search: ' ', role: null, isActive: null, page: 1, pageSize: 10 })
      .subscribe(done);

    expectRequest('GET', '/api/users?page=1&pageSize=10').flush(null);

    expect(done).toHaveBeenCalledOnce();
  });

  it('list_WithFilters_SendsThemAsQueryParams', () => {
    const done = vi.fn();
    service
      .list({ search: ' ana ', role: 'Admin', isActive: false, page: 2, pageSize: 25 })
      .subscribe(done);

    expectRequest(
      'GET',
      '/api/users?page=2&pageSize=25&search=ana&role=Admin&isActive=false',
    ).flush(null);

    expect(done).toHaveBeenCalledOnce();
  });

  it('setStatus_PatchesTheStatus', () => {
    service.setStatus('user-1', false).subscribe();

    expect(expectRequest('PATCH', '/api/users/user-1/status').request.body).toEqual({
      isActive: false,
    });
  });

  it('assignRole_PostsTheRole', () => {
    service.assignRole('user-1', 'Support').subscribe();

    expect(expectRequest('POST', '/api/users/user-1/roles').request.body).toEqual({
      role: 'Support',
    });
  });

  it('create_PostsTheNewUser', () => {
    const body = {
      fullName: 'Nova Pessoa',
      email: 'nova@example.test',
      phoneNumber: null,
      password: 'Temp0rary-Value',
      roles: ['User'],
    };
    service.create(body).subscribe();

    expect(expectRequest('POST', '/api/users').request.body).toEqual(body);
  });

  it('resetTwoFactor_DeletesWithThePasswordInTheBody', () => {
    const done = vi.fn();
    service.resetTwoFactor('user 1', 'Admin-Pass-1', 'en').subscribe(done);

    const request = expectRequest('DELETE', '/api/users/user%201/two-factor');
    expect(request.request.body).toEqual({ password: 'Admin-Pass-1', language: 'en' });
    request.flush(null);

    expect(done).toHaveBeenCalledOnce();
  });

  it('removeRole_DeletesTheEncodedRole', () => {
    const done = vi.fn();
    service.removeRole('user-1', 'Level 2').subscribe(done);

    expectRequest('DELETE', '/api/users/user-1/roles/Level%202').flush(null);

    expect(done).toHaveBeenCalledOnce();
  });
});
