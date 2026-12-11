import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { RecoveryCodes, TwoFactorSetup, TwoFactorStatus } from '../models/two-factor.models';

@Injectable({ providedIn: 'root' })
export class TwoFactorService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiUrl}/api/two-factor`;

  status(): Observable<TwoFactorStatus> {
    return this.http.get<TwoFactorStatus>(`${this.baseUrl}/status`);
  }

  setup(): Observable<TwoFactorSetup> {
    return this.http.post<TwoFactorSetup>(`${this.baseUrl}/setup`, {});
  }

  enable(code: string): Observable<RecoveryCodes> {
    return this.http.post<RecoveryCodes>(`${this.baseUrl}/enable`, { code });
  }

  disable(password: string, code: string): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/disable`, { password, code });
  }

  regenerateRecoveryCodes(code: string): Observable<RecoveryCodes> {
    return this.http.post<RecoveryCodes>(`${this.baseUrl}/recovery-codes`, { code });
  }
}
