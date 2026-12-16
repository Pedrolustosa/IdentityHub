import { TestBed } from '@angular/core/testing';
import { TranslateService } from '@ngx-translate/core';
import { useTestEnvironment } from '../../../../testing/test-base';
import { render, setupComponentTest, textOf } from '../../../../testing/test-utils';
import { PermissionAccessSource } from '../../../core/models/access.models';
import { HolderSourceBadgeComponent } from './holder-source-badge.component';

describe('HolderSourceBadgeComponent', () => {
  useTestEnvironment();

  function setup(source: PermissionAccessSource, language: 'pt' | 'en') {
    setupComponentTest();
    TestBed.inject(TranslateService).use(language);
    return render(HolderSourceBadgeComponent, { source });
  }

  it.each([
    ['pt', 'Perfil: Auditor'],
    ['en', 'Role: Auditor'],
  ] as const)('roleBadge_ShowsTranslatedTextIn_%s', (language, expected) => {
    const fixture = setup(
      { type: 'Role', roleName: 'Auditor', requestId: null, expiresAt: null },
      language,
    );

    expect(textOf(fixture)).toContain(expected);
  });

  it.each(['pt', 'en'] as const)('temporaryBadge_ShowsExpiryIn_%s', (language) => {
    const fixture = setup(
      {
        type: 'Temporary',
        roleName: 'Support',
        requestId: '11111111-1111-1111-1111-111111111111',
        expiresAt: '2026-12-20T17:00:00Z',
      },
      language,
    );

    expect(textOf(fixture)).toMatch(/Temporário|Temporary/);
  });
});
