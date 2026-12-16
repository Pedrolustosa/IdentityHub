import { Injectable, signal } from '@angular/core';

export interface AppConfig {
  readonly apiUrl: string;
}

export class AppConfigError extends Error {
  constructor(message: string, cause?: unknown) {
    super(message, cause !== undefined ? { cause } : undefined);
    this.name = 'AppConfigError';
  }
}

@Injectable({ providedIn: 'root' })
export class AppConfigService {
  private readonly loaded = signal<AppConfig | null>(null);

  readonly config = this.loaded.asReadonly();

  apiUrl(path: string): string {
    const base = this.requireConfig().apiUrl;
    const normalized = path.startsWith('/') ? path : `/${path}`;
    return base ? `${base}${normalized}` : normalized;
  }

  isApiRequest(url: string): boolean {
    const base = this.requireConfig().apiUrl;

    if (!base) {
      if (url.startsWith('/')) {
        return true;
      }

      try {
        return new URL(url, globalThis.location?.origin).origin === globalThis.location.origin;
      } catch {
        return false;
      }
    }

    return url === base || url.startsWith(`${base}/`);
  }

  async load(): Promise<void> {
    let response: Response;

    try {
      response = await fetch('/config.json?ngsw-bypass=true', { cache: 'no-store' });
    } catch (cause) {
      throw new AppConfigError('Failed to fetch application config.', cause);
    }

    if (!response.ok) {
      throw new AppConfigError(`Failed to fetch application config: HTTP ${response.status}.`);
    }

    let body: unknown;

    try {
      body = await response.json();
    } catch (cause) {
      throw new AppConfigError('Application config is not valid JSON.', cause);
    }

    this.loaded.set(parseAppConfig(body));
  }

  useForTests(apiUrl: string): void {
    this.loaded.set(parseAppConfig({ apiUrl }));
  }

  private requireConfig(): AppConfig {
    const config = this.loaded();

    if (!config) {
      throw new AppConfigError('Application config has not been loaded.');
    }

    return config;
  }
}

export function parseAppConfig(body: unknown): AppConfig {
  if (body === null || typeof body !== 'object' || Array.isArray(body)) {
    throw new AppConfigError('Application config must be a JSON object.');
  }

  if (!('apiUrl' in body)) {
    throw new AppConfigError('Application config is missing apiUrl.');
  }

  const apiUrl = (body as { apiUrl: unknown }).apiUrl;

  if (typeof apiUrl !== 'string') {
    throw new AppConfigError('Application config apiUrl must be a string.');
  }

  if (apiUrl === '') {
    return { apiUrl: '' };
  }

  let parsed: URL;

  try {
    parsed = new URL(apiUrl);
  } catch (cause) {
    throw new AppConfigError('Application config apiUrl must be an absolute URL.', cause);
  }

  if (parsed.protocol !== 'http:' && parsed.protocol !== 'https:') {
    throw new AppConfigError('Application config apiUrl must use http or https.');
  }

  return { apiUrl: apiUrl.replace(/\/+$/, '') };
}
