import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import {
  Subject,
  catchError,
  debounceTime,
  distinctUntilChanged,
  finalize,
  of,
  switchMap,
} from 'rxjs';
import { Roles, isSystemRole } from '../../../core/models/auth.models';
import { Role, PermissionNames } from '../../../core/models/role.models';
import {
  PagedResponse,
  UserListFilter,
  UserListItem,
} from '../../../core/models/user-admin.models';
import { AuthService } from '../../../core/services/auth.service';
import { PermissionService } from '../../../core/services/permission.service';
import { RoleService } from '../../../core/services/role.service';
import { getErrorMessage } from '../../../core/utils/api-error';
import { NotificationService } from '../../../core/services/notification.service';
import { AvatarComponent } from '../../../shared/avatar/avatar.component';
import { ConfirmDialogComponent } from '../../../shared/confirm-dialog/confirm-dialog.component';
import { CreateUserDialogComponent } from '../create-user-dialog/create-user-dialog.component';
import { ResetTwoFactorDialogComponent } from '../reset-two-factor-dialog/reset-two-factor-dialog.component';
import { UserRolesDialogComponent } from '../user-roles-dialog/user-roles-dialog.component';
import { UsersAdminService } from '../users-admin.service';

type StatusFilter = 'all' | 'active' | 'inactive';

