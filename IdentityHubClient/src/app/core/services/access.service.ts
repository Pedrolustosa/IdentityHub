import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { AppConfigService } from './app-config.service';
import { Injectable, inject, signal } from '@angular/core';
import { Observable, catchError, throwError } from 'rxjs';
import {
  CheckAccessRequest,
  CheckAccessResponse,
  EffectiveAccess,
  ExplainRequest,
  ExplainResponse,
  PermissionHolder,
  SimulateRequest,
  SimulationResponse,
} from '../models/access.models';
import { Permission } from '../models/role.models';
import { PagedResponse } from '../models/user-admin.models';

@Injectable({ providedIn: 'root' })
export class AccessService {
  private readonly http = inject(HttpClient);
  private readonly config = inject(AppConfigService);
  private get baseUrl() {
    return this.config.apiUrl('/api/access');
  }
  private readonly aiEnabled = signal(true);

  readonly aiAvailable = this.aiEnabled.asReadonly();

  effective(userId: string): Observable<EffectiveAccess> {
    return this.http.get<EffectiveAccess>(
      `${this.baseUrl}/users/${encodeURIComponent(userId)}/effective`,
    );
  }

  check(request: CheckAccessRequest): Observable<CheckAccessResponse> {
    return this.http.post<CheckAccessResponse>(`${this.baseUrl}/check`, request);
  }

  holders(
    permission: Permission,
    page: number,
    pageSize: number,
  ): Observable<PagedResponse<PermissionHolder>> {
    const params = new HttpParams().set('page', page).set('pageSize', pageSize);

    return this.http.get<PagedResponse<PermissionHolder>>(
      `${this.baseUrl}/permissions/${encodeURIComponent(permission)}/holders`,
      { params },
    );
  }

  simulate(request: SimulateRequest): Observable<SimulationResponse> {
    return this.http.post<SimulationResponse>(`${this.baseUrl}/simulate`, request);
  }

  explain(request: ExplainRequest): Observable<ExplainResponse> {
    return this.http.post<ExplainResponse>(`${this.baseUrl}/explain`, request).pipe(
      catchError((error: unknown) => {
        if (
          error instanceof HttpErrorResponse &&
          error.status === 503 &&
          error.error?.code === 'ai_disabled'
        ) {
          this.aiEnabled.set(false);
        }

        return throwError(() => error);
      }),
    );
  }
}
