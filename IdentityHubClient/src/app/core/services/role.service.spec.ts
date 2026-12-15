import { TestBed } from '@angular/core/testing';
import { provideTestBase, useTestEnvironment } from '../../../testing/test-base';
import { expectRequest } from '../../../testing/test-utils';
import { RoleService } from './role.service';

describe('RoleService', () => {
  useTestEnvironment();

  let service: RoleService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideTestBase()] });
    service = TestBed.inject(RoleService);
  });

  const form = { name: 'Support', description: null, isRequestable: true, maxGrantHours: 8 };

  it('list_GetsTheRoles', () => {
    const done = vi.fn();
    service.list().subscribe(done);

    expectRequest('GET', '/api/roles').flush(null);

    expect(done).toHaveBeenCalledOnce();
  });

  it('permissions_GetsThePermissionGroups', () => {
    const done = vi.fn();
    service.permissions().subscribe(done);

    expectRequest('GET', '/api/permissions').flush(null);

    expect(done).toHaveBeenCalledOnce();
  });

  it('create_PostsTheRole', () => {
    service.create(form).subscribe();

    expect(expectRequest('POST', '/api/roles').request.body).toEqual(form);
  });

  it('update_PutsTheRole', () => {
    service.update('role-1', form).subscribe();

    expect(expectRequest('PUT', '/api/roles/role-1').request.body).toEqual(form);
  });

  it('setPermissions_PutsThePermissionList', () => {
    service.setPermissions('role-1', ['users.read']).subscribe();

    expect(expectRequest('PUT', '/api/roles/role-1/permissions').request.body).toEqual({
      permissions: ['users.read'],
    });
  });

  it('remove_DeletesTheRole', () => {
    const done = vi.fn();
    service.remove('role-1').subscribe(done);

    expectRequest('DELETE', '/api/roles/role-1').flush(null);

    expect(done).toHaveBeenCalledOnce();
  });
});
