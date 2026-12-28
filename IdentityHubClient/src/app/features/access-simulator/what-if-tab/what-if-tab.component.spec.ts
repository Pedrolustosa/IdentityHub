import { SimulationResponse } from '../../../core/models/access.models';
import { useTestEnvironment } from '../../../../testing/test-base';
import {
  clickButton,
  expectRequest,
  expectScrollRegion,
  render,
  respond,
  setupComponentTest,
  textOf,
} from '../../../../testing/test-utils';
import { WhatIfTabComponent } from './what-if-tab.component';

const RESULT: SimulationResponse = {
  changes: [
    {
      type: 'RevokePermission',
      userId: null,
      roleName: 'Support',
      permission: 'users.read',
      status: 'Applied',
      code: null,
    },
  ],
  summary: { affectedUsers: 1, usersGainingAccess: 0, usersLosingAccess: 1, rejectedChanges: 0 },
  affectedUsers: [
    {
      userId: 'user-1',
      fullName: 'Bruno Teste',
      email: 'bruno@example.test',
      rolesBefore: ['Support'],
      rolesAfter: ['Support'],
      gained: [],
      lost: ['users.read'],
    },
  ],
  truncatedCount: 0,
  risks: [
    { code: 'user_left_without_roles', severity: 'warning', subjects: [] },
    { code: 'last_admin_removed', severity: 'critical', subjects: ['Ana'] },
  ],
};

describe('WhatIfTabComponent', () => {
  useTestEnvironment();

  function simulate() {
    setupComponentTest();
    const fixture = render(WhatIfTabComponent, {
      roles: [{ id: 'role-1', name: 'Support' }],
      groups: [{ resource: 'users', permissions: ['users.read'] }],
    });

    for (const [index, value] of ['RevokePermission', 'Support', 'users.read'].entries()) {
      const root = fixture.nativeElement as HTMLElement;
      const select = root.querySelectorAll<HTMLSelectElement>('ol select')[index];
      select.value = value;
      select.dispatchEvent(new Event('change'));
      fixture.detectChanges();
    }

    clickButton(fixture, 'access.whatIf.simulate');
    const request = expectRequest('POST', '/api/access/simulate');
    expect(request.request.body).toEqual({
      changes: [{ type: 'RevokePermission', roleName: 'Support', permission: 'users.read' }],
    });
    request.flush(RESULT);
    fixture.detectChanges();
    return fixture;
  }

  it('affectedUsers_CanBeScrolledWithTheKeyboard', () => {
    const fixture = simulate();

    expect(textOf(fixture)).toContain('Bruno Teste');
    expectScrollRegion(fixture, 'access.whatIf.table');
  });

  it('risks_ShowTheMostSevereFirst', () => {
    const text = textOf(simulate());

    expect(text.indexOf('last_admin_removed')).toBeGreaterThan(-1);
    expect(text.indexOf('last_admin_removed')).toBeLessThan(
      text.indexOf('user_left_without_roles'),
    );
  });

  it('explain_ShowsTheAnswerAndClearRemovesTheResult', () => {
    const fixture = simulate();

    clickButton(fixture, 'access.ai.explain');
    respond(fixture, 'POST', '/api/access/explain', { explanation: 'Bruno perde a leitura.' });
    expect(textOf(fixture)).toContain('Bruno perde a leitura.');

    clickButton(fixture, 'access.whatIf.clear');
    expect(textOf(fixture)).not.toContain('Bruno');
  });
});
