import { TestBed } from '@angular/core/testing';
import { buildAuthResponse, buildUser } from '../../../testing/fixtures';
import { createFakeJwt } from '../../../testing/fake-jwt';
import { useTestEnvironment } from '../../../testing/test-base';
import { TokenStorageService } from './token-storage.service';

function storedSession(accessToken: string, user: string = JSON.stringify(buildUser())): void {
  localStorage.setItem('identityhub.accessToken', accessToken);
  localStorage.setItem('identityhub.refreshToken', 'fake-refresh');
  localStorage.setItem('identityhub.user', user);
}

describe('TokenStorageService', () => {
  useTestEnvironment();

  it('save_PersistsTokensAndUser', () => {
    const service = TestBed.inject(TokenStorageService);
    const response = buildAuthResponse();

    service.save(response);

    expect(service.getAccessToken()).toBe(response.accessToken);
    expect(service.getRefreshToken()).toBe(response.refreshToken);
    expect(JSON.parse(localStorage.getItem('identityhub.user')!)).toEqual(response.user);
    expect(service.user()).toEqual(response.user);
  });

  it('clear_RemovesEverySessionValue', () => {
    const service = TestBed.inject(TokenStorageService);
    service.save(buildAuthResponse({ mustChangePassword: true }));

    service.clear();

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

  it('startup_WithStoredSession_RestoresUser', () => {
    storedSession(createFakeJwt({ sub: 'user-1' }));

    expect(TestBed.inject(TokenStorageService).user()).toEqual(buildUser());
  });

  it('startup_WithoutRefreshToken_HasNoUser', () => {
    storedSession(createFakeJwt());
    localStorage.removeItem('identityhub.refreshToken');

    expect(TestBed.inject(TokenStorageService).user()).toBeNull();
  });

  it('startup_WithCorruptedUser_HasNoUser', () => {
    storedSession(createFakeJwt(), '{not-json');

    expect(TestBed.inject(TokenStorageService).user()).toBeNull();
  });

  it('startup_WithPasswordChangeClaim_RequiresPasswordChange', () => {
    storedSession(createFakeJwt({ sub: 'user-1', pwd_change: 'true' }));

    expect(TestBed.inject(TokenStorageService).mustChangePassword()).toBe(true);
  });

  it('startup_WithNonAsciiClaims_StillReadsPasswordChangeClaim', () => {
    storedSession(createFakeJwt({ name: 'Ânção ÿÿÿ >>>???', pwd_change: 'true' }));

    expect(TestBed.inject(TokenStorageService).mustChangePassword()).toBe(true);
  });

  it.each([
    ['without the claim', createFakeJwt({ sub: 'user-1' })],
    ['with the claim set to false', createFakeJwt({ pwd_change: 'false' })],
    ['that is malformed', 'not-a-jwt'],
  ])('startup_WithToken %s_DoesNotRequirePasswordChange', (_case, token) => {
    storedSession(token);

    expect(TestBed.inject(TokenStorageService).mustChangePassword()).toBe(false);
  });
});
