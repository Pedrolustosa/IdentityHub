import { HttpClient } from '@angular/common/http';
import { Injectable, computed, effect, inject, signal, untracked } from '@angular/core';
import { Observable, finalize, map, of, shareReplay, tap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { User } from '../models/auth.models';
import { Permission, PermissionsResponse } from '../models/role.models';
import { AuthService } from './auth.service';

interface PermissionState {
  key: string;
  isAdmin: boolean;
  permissions: ReadonlySet<Permission>;
}

@Injectable({ providedIn: 'root' })
export class PermissionService {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);
  private readonly url = `${environment.apiUrl}/api/users/me/permissions`;

  private readonly state = signal<PermissionState | null>(null);
  private inFlight: { key: string; request$: Observable<void> } | null = null;

  readonly loaded = computed(() => {
    const state = this.state();
    return state !== null && state.key === this.currentKey();
  });

  readonly isAdmin = computed(() => this.loaded() && this.state()!.isAdmin);

  private readonly currentKey = computed(() => this.keyOf(this.auth.currentUser()));

  constructor() {
    effect(() => {
      const key = this.currentKey();

      untracked(() => {
        if (key === null) {
          this.clear();
        } else if (this.state()?.key !== key) {
          this.ensureLoaded().subscribe({ error: () => undefined });
        }
      });
    });
  }

  can(permission: Permission): boolean {
    return this.loaded() && this.state()!.permissions.has(permission);
  }

  ensureLoaded(): Observable<void> {
    const key = this.currentKey();

    if (key === null) {
      this.clear();
      return of(undefined);
    }

    if (this.state()?.key === key) {
      return of(undefined);
    }

    if (this.inFlight?.key === key) {
      return this.inFlight.request$;
    }

    const request$ = this.http.get<PermissionsResponse>(this.url).pipe(
      tap((response) => {
        if (this.currentKey() === key) {
          this.state.set({ key, isAdmin: response.isAdmin, permissions: new Set(response.permissions) });
        }
      }),
      map(() => undefined),
      finalize(() => {
        if (this.inFlight?.key === key) {
          this.inFlight = null;
        }
      }),
      shareReplay(1),
    );

    this.inFlight = { key, request$ };
    return request$;
  }

  clear(): void {
    this.inFlight = null;
    this.state.set(null);
  }

  private keyOf(user: User | null): string | null {
    return user ? `${user.id}|${[...user.roles].sort().join(',')}` : null;
  }
}
