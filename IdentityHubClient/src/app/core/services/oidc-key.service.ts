import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { OidcKeys } from '../models/oidc.models';

@Injectable({ providedIn: 'root' })
export class OidcKeyService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiUrl}/api/oidc/keys`;

  list(): Observable<OidcKeys> {
    return this.http.get<OidcKeys>(this.baseUrl);
  }

  rotate(): Observable<OidcKeys> {
    return this.http.post<OidcKeys>(`${this.baseUrl}/rotate`, {});
  }
}
