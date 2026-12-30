import { getInitialLanguage } from '../services/language.service';
import { getInitialTheme } from '../services/theme.service';
import { readStorage, writeStorage } from './browser-storage';

describe('browser storage', () => {
  afterEach(() => vi.restoreAllMocks());

  it('blockedStorage_FallsBackToTheDefaults', () => {
    vi.spyOn(globalThis, 'localStorage', 'get').mockImplementation(() => {
      throw new DOMException('Blocked', 'SecurityError');
    });

    expect(readStorage('key')).toBeNull();
    expect(() => writeStorage('key', 'value')).not.toThrow();
    expect(['pt', 'en']).toContain(getInitialLanguage());
    expect(['light', 'dark']).toContain(getInitialTheme());
  });
});
