import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { AccessRequestStatuses } from './models/access-request.models';
import { ScenarioChangeTypes } from './models/access.models';
import { OidcScopeNames } from './models/oidc.models';
import { PermissionNames } from './models/role.models';

type Dictionary = { [key: string]: string | Dictionary };

const PERMISSIONS: readonly string[] = Object.values(PermissionNames);
const FILE_NAMES = /\.(webp|jpg)$/;

function readDictionary(language: string): Dictionary {
  return JSON.parse(
    readFileSync(join(process.cwd(), 'public', 'i18n', `${language}.json`), 'utf8'),
  ) as Dictionary;
}

function flatten(dictionary: Dictionary, prefix = ''): Map<string, string> {
  return new Map(
    Object.entries(dictionary).flatMap(([key, value]): [string, string][] =>
      typeof value === 'string' ? [[prefix + key, value]] : [...flatten(value, `${prefix}${key}.`)],
    ),
  );
}

function readSources(): string {
  const root = join(process.cwd(), 'src', 'app');

  return readdirSync(root, { recursive: true, encoding: 'utf8' })
    .filter((file) => /\.(ts|html)$/.test(file) && !file.endsWith('.spec.ts'))
    .map((file) => readFileSync(join(root, file), 'utf8'))
    .join('\n');
}

function placeholders(text: string | undefined): string {
  return [...(text ?? '').matchAll(/\{\{\s*(\w+)\s*\}\}/g)]
    .map(([, name]) => name)
    .sort()
    .join();
}

describe('i18n keys', () => {
  const flat = { pt: flatten(readDictionary('pt')), en: flatten(readDictionary('en')) };
  const namespaces = [
    ...new Set([...flat.pt.keys(), ...flat.en.keys()].map((key) => key.split('.')[0])),
  ].join('|');
  const sources = readSources();
  const literals = [
    ...sources.matchAll(new RegExp(`['"\`]((?:${namespaces})(?:\\.\\w+)+)['"\`]`, 'g')),
  ]
    .map(([, key]) => key)
    .filter((key) => !PERMISSIONS.includes(key) && !FILE_NAMES.test(key));
  const prefixes = [
    ...sources.matchAll(
      new RegExp(`['"\`]((?:${namespaces})(?:\\.\\w+)*\\.)(?:['"\`]|\\$\\{)`, 'g'),
    ),
  ].map(([, prefix]) => prefix);

  it('bothFiles_HaveTheSameKeys', () => {
    expect([...flat.pt.keys()].sort()).toEqual([...flat.en.keys()].sort());
  });

  it('bothFiles_HaveTheSamePlaceholders', () => {
    const different = [...flat.pt].filter(
      ([key, text]) => placeholders(text) !== placeholders(flat.en.get(key)),
    );

    expect(different.map(([key]) => key)).toEqual([]);
  });

  describe.each(['pt', 'en'] as const)('in %s', (language) => {
    const keys = flat[language];

    it('everyText_IsFilled', () => {
      expect([...keys].filter(([, text]) => !text.trim())).toEqual([]);
    });

    it('everyKeyUsedInTheCode_Exists', () => {
      expect(literals.length).toBeGreaterThan(300);
      expect(literals.filter((key) => !keys.has(key))).toEqual([]);
    });

    it('everyDynamicPrefixUsedInTheCode_HasKeys', () => {
      expect(prefixes.length).toBeGreaterThan(20);
      expect(
        prefixes.filter((prefix) => ![...keys.keys()].some((key) => key.startsWith(prefix))),
      ).toEqual([]);
    });

    it.each<[string, readonly string[]]>([
      ['permissions.items.', PERMISSIONS],
      ['permissions.descriptions.', PERMISSIONS],
      ['accessRequests.status.', [...AccessRequestStatuses, 'Active']],
      ['access.changes.', ScenarioChangeTypes],
      [
        'oidc.scopes.',
        OidcScopeNames.flatMap((scope) => [`${scope}.name`, `${scope}.description`]),
      ],
      ['apiKeys.status.', ['Active', 'Expired', 'Revoked']],
      ['apiKeys.scope.', ['ReadOnly', 'FullAccess']],
      ['roles.', ['Admin', 'User']],
    ])('everyValueShownThrough %s_HasATranslation', (prefix, values) => {
      expect(values.filter((value) => !keys.has(prefix + value))).toEqual([]);
    });
  });
});
