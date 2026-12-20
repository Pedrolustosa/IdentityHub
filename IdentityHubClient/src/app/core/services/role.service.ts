import { HttpClient } from '@angular/common/http';
import { AppConfigService } from './app-config.service';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { Permission, PermissionGroup, Role, RoleFormRequest } from '../models/role.models';

@Injectable({ providedIn: 'root' })
export class RoleService {
  private readonly http = inject(HttpClient);
  private readonly config = inject(AppConfigService);
  private get baseUrl() {
    return this.config.apiUrl('/api/roles');
  }

  list(): Observable<Role[]> {
    return this.http.get<Role[]>(this.baseUrl);
  }

  create(request: RoleFormRequest): Observable<Role> {
    return this.http.post<Role>(this.baseUrl, request);
  }

  update(id: string, request: RoleFormRequest): Observable<Role> {
    return this.http.put<Role>(`${this.baseUrl}/${encodeURIComponent(id)}`, request);
  }

  setPermissions(id: string, permissions: Permission[]): Observable<Role> {
    return this.http.put<Role>(`${this.baseUrl}/${encodeURIComponent(id)}/permissions`, {
      permissions,
    });
  }

  remove(id: string): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${encodeURIComponent(id)}`);
  }

  permissions(): Observable<PermissionGroup[]> {
    return this.http.get<PermissionGroup[]>(this.config.apiUrl('/api/permissions'));
  }
}
