import { AppLanguage } from '../services/language.service';

export interface LanguageOption {
  code: AppLanguage;
  flag: string;
  nativeName: string;
}

export const LANGUAGE_OPTIONS: readonly LanguageOption[] = [
  { code: 'pt', flag: 'br', nativeName: 'Português (Brasil)' },
  { code: 'en', flag: 'us', nativeName: 'English' },
];
