import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { TranslateService } from '@ngx-translate/core';
import { of } from 'rxjs';
import { useTestEnvironment } from '../../../../testing/test-base';
import { buildPage } from '../../../../testing/fixtures';
import {
  expectNoRequest,
  get,
  render,
  respond,
  setupComponentTest,
  signInWith,
} from '../../../../testing/test-utils';
import { RoleService } from '../../../core/services/role.service';
import { getErrorMessage } from '../../../core/utils/api-error';
import { UsersListComponent } from './users-list.component';

describe('UsersListComponent role filter', () => {
  useTestEnvironment();

  it('loadsCustomRolesWhenRolesReadIsAllowed', () => {
    setupComponentTest({
      provide: RoleService,
      useValue: {
        list: () =>
          of([
            {
              id: '1',
              name: 'Admin',
              description: null,
              isSystem: true,
              userCount: 1,
              permissions: [],
              isRequestable: false,
              maxGrantHours: null,
              canBeRequestable: false,
            },
            {
              id: '2',
              name: 'SupportDesk',
              description: null,
              isSystem: false,
              userCount: 1,
              permissions: [],
              isRequestable: false,
              maxGrantHours: null,
              canBeRequestable: true,
            },
          ]),
      },
    });
    signInWith(['users.read', 'roles.read']);
    const fixture = render(UsersListComponent);
    respond(fixture, 'GET', '/api/users?page=1&pageSize=10', buildPage([]));

    const options = Array.from(get<HTMLSelectElement>(fixture, '#users-role').options).map(
      (option) => option.value,
    );

    expect(options).toContain('SupportDesk');
    expect(options).toContain('Admin');
  });

  it('keepsSystemRolesWithoutRolesRead', () => {
    setupComponentTest();
    signInWith(['users.read']);
    const fixture = render(UsersListComponent);
    respond(fixture, 'GET', '/api/users?page=1&pageSize=10', buildPage([]));

    const options = Array.from(get<HTMLSelectElement>(fixture, '#users-role').options).map(
      (option) => option.value,
    );

    expect(options).toEqual(['', 'Admin', 'User']);
    expectNoRequest('/api/roles');
  });

  it.each(['pt', 'en'] as const)('mapsInvalidRoleIn_%s', (language) => {
    setupComponentTest();
    TestBed.inject(TranslateService).use(language);
    const message = getErrorMessage(
      new HttpErrorResponse({ status: 400, error: { code: 'invalid_role' } }),
      TestBed.inject(TranslateService),
    );

    expect(message).toMatch(/perfil não existe|role does not exist/i);
  });
});
