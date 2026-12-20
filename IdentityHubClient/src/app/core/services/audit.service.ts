import { HttpClient, HttpParams } from '@angular/common/http';
import { AppConfigService } from './app-config.service';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  AuditAction,
  AuditFilters,
  AuditLog,
  AuditStatus,
  AuditVerification,
} from '../models/audit.models';
import { PagedResponse } from '../models/user-admin.models';

@Injectable({ providedIn: 'root' })
export class AuditService {
  private readonly http = inject(HttpClient);
  private readonly config = inject(AppConfigService);
  private get baseUrl() {
    return this.config.apiUrl('/api/audit-logs');
  }

  list(filters: AuditFilters): Observable<PagedResponse<AuditLog>> {
    let params = new HttpParams().set('page', filters.page).set('pageSize', filters.pageSize);
    const search = filters.search.trim();

    if (search) {
      params = params.set('search', search);
    }

    if (filters.action) {
      params = params.set('action', filters.action);
    }

    if (filters.succeeded !== null) {
      params = params.set('succeeded', filters.succeeded);
    }

    const from = this.toIso(filters.from, false);
    const to = this.toIso(filters.to, true);

    if (from) {
      params = params.set('from', from);
    }

    if (to) {
      params = params.set('to', to);
    }

    return this.http.get<PagedResponse<AuditLog>>(this.baseUrl, { params });
  }

  actions(): Observable<AuditAction[]> {
    return this.http.get<AuditAction[]>(`${this.baseUrl}/actions`);
  }

  status(): Observable<AuditStatus> {
    return this.http.get<AuditStatus>(`${this.baseUrl}/status`);
  }

  verify(): Observable<AuditVerification> {
    return this.http.post<AuditVerification>(`${this.baseUrl}/verify`, null);
  }

  private toIso(value: string | null, endOfDay: boolean): string | null {
    if (!value) {
      return null;
    }

    const [year, month, day] = value.split('-').map(Number);

    if (!year || !month || !day) {
      return null;
    }

    const date = endOfDay
      ? new Date(year, month - 1, day, 23, 59, 59, 999)
      : new Date(year, month - 1, day);
    return date.toISOString();
  }
}
