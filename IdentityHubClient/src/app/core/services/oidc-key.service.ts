import { HttpClient } from '@angular/common/http';
import { AppConfigService } from './app-config.service';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { OidcKeys } from '../models/oidc.models';

@Injectable({ providedIn: 'root' })
export class OidcKeyService {
  private readonly http = inject(HttpClient);
  private readonly config = inject(AppConfigService);
  private get baseUrl() {
    return this.config.apiUrl('/api/oidc/keys');
  }

  list(): Observable<OidcKeys> {
    return this.http.get<OidcKeys>(this.baseUrl);
  }

  rotate(): Observable<OidcKeys> {
    return this.http.post<OidcKeys>(`${this.baseUrl}/rotate`, {});
  }
}
