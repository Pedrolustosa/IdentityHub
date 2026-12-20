import { HttpClient, HttpParams } from '@angular/common/http';
import { AppConfigService } from './app-config.service';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { DashboardPeriod, DashboardResponse } from '../models/dashboard.models';

@Injectable({ providedIn: 'root' })
export class DashboardService {
  private readonly http = inject(HttpClient);
  private readonly config = inject(AppConfigService);
  private get baseUrl() {
    return this.config.apiUrl('/api/admin/dashboard');
  }

  get(days: DashboardPeriod): Observable<DashboardResponse> {
    return this.http.get<DashboardResponse>(this.baseUrl, {
      params: new HttpParams().set('days', days),
    });
  }
}
