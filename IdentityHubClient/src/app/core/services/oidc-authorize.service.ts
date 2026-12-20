import { HttpClient } from '@angular/common/http';
import { AppConfigService } from './app-config.service';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { AuthorizeInfo } from '../models/oidc.models';

@Injectable({ providedIn: 'root' })
export class OidcAuthorizeService {
  private readonly http = inject(HttpClient);
  private readonly config = inject(AppConfigService);
  private get baseUrl() {
    return this.config.apiUrl('/api/oidc');
  }

  createSession(): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/session`, {}, { withCredentials: true });
  }

  deleteSession(): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/session`, { withCredentials: true });
  }

  authorizeInfo(query: string): Observable<AuthorizeInfo> {
    return this.http.get<AuthorizeInfo>(`${this.baseUrl}/authorize-info${query}`);
  }

  grant(clientId: string, scopes: string[]): Observable<void> {
    return this.http.post<void>(
      `${this.baseUrl}/consents`,
      { clientId, scopes },
      { withCredentials: true },
    );
  }

  deny(query: string): Observable<{ redirectUrl: string }> {
    return this.http.post<{ redirectUrl: string }>(
      `${this.baseUrl}/consents/deny${query}`,
      {},
      { withCredentials: true },
    );
  }

  connectUrl(query: string): string {
    return `${this.config.apiUrl('/connect/authorize')}${query}`;
  }
}
