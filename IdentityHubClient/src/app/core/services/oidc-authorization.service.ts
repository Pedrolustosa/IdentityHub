import { HttpClient } from '@angular/common/http';
import { AppConfigService } from './app-config.service';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { OidcAuthorization } from '../models/oidc.models';

@Injectable({ providedIn: 'root' })
export class OidcAuthorizationService {
  private readonly http = inject(HttpClient);
  private readonly config = inject(AppConfigService);
  private get baseUrl() {
    return this.config.apiUrl('/api/oidc/my-authorizations');
  }

  list(): Observable<OidcAuthorization[]> {
    return this.http.get<OidcAuthorization[]>(this.baseUrl);
  }

  revoke(id: string): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${encodeURIComponent(id)}`);
  }
}
