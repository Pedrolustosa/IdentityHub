import { Injectable, signal } from '@angular/core';
import { AuthResponse, User } from '../models/auth.models';

const ACCESS_TOKEN_KEY = 'identityhub.accessToken';
const REFRESH_TOKEN_KEY = 'identityhub.refreshToken';
const USER_KEY = 'identityhub.user';

@Injectable({ providedIn: 'root' })
export class TokenStorageService {
  private readonly userState = signal<User | null>(this.readUser());

  readonly user = this.userState.asReadonly();

  getAccessToken(): string | null {
    return localStorage.getItem(ACCESS_TOKEN_KEY);
  }

  getRefreshToken(): string | null {
    return localStorage.getItem(REFRESH_TOKEN_KEY);
  }

  save(response: AuthResponse): void {
    localStorage.setItem(ACCESS_TOKEN_KEY, response.accessToken);
    localStorage.setItem(REFRESH_TOKEN_KEY, response.refreshToken);
    this.updateUser(response.user);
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
