import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { AppConfigError, AppConfigService, parseAppConfig } from './app-config.service';

describe('AppConfigService', () => {
  let fetchMock: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    fetchMock = vi.fn();
    vi.stubGlobal('fetch', fetchMock);
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('parseAppConfig_WithAbsoluteUrl_AcceptsAndStripsTrailingSlash', () => {
    expect(parseAppConfig({ apiUrl: 'https://api.example.test/' })).toEqual({
      apiUrl: 'https://api.example.test',
    });
  });

  it('parseAppConfig_WithEmptyApiUrl_AcceptsSameOriginMode', () => {
    expect(parseAppConfig({ apiUrl: '' })).toEqual({ apiUrl: '' });
  });

  it.each([
    [{ apiUrl: 'javascript:alert(1)' }, 'http or https'],
    ['not-an-object', 'JSON object'],
    [{}, 'missing apiUrl'],
    [{ apiUrl: 12 }, 'must be a string'],
  ])('parseAppConfig_WithInvalidInput_Rejects %#', (body, messagePart) => {
    expect(() => parseAppConfig(body)).toThrow(AppConfigError);
    expect(() => parseAppConfig(body)).toThrow(messagePart);
  });

  it('load_FetchesConfigWithNoStoreAndNgswBypass', async () => {
    fetchMock.mockResolvedValue({
      ok: true,
      json: async () => ({ apiUrl: 'https://api.example.test' }),
    });

    const service = new AppConfigService();
    await service.load();

    expect(fetchMock).toHaveBeenCalledExactlyOnceWith('/config.json?ngsw-bypass=true', {
      cache: 'no-store',
    });
    expect(service.apiUrl('/api/users')).toBe('https://api.example.test/api/users');
  });

  it('load_WithEmptyApiUrl_BuildsRelativePaths', async () => {
    fetchMock.mockResolvedValue({
      ok: true,
      json: async () => ({ apiUrl: '' }),
    });

    const service = new AppConfigService();
    await service.load();

    expect(service.apiUrl('/api/users')).toBe('/api/users');
    expect(service.isApiRequest('/api/users')).toBe(true);
    expect(service.isApiRequest('https://evil.example.test/api/users')).toBe(false);
  });

  it('load_WithNetworkFailure_Rejects', async () => {
    fetchMock.mockRejectedValue(new TypeError('Failed to fetch'));

    await expect(new AppConfigService().load()).rejects.toBeInstanceOf(AppConfigError);
  });

  it('load_WithInvalidJson_Rejects', async () => {
    fetchMock.mockResolvedValue({
      ok: true,
      json: async () => {
        throw new SyntaxError('Unexpected token');
      },
    });

    await expect(new AppConfigService().load()).rejects.toBeInstanceOf(AppConfigError);
  });

  it('isApiRequest_WithAbsoluteBase_OnlyMatchesConfiguredOrigin', async () => {
    const service = new AppConfigService();
    service.useForTests('https://api.example.test');

    expect(service.isApiRequest('https://api.example.test/api/users')).toBe(true);
    expect(service.isApiRequest('https://api.example.test')).toBe(true);
    expect(service.isApiRequest('https://other.example.test/api/users')).toBe(false);
    expect(service.isApiRequest('/api/users')).toBe(false);
  });
});
