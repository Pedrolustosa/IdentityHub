import { PermissionHolder } from '../../../core/models/access.models';
import { buildPage } from '../../../../testing/fixtures';
import { useTestEnvironment } from '../../../../testing/test-base';
import {
  expectScrollRegion,
  render,
  respond,
  setupComponentTest,
  signInWith,
  textOf,
} from '../../../../testing/test-utils';
import { HoldersTabComponent } from './holders-tab.component';

describe('HoldersTabComponent', () => {
  useTestEnvironment();

  it('showsRoleAndTemporarySourceBadges', () => {
    setupComponentTest();
    signInWith(['access.simulate']);
    const fixture = render(HoldersTabComponent, {
      groups: [{ resource: 'users', permissions: ['users.read'] }],
    });

    const select = fixture.nativeElement.querySelector('select') as HTMLSelectElement;
    select.value = 'users.read';
    select.dispatchEvent(new Event('change'));
    fixture.detectChanges();

    const holder: PermissionHolder = {
      userId: 'u1',
      fullName: 'Ana',
      email: 'ana@example.test',
      viaRoles: ['Auditor', 'Support'],
      isActive: true,
      sources: [
        { type: 'Role', roleName: 'Auditor', requestId: null, expiresAt: null },
        {
          type: 'Temporary',
          roleName: 'Support',
          requestId: '11111111-1111-1111-1111-111111111111',
          expiresAt: '2026-12-20T17:00:00Z',
        },
      ],
    };

    respond(
      fixture,
      'GET',
      '/api/access/permissions/users.read/holders?page=1&pageSize=20',
      buildPage([holder]),
    );

    const text = textOf(fixture);
    expect(text).toContain('Ana');
    expect(text).toContain('Perfil: Auditor');
    expect(text).toMatch(/Temporário até/);
    expectScrollRegion(fixture, 'access.holders.table');
  });
});
