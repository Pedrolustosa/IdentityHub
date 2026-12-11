import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, finalize, shareReplay, tap, throwError } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  AuthResponse,
  ForgotPasswordRequest,
  LoginRequest,
  MessageResponse,
  RegisterRequest,
  ResetPasswordRequest,
  User,
} from '../models/auth.models';
import { AppLanguage } from './language.service';
import { TokenStorageService } from './token-storage.service';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly storage = inject(TokenStorageService);
  private readonly baseUrl = `${environment.apiUrl}/api/auth`;
  private refreshInFlight$: Observable<AuthResponse> | null = null;

  readonly currentUser = this.storage.user;
  readonly isAuthenticated = computed(() => this.storage.user() !== null);

  login(request: LoginRequest): Observable<AuthResponse> {
    return this.http
      .post<AuthResponse>(`${this.baseUrl}/login`, request)
      .pipe(tap((response) => this.storage.save(response)));
  }

  register(request: RegisterRequest): Observable<User> {
    return this.http.post<User>(`${this.baseUrl}/register`, request);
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

  logout(): void {
    const refreshToken = this.storage.getRefreshToken();

    if (!refreshToken) {
      this.clearSession();
      return;
    }

    this.http
      .post<void>(`${this.baseUrl}/logout`, { refreshToken })
      .pipe(finalize(() => this.clearSession()))
      .subscribe({ error: () => undefined });
  }

  clearSession(): void {
    this.storage.clear();
    void this.router.navigate(['/login']);
  }
}
