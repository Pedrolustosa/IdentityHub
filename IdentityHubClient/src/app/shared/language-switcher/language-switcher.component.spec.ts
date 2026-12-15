import { TestBed } from '@angular/core/testing';
import { LanguageService } from '../../core/services/language.service';
import { useTestEnvironment } from '../../../testing/test-base';
import { get, render, setupComponentTest } from '../../../testing/test-utils';
import { LanguageSwitcherComponent } from './language-switcher.component';

describe('LanguageSwitcherComponent', () => {
  useTestEnvironment();

  function setup() {
    const context = setupComponentTest();
    const fixture = render(LanguageSwitcherComponent);
    const flag = (language: string) =>
      get<HTMLButtonElement>(fixture, `button[role="radio"][lang="${language}"]`);
    return { ...context, fixture, flag };
  }

  it('open_MarksTheCurrentLanguage', () => {
    const { flag } = setup();

    expect(flag('pt').getAttribute('aria-checked')).toBe('true');
    expect(flag('en').getAttribute('aria-checked')).toBe('false');
  });

  it('click_OnAnotherFlag_SwitchesTheLanguage', () => {
    const { fixture, flag, toastr } = setup();

    flag('en').click();
    fixture.detectChanges();

    expect(TestBed.inject(LanguageService).current()).toBe('en');
    expect(flag('en').getAttribute('aria-checked')).toBe('true');
    expect(toastr.success.mock.calls[0][0]).toBe('Language: English');
  });

  it('click_OnTheCurrentFlag_DoesNothing', () => {
    const { flag, toastr } = setup();

    flag('pt').click();

    expect(localStorage.getItem('identityhub.lang')).toBeNull();
    expect(toastr.success).not.toHaveBeenCalled();
  });
});
