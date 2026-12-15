import { TestBed } from '@angular/core/testing';
import { TranslateService } from '@ngx-translate/core';
import { useTestEnvironment } from '../../../testing/test-base';
import { provideTestTranslate } from '../../../testing/test-translate';
import { LanguageService, getInitialLanguage } from './language.service';

const STORAGE_KEY = 'identityhub.lang';

describe('LanguageService', () => {
  useTestEnvironment();

  beforeEach(() => TestBed.configureTestingModule({ providers: [provideTestTranslate()] }));

  it('use_SwitchesTheTranslationsAndPersistsTheChoice', () => {
    const service = TestBed.inject(LanguageService);

    service.use('en');

    expect(service.current()).toBe('en');
    expect(TestBed.inject(TranslateService).instant('greeting', { name: 'Ana' })).toBe(
      'Hello, Ana',
    );
    expect(localStorage.getItem(STORAGE_KEY)).toBe('en');
  });

  it('use_UpdatesTheDocumentLanguage', () => {
    const service = TestBed.inject(LanguageService);

    service.use('en');
    TestBed.tick();

    expect(document.documentElement.lang).toBe('en');
  });

  it.each(['pt', 'en'] as const)(
    'getInitialLanguage_WithSavedLanguage %s_RestoresIt',
    (language) => {
      vi.spyOn(navigator, 'language', 'get').mockReturnValue(language === 'pt' ? 'en-US' : 'pt-BR');
      localStorage.setItem(STORAGE_KEY, language);

      expect(getInitialLanguage()).toBe(language);
    },
  );

  it.each([
    ['pt-BR', 'pt'],
    ['en-US', 'en'],
    ['fr-FR', 'en'],
  ])(
    'getInitialLanguage_WithInvalidSavedValueAndBrowserIn %s_UsesDefault %s',
    (browser, expected) => {
      vi.spyOn(navigator, 'language', 'get').mockReturnValue(browser);
      localStorage.setItem(STORAGE_KEY, 'xx');

      expect(getInitialLanguage()).toBe(expected);
    },
  );
});
