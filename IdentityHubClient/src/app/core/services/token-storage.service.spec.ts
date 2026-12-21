import { TestBed } from '@angular/core/testing';
import { buildAuthResponse, buildUser } from '../../../testing/fixtures';
import { useTestEnvironment } from '../../../testing/test-base';
import { SESSION_FLAG_KEY, TokenStorageService, removeLegacyTokens } from './token-storage.service';

const LEGACY_KEYS = ['identityhub.accessToken', 'identityhub.refreshToken', 'identityhub.user'];

function seedLegacySession(): void {
  localStorage.setItem(LEGACY_KEYS[0], 'legacy-access');
  localStorage.setItem(LEGACY_KEYS[1], 'legacy-refresh');
  localStorage.setItem(LEGACY_KEYS[2], JSON.stringify(buildUser()));
}

describe('TokenStorageService', () => {
  useTestEnvironment();

  let setItem: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    setItem = vi.spyOn(Storage.prototype, 'setItem');
  });

  it('save_KeepsTokensOnlyInMemory', () => {
    const service = TestBed.inject(TokenStorageService);
    const response = buildAuthResponse();
    const localSet = vi.spyOn(localStorage, 'setItem');
    const cookie = vi.spyOn(Document.prototype, 'cookie', 'set');
    const indexed = { open: vi.fn() };
    vi.stubGlobal('indexedDB', indexed);

    service.save(response);

    expect(service.getAccessToken()).toBe(response.accessToken);
    expect(service.getExpiresAt()).toBe(Date.parse(response.expiresAt));
    expect(service.user()).toEqual(response.user);
    expect(localStorage.length).toBe(1);
    expect(localStorage.getItem(SESSION_FLAG_KEY)).toBe('1');
    expect(localSet.mock.calls).toEqual([[SESSION_FLAG_KEY, '1']]);
    expect(setItem).not.toHaveBeenCalled();
    expect(sessionStorage.length).toBe(0);
    expect(cookie).not.toHaveBeenCalled();
    expect(document.cookie).toBe('');
    expect(indexed.open).not.toHaveBeenCalled();
    expect(window.name).not.toContain(response.accessToken);
    expect(globalThis.location.href).not.toContain(response.accessToken);
  });

  it('save_WithAnUnreadableExpiry_KeepsTheTokenWithoutIt', () => {
    const service = TestBed.inject(TokenStorageService);

    service.save(buildAuthResponse({ expiresAt: 'soon' }));

    expect(service.getExpiresAt()).toBeNull();
    expect(service.getAccessToken()).not.toBeNull();
  });

  it('save_KeepsThePasswordChangeFlagFromTheResponse', () => {
    const service = TestBed.inject(TokenStorageService);

    service.save(buildAuthResponse({ mustChangePassword: true }));

    expect(service.mustChangePassword()).toBe(true);
  });

  it('clear_ForgetsTheTokenAndDropsTheFlag', () => {
    const service = TestBed.inject(TokenStorageService);
    service.save(buildAuthResponse({ mustChangePassword: true }));

    service.clear();

    expect(service.getAccessToken()).toBeNull();
    expect(service.getExpiresAt()).toBeNull();
    expect(localStorage.length).toBe(0);
    expect(service.user()).toBeNull();
    expect(service.mustChangePassword()).toBe(false);
  });

  it('clear_KeepsUnrelatedPreferences', () => {
    const service = TestBed.inject(TokenStorageService);
    localStorage.setItem('identityhub.lang', 'pt');
    service.save(buildAuthResponse());

    service.clear();

    expect(localStorage.getItem('identityhub.lang')).toBe('pt');
  });

  it('updateUser_ChangesOnlyMemory', () => {
    const service = TestBed.inject(TokenStorageService);
    service.save(buildAuthResponse());
    const localSet = vi.spyOn(localStorage, 'setItem');

    service.updateUser(buildUser({ fullName: 'Renamed' }));

    expect(service.user()?.fullName).toBe('Renamed');
    expect(localSet).not.toHaveBeenCalled();
    expect(setItem).not.toHaveBeenCalled();
  });

  it('startup_NeverRestoresASessionFromStorage', () => {
    seedLegacySession();
    localStorage.setItem(SESSION_FLAG_KEY, '1');

    const service = TestBed.inject(TokenStorageService);

    expect(service.getAccessToken()).toBeNull();
    expect(service.user()).toBeNull();
    expect(service.hasSessionFlag()).toBe(true);
  });

  it('startup_RemovesTheLegacyTokenKeys', () => {
    seedLegacySession();
    localStorage.setItem('identityhub.lang', 'en');

    TestBed.inject(TokenStorageService);

    for (const key of LEGACY_KEYS) {
      expect(localStorage.getItem(key)).toBeNull();
    }
    expect(localStorage.getItem('identityhub.lang')).toBe('en');
  });

  it('removeLegacyTokens_IsIdempotentAndToleratesABrokenStorage', () => {
    seedLegacySession();

    removeLegacyTokens();
    removeLegacyTokens();

    expect(localStorage.length).toBe(0);
    expect(() =>
      removeLegacyTokens({
        removeItem: () => {
          throw new Error('denied');
        },
      } as unknown as Storage),
    ).not.toThrow();
    expect(() => removeLegacyTokens(undefined)).not.toThrow();
  });

  it('hasSessionFlag_OnlyAcceptsTheExactMarker', () => {
    const service = TestBed.inject(TokenStorageService);

    localStorage.setItem(SESSION_FLAG_KEY, 'true');
    expect(service.hasSessionFlag()).toBe(false);

    localStorage.setItem(SESSION_FLAG_KEY, '1');
    expect(service.hasSessionFlag()).toBe(true);
  });

  it('flagHelpers_WhenStorageThrows_DoNotBreakTheSession', () => {
    const service = TestBed.inject(TokenStorageService);
    vi.stubGlobal('localStorage', {
      getItem: () => {
        throw new Error('denied');
      },
      setItem: () => {
        throw new Error('denied');
      },
      removeItem: () => {
        throw new Error('denied');
      },
    });

    expect(() => service.save(buildAuthResponse())).not.toThrow();
    expect(service.hasSessionFlag()).toBe(false);
    expect(() => service.clear()).not.toThrow();
  });
});