@Component({
  selector: 'app-users-list',
  imports: [
    TranslatePipe,
    ConfirmDialogComponent,
    UserRolesDialogComponent,
    CreateUserDialogComponent,
    ResetTwoFactorDialogComponent,
    AvatarComponent,
  ],
  templateUrl: './users-list.component.html',
  styleUrl: './users-list.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UsersListComponent {
  private readonly service = inject(UsersAdminService);
  private readonly rolesApi = inject(RoleService);
  private readonly auth = inject(AuthService);
  private readonly permissions = inject(PermissionService);
  private readonly translate = inject(TranslateService);
  private readonly notifications = inject(NotificationService);

  private readonly search$ = new Subject<string>();
  private readonly reload$ = new Subject<void>();

  protected readonly pageSizeOptions = [10, 25, 50];

  protected readonly search = signal('');
  protected readonly role = signal<string | null>(null);
  protected readonly status = signal<StatusFilter>('all');
  protected readonly page = signal(1);
  protected readonly pageSize = signal(10);
  protected readonly roleOptions = signal<string[]>([Roles.Admin, Roles.User]);
  protected readonly canFilterRoles = signal(false);

  protected readonly result = signal<PagedResponse<UserListItem> | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);

  protected readonly statusTarget = signal<UserListItem | null>(null);
  protected readonly statusSaving = signal(false);
  protected readonly rolesTarget = signal<UserListItem | null>(null);
  protected readonly creating = signal(false);
  protected readonly twoFactorTarget = signal<UserListItem | null>(null);

  protected readonly isSystemRole = isSystemRole;
  protected readonly canManage = computed(
    () => this.permissions.loaded() && this.permissions.can(PermissionNames.UsersManage),
  );
  protected readonly users = computed(() => this.result()?.items ?? []);
  protected readonly totalCount = computed(() => this.result()?.totalCount ?? 0);
  protected readonly totalPages = computed(() => Math.max(this.result()?.totalPages ?? 0, 1));

  private readonly filter = computed<UserListFilter>(() => ({
    search: this.search(),
    role: this.role(),
    isActive: this.status() === 'all' ? null : this.status() === 'active',
    page: this.page(),
    pageSize: this.pageSize(),
  }));

  constructor() {
    this.search$
      .pipe(debounceTime(400), distinctUntilChanged(), takeUntilDestroyed())
      .subscribe((search) => {
        this.search.set(search);
        this.applyFilter();
      });

    this.reload$
      .pipe(
        switchMap(() => {
          this.loading.set(true);
          this.error.set(null);

          return this.service.list(this.filter()).pipe(
            catchError((error) => {
              this.error.set(getErrorMessage(error, this.translate));
              this.result.set(null);
              return of(null);
            }),
            finalize(() => this.loading.set(false)),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe((result) => {
        if (!result) {
          return;
        }

        const totalPages = Math.max(result.totalPages, 1);

        if (this.page() > totalPages) {
          this.page.set(totalPages);
          this.reload$.next();
          return;
        }

        this.result.set(result);
      });

    if (this.permissions.can(PermissionNames.RolesRead)) {
      this.canFilterRoles.set(true);
      this.rolesApi
        .list()
        .pipe(
          catchError(() => of<Role[]>([])),
          takeUntilDestroyed(),
        )
        .subscribe((roles) => {
          if (roles.length > 0) {
            this.roleOptions.set(roles.map((role) => role.name));
          }
        });
    }

    this.reload$.next();
  }

  protected isSelf(user: UserListItem): boolean {
    return user.id === this.auth.currentUser()?.id;
  }

  protected isAdminAccount(user: UserListItem): boolean {
    return user.roles.some((role) => role === Roles.Admin);
  }

  protected canActOn(user: UserListItem): boolean {
    return !this.isSelf(user) && (this.permissions.isAdmin() || !this.isAdminAccount(user));
  }

  protected canResetTwoFactor(user: UserListItem): boolean {
    return this.canManage() && user.twoFactorEnabled && !this.isSelf(user);
  }

  protected actionDisabledReason(user: UserListItem): string {
    if (this.isSelf(user)) {
      return 'users.actions.selfDisabled';
    }

    return 'users.actions.adminRestricted';
  }

  protected onSearch(value: string): void {
    this.search$.next(value);
  }

  protected onRoleChange(value: string): void {
    this.role.set(value === '' ? null : value);
    this.applyFilter();
  }

  protected onStatusChange(value: string): void {
    this.status.set(value === 'active' || value === 'inactive' ? value : 'all');
    this.applyFilter();
  }

  protected onPageSizeChange(value: string): void {
    this.pageSize.set(Number(value));
    this.applyFilter();
  }

  protected goToPage(page: number): void {
    if (page < 1 || page > this.totalPages() || page === this.page()) {
      return;
    }

    this.page.set(page);
    this.reload$.next();
  }

  protected retry(): void {
    this.reload$.next();
  }

  protected openStatusDialog(user: UserListItem): void {
    this.statusTarget.set(user);
  }

  protected closeStatusDialog(): void {
    this.statusTarget.set(null);
  }

  protected confirmStatusChange(): void {
    const target = this.statusTarget();

    if (!target) {
      return;
    }

    const activate = !target.isActive;
    this.statusSaving.set(true);

    this.service
      .setStatus(target.id, activate)
      .pipe(finalize(() => this.statusSaving.set(false)))
      .subscribe({
        next: () => {
          this.statusTarget.set(null);
          this.notifications.success(activate ? 'toast.userActivated' : 'toast.userDeactivated');
          this.reload$.next();
        },
        error: (error) => {
          this.statusTarget.set(null);
          this.notifications.fromError(error);
        },
      });
  }

  protected openRolesDialog(user: UserListItem): void {
    this.rolesTarget.set(user);
  }

  protected closeRolesDialog(): void {
    this.rolesTarget.set(null);
  }

  protected onRolesSaved(): void {
    this.rolesTarget.set(null);
    this.notifications.success('toast.userRolesUpdated');
    this.reload$.next();
  }

  protected openCreateDialog(): void {
    this.creating.set(true);
  }

  protected closeCreateDialog(): void {
    this.creating.set(false);
  }

  protected onUserCreated(): void {
    this.creating.set(false);
    this.notifications.success('toast.userCreated');
    this.reload$.next();
  }

  protected openTwoFactorDialog(user: UserListItem): void {
    this.twoFactorTarget.set(user);
  }

  protected closeTwoFactorDialog(): void {
    this.twoFactorTarget.set(null);
  }

  protected onTwoFactorReset(): void {
    this.twoFactorTarget.set(null);
    this.notifications.success('toast.twoFactorReset');
    this.reload$.next();
  }

  private applyFilter(): void {
    this.page.set(1);
    this.reload$.next();
  }
}
