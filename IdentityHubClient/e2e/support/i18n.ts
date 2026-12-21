import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { I18N_DIR } from './env.mjs';

type Translations = { readonly [key: string]: string | Translations };

const catalogs = new Map<string, Translations>();

function catalog(language: string): Translations {
  let loaded = catalogs.get(language);
  if (!loaded) {
    loaded = JSON.parse(readFileSync(join(I18N_DIR, `${language}.json`), 'utf8')) as Translations;
    catalogs.set(language, loaded);
  }
  return loaded;
}

export function translate(
  language: 'pt' | 'en',
  key: string,
  params: Readonly<Record<string, string | number>> = {},
): string {
  let node: string | Translations | undefined = catalog(language);
  for (const part of key.split('.')) {
    node = typeof node === 'object' ? node[part] : undefined;
  }
  if (typeof node !== 'string') {
    throw new Error(`Translation key not found in ${language}.json: ${key}`);
  }
  return node.replace(/\{\{\s*(\w+)\s*\}\}/g, (match, name: string) =>
    name in params ? String(params[name]) : match,
  );
}

export function t(key: string, params?: Readonly<Record<string, string | number>>): string {
  return translate('pt', key, params);
}

export function en(key: string, params?: Readonly<Record<string, string | number>>): string {
  return translate('en', key, params);
}
