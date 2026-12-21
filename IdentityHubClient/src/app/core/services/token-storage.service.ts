import { Injectable, signal } from '@angular/core';
import { AuthResponse, User } from '../models/auth.models';

export const SESSION_FLAG_KEY = 'identityhub.session';

const LEGACY_TOKEN_KEYS = [
  'identityhub.accessToken',
  'identityhub.refreshToken',
  'identityhub.user',
] as const;

export function removeLegacyTokens(storage: Storage | undefined = globalThis.localStorage): void {
  try {
    for (const key of LEGACY_TOKEN_KEYS) {
      storage?.removeItem(key);
    }
  } catch {
    return;
  }
}

@Injectable({ providedIn: 'root' })
export class TokenStorageService {
  private accessToken: string | null = null;
  private expiresAtMs: number | null = null;

  private readonly userState = signal<User | null>(null);
  private readonly passwordChangeState = signal(false);

  readonly user = this.userState.asReadonly();
  readonly mustChangePassword = this.passwordChangeState.asReadonly();

  constructor() {
    removeLegacyTokens();
  }

  getAccessToken(): string | null {
    return this.accessToken;
  }

  getExpiresAt(): number | null {
    return this.expiresAtMs;
  }

  save(response: AuthResponse): void {
    const expiresAt = Date.parse(response.expiresAt);

    this.accessToken = response.accessToken;
    this.expiresAtMs = Number.isNaN(expiresAt) ? null : expiresAt;
    this.passwordChangeState.set(response.mustChangePassword);
    this.userState.set(response.user);
    writeSessionFlag(true);
  }

  requirePasswordChange(): void {
    this.passwordChangeState.set(true);
  }

  updateUser(user: User): void {
    this.userState.set(user);
  }

  clear(): void {
    this.accessToken = null;
    this.expiresAtMs = null;
    this.userState.set(null);
    this.passwordChangeState.set(false);
    writeSessionFlag(false);
  }

  hasSessionFlag(): boolean {
    try {
      return globalThis.localStorage?.getItem(SESSION_FLAG_KEY) === '1';
    } catch {
      return false;
    }
  }
}

function writeSessionFlag(present: boolean): void {
  try {
    if (present) {
      globalThis.localStorage?.setItem(SESSION_FLAG_KEY, '1');
    } else {
      globalThis.localStorage?.removeItem(SESSION_FLAG_KEY);
    }
  } catch {
    return;
  }
}
