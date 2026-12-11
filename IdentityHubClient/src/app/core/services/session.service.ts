import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Session } from '../models/session.models';

@Injectable({ providedIn: 'root' })
export class SessionService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiUrl}/api/sessions`;

  list(): Observable<Session[]> {
    return this.http.get<Session[]>(this.baseUrl);
  }

  revoke(sessionId: string): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${encodeURIComponent(sessionId)}`);
  }

  revokeOthers(): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/others`);
  }
}
