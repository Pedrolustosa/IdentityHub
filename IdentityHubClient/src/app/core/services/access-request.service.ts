import { HttpClient, HttpParams } from '@angular/common/http';
import { AppConfigService } from './app-config.service';
import { Injectable, inject, signal } from '@angular/core';
import { Observable, map, tap } from 'rxjs';
import {
  AccessRequest,
  AccessRequestFilters,
  CreateAccessRequest,
  PendingCountResponse,
  RequestableRole,
} from '../models/access-request.models';
import { PagedResponse } from '../models/user-admin.models';

@Injectable({ providedIn: 'root' })
export class AccessRequestService {
  private readonly http = inject(HttpClient);
  private readonly config = inject(AppConfigService);
  private get baseUrl() {
    return this.config.apiUrl('/api/access-requests');
  }

  readonly pendingTotal = signal(0);

  requestableRoles(): Observable<RequestableRole[]> {
    return this.http.get<RequestableRole[]>(`${this.baseUrl}/requestable-roles`);
  }

  create(request: CreateAccessRequest): Observable<AccessRequest> {
    return this.http.post<AccessRequest>(this.baseUrl, request);
  }

  mine(): Observable<AccessRequest[]> {
    return this.http.get<AccessRequest[]>(`${this.baseUrl}/mine`);
  }

  cancel(id: string): Observable<AccessRequest> {
    return this.http.post<AccessRequest>(`${this.url(id)}/cancel`, {});
  }

  list(filters: AccessRequestFilters): Observable<PagedResponse<AccessRequest>> {
    let params = new HttpParams().set('page', filters.page).set('pageSize', filters.pageSize);

    if (filters.status) {
      params = params.set('status', filters.status);
    }

    if (filters.search.trim()) {
      params = params.set('search', filters.search.trim());
    }

    if (filters.roleId) {
      params = params.set('roleId', filters.roleId);
    }

    return this.http.get<PagedResponse<AccessRequest>>(this.baseUrl, { params });
  }

  pendingCount(): Observable<number> {
    return this.http.get<PendingCountResponse>(`${this.baseUrl}/pending-count`).pipe(
      map((response) => response.count),
      tap((count) => this.pendingTotal.set(count)),
    );
  }

  refreshPendingCount(): void {
    this.pendingCount().subscribe({ error: () => undefined });
  }

  approve(id: string, hours: number, note: string | null): Observable<AccessRequest> {
    return this.http.post<AccessRequest>(`${this.url(id)}/approve`, { hours, note });
  }

  deny(id: string, note: string): Observable<AccessRequest> {
    return this.http.post<AccessRequest>(`${this.url(id)}/deny`, { note });
  }

  revoke(id: string, note: string | null): Observable<AccessRequest> {
    return this.http.post<AccessRequest>(`${this.url(id)}/revoke`, { note });
  }

  private url(id: string): string {
    return `${this.baseUrl}/${encodeURIComponent(id)}`;
  }
}
