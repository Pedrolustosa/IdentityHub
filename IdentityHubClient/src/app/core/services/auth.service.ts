import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, finalize, shareReplay, tap, throwError } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  AuthResponse,
  ChangePasswordRequest,
  ForgotPasswordRequest,
  LoginRequest,
  LoginResponse,
  MessageResponse,
  RegisterRequest,
  ResetPasswordRequest,
  RoleName,
  TwoFactorLoginCode,
  TwoFactorLoginRequest,
  User,
} from '../models/auth.models';
import { AppLanguage } from './language.service';
import { OidcAuthorizeService } from './oidc-authorize.service';
import { TokenStorageService } from './token-storage.service';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly storage = inject(TokenStorageService);
  private readonly oidc = inject(OidcAuthorizeService);
  private readonly baseUrl = `${environment.apiUrl}/api/auth`;
  private refreshInFlight$: Observable<AuthResponse> | null = null;
  private readonly challengeToken = signal<string | null>(null);

  readonly currentUser = this.storage.user;
  readonly isAuthenticated = computed(() => this.storage.user() !== null);
  readonly mustChangePassword = this.storage.mustChangePassword;
  readonly hasPendingChallenge = computed(() => this.challengeToken() !== null);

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

  register(request: RegisterRequest): Observable<User> {
    return this.http.post<User>(`${this.baseUrl}/register`, request);
  }

  registrationRoles(): Observable<RoleName[]> {
    return this.http.get<RoleName[]>(`${this.baseUrl}/registration-roles`);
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

  refreshToken(): Observable<AuthResponse> {
    const refreshToken = this.storage.getRefreshToken();

    if (!refreshToken) {
      return throwError(() => new Error('No refresh token available.'));
    }

    this.refreshInFlight$ ??= this.http
      .post<AuthResponse>(`${this.baseUrl}/refresh-token`, { refreshToken })
      .pipe(
        tap((response) => this.storage.save(response)),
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

  clearSession(returnUrl?: string): void {
    this.storage.clear();
    void this.router.navigate(['/login'], returnUrl ? { queryParams: { returnUrl } } : {});
  }
}
