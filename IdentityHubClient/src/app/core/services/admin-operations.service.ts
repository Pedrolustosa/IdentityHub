import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { HealthReport } from '../models/admin-operations.models';

@Injectable({ providedIn: 'root' })
export class AdminOperationsService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiUrl}/api/admin`;

  health(): Observable<HealthReport> {
    return this.http.get<HealthReport>(`${this.baseUrl}/health`);
  }

  revokeAllSessions(keepCurrentSession: boolean): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/security/revoke-all-sessions`, {
      keepCurrentSession,
    });
  }
}
