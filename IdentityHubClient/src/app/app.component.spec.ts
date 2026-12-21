import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { provideServiceWorker } from '@angular/service-worker';
import { TranslateService } from '@ngx-translate/core';
import { buildAuthResponse } from '../testing/fixtures';
import { provideTestBase, useTestEnvironment } from '../testing/test-base';
import { provideTestTranslate } from '../testing/test-translate';
import { expectRequest, failWith, flushPermissions } from '../testing/test-utils';
import { AppComponent } from './app.component';
import { AuthService } from './core/services/auth.service';
import { SESSION_FLAG_KEY } from './core/services/token-storage.service';
import { getErrorMessage } from './core/utils/api-error';

function translations(language: string): { [key: string]: unknown } {
  return JSON.parse(
    readFileSync(join(process.cwd(), 'public', 'i18n', `${language}.json`), 'utf8'),
  ) as { [key: string]: unknown };
}

describe('AppComponent', () => {
  useTestEnvironment();

  beforeEach(() => {
    localStorage.setItem(SESSION_FLAG_KEY, '1');
    TestBed.configureTestingModule({
      imports: [AppComponent],
      providers: [
        provideTestBase(),
        provideTestTranslate(),
        provideServiceWorker('ngsw-worker.js', { enabled: false }),
      ],
    });
  });

  function render() {
    const fixture = TestBed.createComponent(AppComponent);
    fixture.detectChanges();
    return fixture;
  }

  function screen(fixture: ReturnType<typeof render>): HTMLElement | null {
    return (fixture.nativeElement as HTMLElement).querySelector(
      '[data-testid="session-unavailable"]',
    );
  }

  it('unavailableServer_ShowsTheRetryScreenAndTheRetryRestoresTheSession', () => {
    const auth = TestBed.inject(AuthService);
    const fixture = render();

    auth.restoreSession();
    failWith(expectRequest('POST', '/api/auth/refresh-token'), 503);
    fixture.detectChanges();

    const shown = screen(fixture);
    expect(shown).not.toBeNull();
    expect(shown!.getAttribute('role')).toBe('alert');
    expect(fixture.nativeElement.querySelector('router-outlet')).toBeNull();

    shown!.querySelector('button')!.click();
    expectRequest('POST', '/api/auth/refresh-token').flush(buildAuthResponse());
    fixture.detectChanges();

    expect(screen(fixture)).toBeNull();
    expect(auth.sessionState()).toBe('authenticated');
    flushPermissions([]);
  });

  it('whileRestoring_ShowsTheRoutesInsteadOfTheRetryScreen', () => {
    const fixture = render();

    expect(screen(fixture)).toBeNull();
    expect(fixture.nativeElement.querySelector('router-outlet')).not.toBeNull();
  });

  it.each(['pt', 'en'])(
    'translations %s_DescribeTheUnavailableScreenAndTheCsrfError',
    (language) => {
      const dictionary = translations(language) as {
        auth: { sessionUnavailable: Record<string, string> };
        errors: Record<string, string>;
      };

      expect(Object.keys(dictionary.auth.sessionUnavailable).sort()).toEqual([
        'message',
        'retry',
        'title',
      ]);
      expect(dictionary.errors['csrfRejected']).toBeTruthy();
    },
  );

  it('csrfRejected_UsesTheReloadMessage', () => {
    expect((translations('pt') as { errors: Record<string, string> }).errors['csrfRejected']).toBe(
      'Não foi possível completar a requisição. Recarregue a página.',
    );

    const translate = TestBed.inject(TranslateService);
    translate.setTranslation('pt', { errors: { csrfRejected: 'Recarregue' } }, true);
    const error = new HttpErrorResponse({ status: 403, error: { code: 'csrf_rejected' } });

    expect(getErrorMessage(error, translate)).toBe('Recarregue');
  });
});
