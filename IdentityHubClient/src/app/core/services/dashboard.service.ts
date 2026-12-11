import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { DashboardPeriod, DashboardResponse } from '../models/dashboard.models';

@Injectable({ providedIn: 'root' })
export class DashboardService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiUrl}/api/admin/dashboard`;

  get(days: DashboardPeriod): Observable<DashboardResponse> {
    return this.http.get<DashboardResponse>(this.baseUrl, { params: new HttpParams().set('days', days) });
  }
}
