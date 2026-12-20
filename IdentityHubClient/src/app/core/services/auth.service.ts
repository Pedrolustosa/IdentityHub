import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import {
  Observable,
  Subscription,
  defer,
  finalize,
  of,
  shareReplay,
  tap,
  throwError,
} from 'rxjs';
import {
  AuthResponse,
  ChangePasswordRequest,
  ConfirmEmailRequest,
  ForgotPasswordRequest,
  LoginRequest,
  LoginResponse,
  MessageResponse,
  RegisterRequest,
  RegistrationOptions,
  ResendConfirmationRequest,
  ResetPasswordRequest,
  RoleName,
  TwoFactorLoginCode,
  TwoFactorLoginRequest,
  User,
} from '../models/auth.models';
import { AppConfigService } from './app-config.service';
import { AppLanguage } from './language.service';
import { OidcAuthorizeService } from './oidc-authorize.service';
import { TokenStorageService } from './token-storage.service';

const REFRESH_LOCK = 'identityhub-token-refresh';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly storage = inject(TokenStorageService);
  private readonly oidc = inject(OidcAuthorizeService);
  private readonly config = inject(AppConfigService);
  private refreshInFlight$: Observable<AuthResponse> | null = null;
  private readonly challengeToken = signal<string | null>(null);
  private readonly storageListener = (event: StorageEvent) => this.onStorageEvent(event);

  readonly currentUser = this.storage.user;
  readonly isAuthenticated = computed(() => this.storage.user() !== null);
  readonly mustChangePassword = this.storage.mustChangePassword;
  readonly hasPendingChallenge = computed(() => this.challengeToken() !== null);

  private get baseUrl() {
    return this.config.apiUrl('/api/auth');
  }

  constructor() {
    globalThis.addEventListener?.('storage', this.storageListener);
  }

  login(request: LoginRequest): Observable<LoginResponse> {
    this.challengeToken.set(null);

    return this.http.post<LoginResponse>(`${this.baseUrl}/login`, request).pipe(
      tap((response) => {
        if (response.auth) {
          this.storage.save(response.auth);
        } else if (response.requiresTwoFactor && response.challengeToken) {
          this.challengeToken.set(response.challengeToken);
        }
      }),
    );
  }

  loginTwoFactor(code: TwoFactorLoginCode): Observable<AuthResponse> {
    const challengeToken = this.challengeToken();

    if (!challengeToken) {
      return throwError(() => new Error('No two-factor challenge in progress.'));
    }

    const request: TwoFactorLoginRequest = { ...code, challengeToken };

    return this.http.post<AuthResponse>(`${this.baseUrl}/login/two-factor`, request).pipe(
      tap((response) => {
        this.challengeToken.set(null);
        this.storage.save(response);
      }),
    );
  }

  clearChallenge(): void {
    this.challengeToken.set(null);
  }

  register(request: RegisterRequest): Observable<User | MessageResponse> {
    return this.http.post<User | MessageResponse>(`${this.baseUrl}/register`, request);
  }

  registrationRoles(): Observable<RoleName[]> {
    return this.http.get<RoleName[]>(`${this.baseUrl}/registration-roles`);
  }

  registrationOptions(): Observable<RegistrationOptions> {
    return this.http.get<RegistrationOptions>(`${this.baseUrl}/registration-options`);
  }

  confirmEmail(userId: string, token: string): Observable<void> {
    const request: ConfirmEmailRequest = { userId, token };
    return this.http.post<void>(`${this.baseUrl}/confirm-email`, request);
  }

  resendConfirmation(email: string, language: AppLanguage): Observable<MessageResponse> {
    const request: ResendConfirmationRequest = { email, language };
    return this.http.post<MessageResponse>(`${this.baseUrl}/resend-confirmation`, request);
  }

  changePassword(request: ChangePasswordRequest): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/change-password`, request);
  }

  requirePasswordChange(): void {
    if (!this.isAuthenticated()) {
      return;
    }

    this.storage.requirePasswordChange();

    if (!this.router.url.startsWith('/change-password')) {
      void this.router.navigate(['/change-password']);
    }
  }

  endSessionAfterPasswordChange(returnUrl: string | null): void {
    if (!this.mustChangePassword()) {
      this.oidc.deleteSession().subscribe({ error: () => undefined });
    }

    this.storage.clear();
    void this.router.navigate(['/login'], { queryParams: { passwordChanged: 1, returnUrl } });
  }

  forgotPassword(email: string, language: AppLanguage): Observable<MessageResponse> {
    const request: ForgotPasswordRequest = { email, language };
    return this.http.post<MessageResponse>(`${this.baseUrl}/forgot-password`, request);
  }

  resetPassword(email: string, token: string, newPassword: string): Observable<MessageResponse> {
    const request: ResetPasswordRequest = { email, token, newPassword };
    return this.http.post<MessageResponse>(`${this.baseUrl}/reset-password`, request);
  }

  refreshToken(rejectedAccessToken?: string | null): Observable<AuthResponse> {
    this.refreshInFlight$ ??= defer(() =>
      this.createRefresh$(rejectedAccessToken ?? null),
    ).pipe(
      finalize(() => (this.refreshInFlight$ = null)),
      shareReplay(1),
    );

    return this.refreshInFlight$;
  }

  setUser(user: User): void {
    this.storage.updateUser(user);
  }

  hasRole(...roles: string[]): boolean {
    const user = this.storage.user();
    return !!user && roles.some((role) => user.roles.includes(role));
  }

  logout(returnUrl?: string): void {
    const refreshToken = this.storage.getRefreshToken();

    if (this.storage.getAccessToken() && !this.mustChangePassword()) {
      this.oidc.deleteSession().subscribe({ error: () => undefined });
    }

    if (!refreshToken) {
      this.clearSession(returnUrl);
      return;
    }

    this.http
      .post<void>(`${this.baseUrl}/logout`, { refreshToken })
      .pipe(finalize(() => this.clearSession(returnUrl)))
      .subscribe({ error: () => undefined });
  }

  clearSession(returnUrl?: string, notice?: string): void {
    this.storage.clear();
    const queryParams: Record<string, string> = {};

    if (returnUrl) {
      queryParams['returnUrl'] = returnUrl;
    }

    if (notice) {
      queryParams[notice] = '1';
    }

    void this.router.navigate(
      ['/login'],
      Object.keys(queryParams).length > 0 ? { queryParams } : {},
    );
  }

  private createRefresh$(rejectedAccessToken: string | null): Observable<AuthResponse> {
    const attempt$ = defer(() => {
      const storedAccess = this.storage.getAccessToken();

      if (
        rejectedAccessToken &&
        storedAccess &&
        storedAccess !== rejectedAccessToken &&
        !isAccessTokenExpired(storedAccess)
      ) {
        try {
          return of(this.authResponseFromStorage(storedAccess));
        } catch (error) {
          return throwError(() => error);
        }
      }

      const refreshToken = this.storage.getRefreshToken();

      if (!refreshToken) {
        return throwError(() => new Error('No refresh token available.'));
      }

      return this.http
        .post<AuthResponse>(`${this.baseUrl}/refresh-token`, { refreshToken })
        .pipe(tap((response) => this.storage.save(response)));
    });

    return this.withRefreshLock(attempt$);
  }

  private withRefreshLock(source$: Observable<AuthResponse>): Observable<AuthResponse> {
    const locks = globalThis.navigator?.locks;

    if (!locks?.request) {
      return source$;
    }

    return new Observable<AuthResponse>((subscriber) => {
      let inner: Subscription | undefined;
      locks
        .request(
          REFRESH_LOCK,
          () =>
            new Promise<void>((resolve, reject) => {
              inner = source$.subscribe({
                next: (value) => subscriber.next(value),
                error: (error) => {
                  subscriber.error(error);
                  reject(error);
                },
                complete: () => {
                  subscriber.complete();
                  resolve();
                },
              });
            }),
        )
        .catch((error: unknown) => {
          if (!subscriber.closed) {
            subscriber.error(error);
          }
        });

      return () => inner?.unsubscribe();
    });
  }

  private authResponseFromStorage(accessToken: string): AuthResponse {
    const refreshToken = this.storage.getRefreshToken();
    const user = this.storage.user();

    if (!refreshToken || !user) {
      throw new Error('No refresh token available.');
    }

    return {
      accessToken,
      refreshToken,
      expiresAt: new Date(Date.now() + 60_000).toISOString(),
      user,
      mustChangePassword: this.storage.mustChangePassword(),
    };
  }

  private onStorageEvent(event: StorageEvent): void {
    if (
      (event.storageArea != null && event.storageArea !== localStorage) ||
      !this.storage.isOurStorageKey(event.key)
    ) {
      return;
    }

    const hadSession = this.storage.user() !== null;
    this.storage.syncFromStorage();
    const hasSession = this.storage.getRefreshToken() !== null && this.storage.user() !== null;

    if (hadSession && !hasSession) {
      void this.router.navigate(['/login']);
    }
  }
}

export function isAccessTokenExpired(token: string, nowMs = Date.now()): boolean {
  try {
    const payload = token.split('.')[1];

    if (!payload) {
      return true;
    }

    const json = atob(payload.replace(/-/g, '+').replace(/_/g, '/'));
    const exp = (JSON.parse(json) as { exp?: unknown }).exp;

    if (typeof exp !== 'number') {
      return false;
    }

    return exp * 1000 <= nowMs;
  } catch {
    return true;
  }
}
