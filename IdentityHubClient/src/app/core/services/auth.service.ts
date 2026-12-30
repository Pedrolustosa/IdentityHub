import { HttpClient } from '@angular/common/http';
import { DestroyRef, Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import {
  EMPTY,
  Observable,
  Subject,
  Subscription,
  defer,
  filter,
  finalize,
  map,
  of,
  shareReplay,
  take,
  takeUntil,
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
import { isSessionEndingRefreshFailure } from '../utils/refresh-error';

export const REFRESH_LOCK = 'identityhub-token-refresh';
export const SESSION_CHANNEL = 'identityhub-session';

export type SessionState = 'unknown' | 'authenticated' | 'anonymous' | 'unavailable';

type SessionMessage = { type: 'logout' } | { type: 'token-refreshed'; response: AuthResponse };

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly storage = inject(TokenStorageService);
  private readonly oidc = inject(OidcAuthorizeService);
  private readonly config = inject(AppConfigService);
  private refreshInFlight$: Observable<AuthResponse> | null = null;
  private readonly challengeToken = signal<string | null>(null);
  private readonly restore = signal<'unknown' | 'unavailable' | null>(
    this.storage.user() === null && this.storage.hasSessionFlag() ? 'unknown' : null,
  );
  private readonly restoreChanges = new Subject<void>();
  private readonly sessionEnded = new Subject<void>();
  private sessionEpoch = 0;
  private readonly channel = this.openChannel();

  readonly sessionState = computed<SessionState>(() =>
    this.storage.user() !== null ? 'authenticated' : (this.restore() ?? 'anonymous'),
  );

  constructor() {
    inject(DestroyRef).onDestroy(() => this.channel?.close());
  }

  readonly currentUser = this.storage.user;
  readonly isAuthenticated = computed(() => this.storage.user() !== null);
  readonly mustChangePassword = this.storage.mustChangePassword;
  readonly hasPendingChallenge = computed(() => this.challengeToken() !== null);

  private get baseUrl() {
    return this.config.apiUrl('/api/auth');
  }

  login(request: LoginRequest): Observable<LoginResponse> {
    this.challengeToken.set(null);

    return this.http.post<LoginResponse>(`${this.baseUrl}/login`, request).pipe(
      tap((response) => {
        if (response.auth) {
          this.save(response.auth);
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
        this.save(response);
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

    this.endLocalSession();
    this.broadcast({ type: 'logout' });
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
    if (this.refreshInFlight$) {
      return this.refreshInFlight$;
    }

    const request$: Observable<AuthResponse> = defer(() =>
      this.createRefresh$(rejectedAccessToken ?? null),
    ).pipe(
      finalize(() => {
        if (this.refreshInFlight$ === request$) {
          this.refreshInFlight$ = null;
        }
      }),
      shareReplay(1),
    );
    this.refreshInFlight$ = request$;

    return request$;
  }

  restoreSession(): void {
    if (this.storage.user() !== null || !this.storage.hasSessionFlag()) {
      this.setRestore(null);
      return;
    }

    this.setRestore('unknown');
    this.refreshToken().subscribe({
      error: (error: unknown) => {
        if (isSessionEndingRefreshFailure(error)) {
          this.endLocalSession();
          return;
        }

        this.setRestore('unavailable');
      },
    });
  }

  whenSessionSettled(): Observable<void> {
    return defer(() =>
      this.isSessionSettled()
        ? of(undefined)
        : this.restoreChanges.pipe(
            filter(() => this.isSessionSettled()),
            take(1),
            map(() => undefined),
          ),
    );
  }

  isSessionSettled(): boolean {
    const state = this.sessionState();
    return state === 'authenticated' || state === 'anonymous';
  }

  setUser(user: User): void {
    this.storage.updateUser(user);
  }

  hasRole(...roles: string[]): boolean {
    const user = this.storage.user();
    return !!user && roles.some((role) => user.roles.includes(role));
  }

  logout(returnUrl?: string): void {
    if (this.storage.getAccessToken() && !this.mustChangePassword()) {
      this.oidc.deleteSession().subscribe({ error: () => undefined });
    }

    this.http.post<void>(`${this.baseUrl}/logout`, null).subscribe({ error: () => undefined });
    this.broadcast({ type: 'logout' });
    this.clearSession(returnUrl);
  }

  clearSession(returnUrl?: string, notice?: string): void {
    this.endLocalSession();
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

  private endLocalSession(): void {
    this.storage.clear();
    this.sessionEpoch++;
    this.refreshInFlight$ = null;
    this.sessionEnded.next();
    this.setRestore(null);
  }

  private save(response: AuthResponse): void {
    this.storage.save(response);
    this.setRestore(null);
  }

  private setRestore(state: 'unknown' | 'unavailable' | null): void {
    this.restore.set(state);
    this.restoreChanges.next();
  }

  private createRefresh$(rejectedAccessToken: string | null): Observable<AuthResponse> {
    const epoch = this.sessionEpoch;
    const attempt$ = defer(() => {
      if (epoch !== this.sessionEpoch) {
        return EMPTY;
      }

      const current = this.storage.getAccessToken();

      if (
        rejectedAccessToken &&
        current &&
        current !== rejectedAccessToken &&
        !isAccessTokenExpired(current)
      ) {
        const user = this.storage.user();

        if (user) {
          return of(this.currentResponse(current, user));
        }
      }

      return this.http.post<AuthResponse>(`${this.baseUrl}/refresh-token`, null).pipe(
        takeUntil(this.sessionEnded),
        tap((response) => {
          this.save(response);
          this.broadcast({ type: 'token-refreshed', response });
        }),
      );
    });

    return this.withRefreshLock(attempt$);
  }

  private currentResponse(accessToken: string, user: User): AuthResponse {
    const expiresAt = this.storage.getExpiresAt();

    return {
      accessToken,
      expiresAt: new Date(expiresAt ?? Date.now() + 60_000).toISOString(),
      user,
      mustChangePassword: this.storage.mustChangePassword(),
    };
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

  private openChannel(): BroadcastChannel | null {
    if (typeof globalThis.BroadcastChannel !== 'function') {
      return null;
    }

    try {
      const channel = new BroadcastChannel(SESSION_CHANNEL);
      channel.onmessage = (event: MessageEvent<SessionMessage>) => this.onMessage(event.data);
      return channel;
    } catch {
      return null;
    }
  }

  private broadcast(message: SessionMessage): void {
    try {
      this.channel?.postMessage(message);
    } catch {
      return;
    }
  }

  private onMessage(message: SessionMessage | null | undefined): void {
    if (message?.type === 'logout') {
      if (this.sessionState() !== 'anonymous') {
        this.endLocalSession();
        void this.router.navigate(['/login']);
      }
      return;
    }

    if (
      message?.type === 'token-refreshed' &&
      isAuthResponse(message.response) &&
      this.sessionState() !== 'anonymous'
    ) {
      this.save(message.response);
    }
  }
}

function isAuthResponse(value: unknown): value is AuthResponse {
  const candidate = value as Partial<AuthResponse> | null;

  return (
    typeof candidate?.accessToken === 'string' &&
    typeof candidate.expiresAt === 'string' &&
    typeof candidate.user === 'object' &&
    candidate.user !== null
  );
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
