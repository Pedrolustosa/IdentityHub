import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { PagedResponse, UserListFilter, UserListItem } from '../../core/models/user-admin.models';

@Injectable({ providedIn: 'root' })
export class UsersAdminService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiUrl}/api`;

  list(filter: UserListFilter): Observable<PagedResponse<UserListItem>> {
    let params = new HttpParams().set('page', filter.page).set('pageSize', filter.pageSize);
    const search = filter.search.trim();

    if (search) {
      params = params.set('search', search);
    }

    if (filter.role) {
      params = params.set('role', filter.role);
    }

    if (filter.isActive !== null) {
      params = params.set('isActive', filter.isActive);
    }

    return this.http.get<PagedResponse<UserListItem>>(`${this.baseUrl}/users`, { params });
  }

  setStatus(id: string, isActive: boolean): Observable<UserListItem> {
    return this.http.patch<UserListItem>(`${this.baseUrl}/users/${id}/status`, { isActive });
  }

  assignRole(id: string, role: string): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/users/${id}/roles`, { role });
  }

  removeRole(id: string, role: string): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/users/${id}/roles/${encodeURIComponent(role)}`);
  }

  getRoles(): Observable<string[]> {
    return this.http.get<string[]>(`${this.baseUrl}/roles`);
  }
}
