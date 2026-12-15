import { TestBed } from '@angular/core/testing';
import { AuthService } from '../../core/services/auth.service';
import { LanguageService } from '../../core/services/language.service';
import { useTestEnvironment } from '../../../testing/test-base';
import {
  buttons,
  clickButton,
  expectRequest,
  get,
  query,
  render,
  setupComponentTest,
  signInWith,
  textOf,
} from '../../../testing/test-utils';
import { NavbarComponent } from './navbar.component';

const NOW = new Date('2030-01-01T00:00:00Z');

describe('NavbarComponent', () => {
  useTestEnvironment();

  function setup(temporaryGrants: { roleName: string; expiresAt: string }[] = []) {
    vi.useFakeTimers({
      now: NOW,
      toFake: ['Date', 'setTimeout', 'clearTimeout', 'setInterval', 'clearInterval'],
    });
    const context = setupComponentTest();
    signInWith([], {}, { temporaryGrants });
    return { ...context, fixture: render(NavbarComponent) };
  }

  it('open_ShowsTheSignedInUser', () => {
    expect(textOf(setup().fixture)).toContain('Ana Teste');
  });

  it('logout_EndsTheSession', () => {
    const { fixture, toastr, navigation } = setup();

    clickButton(fixture, 'nav.logout');
    expectRequest('DELETE', '/api/oidc/session').flush(null);
    expectRequest('POST', '/api/auth/logout').flush(null);

    expect(TestBed.inject(AuthService).isAuthenticated()).toBe(false);
    expect(navigation.navigate).toHaveBeenCalledWith(['/login'], {});
    expect(toastr.success.mock.calls[0][0]).toBe('toast.loggedOut');
  });

  it('languageFlags_SwitchTheLanguage', () => {
    const { fixture } = setup();

    get(fixture, '[role="radio"][lang="en"]').click();

    expect(TestBed.inject(LanguageService).current()).toBe('en');
  });

  it('temporaryAccess_IsShownUntilItExpires', () => {
    const { fixture } = setup([{ roleName: 'Support', expiresAt: '2030-01-01T00:00:30Z' }]);
    expect(query(fixture, '[role="status"]')).not.toBeNull();

    vi.advanceTimersByTime(30_000);
    fixture.detectChanges();

    expect(query(fixture, '[role="status"]')).toBeNull();
  });

  it('installButton_AppearsOnlyWhileInstallationIsAvailable', () => {
    const { fixture } = setup();
    expect(buttons(fixture, 'pwa.install.button')).toHaveLength(0);
    const prompt = vi.fn().mockResolvedValue(undefined);

    window.dispatchEvent(Object.assign(new Event('beforeinstallprompt'), { prompt }));
    fixture.detectChanges();
    clickButton(fixture, 'pwa.install.button');

    expect(prompt).toHaveBeenCalledOnce();
    expect(buttons(fixture, 'pwa.install.button')).toHaveLength(0);
  });
});
