import { Injectable, signal } from '@angular/core';
import { AuthResponse, User } from '../models/auth.models';

export const ACCESS_TOKEN_KEY = 'identityhub.accessToken';
export const REFRESH_TOKEN_KEY = 'identityhub.refreshToken';
export const USER_KEY = 'identityhub.user';
const PASSWORD_CHANGE_CLAIM = 'pwd_change';

@Injectable({ providedIn: 'root' })
export class TokenStorageService {
  private readonly userState = signal<User | null>(this.readUser());

  private readonly passwordChangeState = signal(this.readPasswordChangeClaim());

  readonly user = this.userState.asReadonly();
  readonly mustChangePassword = this.passwordChangeState.asReadonly();

  getAccessToken(): string | null {
    return localStorage.getItem(ACCESS_TOKEN_KEY);
  }

  getRefreshToken(): string | null {
    return localStorage.getItem(REFRESH_TOKEN_KEY);
  }

  save(response: AuthResponse): void {
    localStorage.setItem(ACCESS_TOKEN_KEY, response.accessToken);
    localStorage.setItem(REFRESH_TOKEN_KEY, response.refreshToken);
    this.passwordChangeState.set(response.mustChangePassword);
    this.updateUser(response.user);
  }

  requirePasswordChange(): void {
    this.passwordChangeState.set(true);
  }

  updateUser(user: User): void {
    localStorage.setItem(USER_KEY, JSON.stringify(user));
    this.userState.set(user);
  }

  clear(): void {
    localStorage.removeItem(ACCESS_TOKEN_KEY);
    localStorage.removeItem(REFRESH_TOKEN_KEY);
    localStorage.removeItem(USER_KEY);
    this.userState.set(null);
    this.passwordChangeState.set(false);
  }

  syncFromStorage(): void {
    this.userState.set(this.readUser());
    this.passwordChangeState.set(this.readPasswordChangeClaim());
  }

  isOurStorageKey(key: string | null): boolean {
    return (
      key === null ||
      key === ACCESS_TOKEN_KEY ||
      key === REFRESH_TOKEN_KEY ||
      key === USER_KEY
    );
  }

  private readPasswordChangeClaim(): boolean {
    try {
      const payload = this.getAccessToken()?.split('.')[1];
      const json = payload ? atob(payload.replace(/-/g, '+').replace(/_/g, '/')) : '{}';
      return (JSON.parse(json) as Record<string, unknown>)[PASSWORD_CHANGE_CLAIM] === 'true';
    } catch {
      return false;
    }
  }

  private readUser(): User | null {
    try {
      const raw = localStorage.getItem(USER_KEY);
      return raw && localStorage.getItem(REFRESH_TOKEN_KEY) ? (JSON.parse(raw) as User) : null;
    } catch {
      return null;
    }
  }
}
