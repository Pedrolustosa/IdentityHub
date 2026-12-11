import { Injectable, computed, effect, inject } from '@angular/core';
import { TranslateService } from '@ngx-translate/core';

export type AppLanguage = 'pt' | 'en';

export const SUPPORTED_LANGUAGES: { code: AppLanguage; label: string }[] = [
  { code: 'pt', label: 'Português' },
  { code: 'en', label: 'English' },
];

const STORAGE_KEY = 'identityhub.lang';

export function getInitialLanguage(): AppLanguage {
  const saved = localStorage.getItem(STORAGE_KEY);

  if (saved === 'pt' || saved === 'en') {
    return saved;
  }

  return navigator.language.toLowerCase().startsWith('pt') ? 'pt' : 'en';
}

@Injectable({ providedIn: 'root' })
export class LanguageService {
  private readonly translate = inject(TranslateService);

  readonly current = computed<AppLanguage>(() =>
    this.translate.currentLang() === 'pt' ? 'pt' : 'en',
  );

  constructor() {
    effect(() => {
      document.documentElement.lang = this.current();
    });
  }

  use(language: AppLanguage): void {
    localStorage.setItem(STORAGE_KEY, language);
    this.translate.use(language);
  }
}
