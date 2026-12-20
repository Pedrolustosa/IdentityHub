import { HttpClient } from '@angular/common/http';
import { AppConfigService } from './app-config.service';
import { DestroyRef, Injectable, computed, effect, inject, signal, untracked } from '@angular/core';
import { Observable, finalize, map, of, shareReplay, tap } from 'rxjs';
import { User } from '../models/auth.models';
import { Permission, PermissionsResponse, TemporaryGrant } from '../models/role.models';
import { AuthService } from './auth.service';

interface PermissionState {
  key: string;
  isAdmin: boolean;
  permissions: ReadonlySet<Permission>;
  temporaryGrants: readonly TemporaryGrant[];
}

const EXPIRY_MARGIN_MS = 500;
const STALE_RETRY_MS = 5000;
const TICK_MS = 1000;

@Injectable({ providedIn: 'root' })
export class PermissionService {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);
  private readonly config = inject(AppConfigService);
  private get url() {
    return this.config.apiUrl('/api/users/me/permissions');
  }

  private readonly state = signal<PermissionState | null>(null);
  private inFlight: { key: string; request$: Observable<void> } | null = null;
  private expiryTimer: ReturnType<typeof setTimeout> | null = null;
  private ticker: ReturnType<typeof setInterval> | null = null;

  readonly now = signal(Date.now());

  readonly loaded = computed(() => {
    const state = this.state();
    return state !== null && state.key === this.currentKey();
  });

  readonly isAdmin = computed(() => this.loaded() && this.state()!.isAdmin);

  readonly temporaryGrants = computed<readonly TemporaryGrant[]>(() =>
    this.loaded() ? this.state()!.temporaryGrants : [],
  );

  private readonly currentKey = computed(() =>
    this.auth.mustChangePassword() ? null : this.keyOf(this.auth.currentUser()),
  );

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

    inject(DestroyRef).onDestroy(() => this.stopTimers());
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

    return this.fetch(key);
  }

  reload(): Observable<void> {
    const key = this.currentKey();

    if (key === null) {
      this.clear();
      return of(undefined);
    }

    if (this.inFlight?.key === key) {
      return this.inFlight.request$;
    }

    return this.fetch(key);
  }

  clear(): void {
    this.inFlight = null;
    this.state.set(null);
    this.stopTimers();
  }

  private fetch(key: string): Observable<void> {
    if (this.inFlight?.key === key) {
      return this.inFlight.request$;
    }

    const request$ = this.http.get<PermissionsResponse>(this.url).pipe(
      tap((response) => {
        if (this.currentKey() === key) {
          const temporaryGrants = response.temporaryGrants ?? [];
          this.state.set({
            key,
            isAdmin: response.isAdmin,
            permissions: new Set(response.permissions),
            temporaryGrants,
          });
          this.schedule(temporaryGrants);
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

  private schedule(grants: readonly TemporaryGrant[]): void {
    this.stopTimers();

    if (grants.length === 0) {
      return;
    }

    const earliest = Math.min(...grants.map((grant) => Date.parse(grant.expiresAt)));
    const remaining = earliest - Date.now();
    const delay = remaining > 0 ? remaining + EXPIRY_MARGIN_MS : STALE_RETRY_MS;

    this.expiryTimer = setTimeout(() => {
      this.expiryTimer = null;
      this.reload().subscribe({ error: () => undefined });
    }, delay);

    this.now.set(Date.now());
    this.ticker = setInterval(() => this.now.set(Date.now()), TICK_MS);
  }

  private stopTimers(): void {
    if (this.expiryTimer !== null) {
      clearTimeout(this.expiryTimer);
      this.expiryTimer = null;
    }

    if (this.ticker !== null) {
      clearInterval(this.ticker);
      this.ticker = null;
    }
  }

  private keyOf(user: User | null): string | null {
    return user ? `${user.id}|${[...user.roles].sort().join(',')}` : null;
  }
}
