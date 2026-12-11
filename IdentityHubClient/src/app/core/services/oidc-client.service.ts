import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  CreateOidcClientRequest,
  OidcClient,
  OidcClientDetail,
  OidcClientSecretResponse,
  UpdateOidcClientRequest,
} from '../models/oidc.models';

@Injectable({ providedIn: 'root' })
export class OidcClientService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiUrl}/api/oidc/clients`;

  list(): Observable<OidcClient[]> {
    return this.http.get<OidcClient[]>(this.baseUrl);
  }

  get(id: string): Observable<OidcClientDetail> {
    return this.http.get<OidcClientDetail>(`${this.baseUrl}/${encodeURIComponent(id)}`);
  }

  create(request: CreateOidcClientRequest): Observable<OidcClientSecretResponse> {
    return this.http.post<OidcClientSecretResponse>(this.baseUrl, request);
  }

  update(id: string, request: UpdateOidcClientRequest): Observable<OidcClient> {
    return this.http.put<OidcClient>(`${this.baseUrl}/${encodeURIComponent(id)}`, request);
  }

  rotateSecret(id: string): Observable<OidcClientSecretResponse> {
    return this.http.post<OidcClientSecretResponse>(`${this.baseUrl}/${encodeURIComponent(id)}/rotate-secret`, {});
  }

  remove(id: string): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${encodeURIComponent(id)}`);
  }
}
