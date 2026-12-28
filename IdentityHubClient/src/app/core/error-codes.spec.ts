import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { errorCodeKey } from './utils/api-error';

type Dictionary = { [key: string]: string | Dictionary };

interface DocumentedCode {
  code: string;
  statuses: number[];
  key: string | null;
}

const RETRY_KEYS: Readonly<Record<string, string>> = {
  rate_limited: 'errors.rateLimited',
  login_temporarily_blocked: 'errors.loginTemporarilyBlocked',
};

function readDictionary(language: string): Dictionary {
  return JSON.parse(
    readFileSync(join(process.cwd(), 'public', 'i18n', `${language}.json`), 'utf8'),
  ) as Dictionary;
}

function lookup(dictionary: Dictionary, key: string): string | undefined {
  const value = key
    .split('.')
    .reduce<string | Dictionary | undefined>(
      (node, part) => (typeof node === 'object' ? node[part] : undefined),
      dictionary,
    );

  return typeof value === 'string' ? value : undefined;
}

function readCatalog(): DocumentedCode[] {
  const document = readFileSync(join(process.cwd(), '..', 'docs', 'errors.md'), 'utf8');

  return [
    ...document.matchAll(
      /^\|\s*`([a-z][a-z0-9_]*)`\s*\|\s*([\d, ]+)\s*\|[^|]*\|\s*([^|]+?)\s*\|\r?$/gm,
    ),
  ].map(([, code, statuses, screen]) => ({
    code,
    statuses: statuses.split(',').map((status) => Number(status.trim())),
    key: /^`([\w.]+)`$/.exec(screen)?.[1] ?? null,
  }));
}

describe('error codes shown on screen', () => {
  const catalog = readCatalog();
  const dictionaries = { pt: readDictionary('pt'), en: readDictionary('en') };

  it('catalog_IsRead', () => {
    expect(catalog.length).toBeGreaterThan(90);
    expect(catalog.filter(({ key }) => key !== null).length).toBeGreaterThan(60);
  });

  it('everyDisplayedCode_ResolvesToTheDocumentedKey', () => {
    const wrong = catalog
      .filter(({ key }) => key !== null)
      .filter(({ code, key }) => (RETRY_KEYS[code] ?? errorCodeKey(code)) !== key)
      .map(({ code }) => code);

    expect(wrong).toEqual([]);
  });

  it('retryCodes_AreOnlyAnsweredWith429', () => {
    for (const code of Object.keys(RETRY_KEYS)) {
      expect(catalog.find((entry) => entry.code === code)?.statuses).toEqual([429]);
    }
  });

  describe.each(['pt', 'en'] as const)('in %s', (language) => {
    const dictionary = dictionaries[language];

    it('everyDisplayedCode_HasATranslation', () => {
      expect(
        catalog
          .filter(({ key }) => key !== null && !lookup(dictionary, key)?.trim())
          .map(({ code }) => code),
      ).toEqual([]);
    });

    it('codesWithoutAKey_HaveNoTranslation', () => {
      expect(
        catalog
          .filter(({ key }) => key === null)
          .filter(({ code }) => lookup(dictionary, errorCodeKey(code)) !== undefined)
          .map(({ code }) => code),
      ).toEqual([]);
    });
  });
});
