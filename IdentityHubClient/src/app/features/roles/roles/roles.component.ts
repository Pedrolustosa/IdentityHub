import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { catchError, finalize, forkJoin, of } from 'rxjs';
import { RoleName, isSystemRole } from '../../../core/models/auth.models';
import { PermissionGroup, PermissionNames, Role } from '../../../core/models/role.models';
import { AuthService } from '../../../core/services/auth.service';
import { PermissionService } from '../../../core/services/permission.service';
import { RoleService } from '../../../core/services/role.service';
import { getErrorMessage } from '../../../core/utils/api-error';
import { NotificationService } from '../../../core/services/notification.service';
import { ConfirmDialogComponent } from '../../../shared/confirm-dialog/confirm-dialog.component';
import { RoleFormDialogComponent } from '../role-form-dialog/role-form-dialog.component';
import { RolePermissionsComponent } from '../role-permissions/role-permissions.component';

type FormTarget = { mode: 'create' } | { mode: 'edit'; role: Role };

@Component({
  selector: 'app-roles',
  imports: [
    TranslatePipe,
    ConfirmDialogComponent,
    RoleFormDialogComponent,
    RolePermissionsComponent,
  ],
  templateUrl: './roles.component.html',
  styleUrl: './roles.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RolesComponent {
  private readonly service = inject(RoleService);
  private readonly auth = inject(AuthService);
  private readonly permissions = inject(PermissionService);
  private readonly translate = inject(TranslateService);
  private readonly notifications = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly isSystemRole = isSystemRole;

  protected readonly roles = signal<Role[]>([]);
  protected readonly publicRoles = signal<RoleName[]>([]);
  protected readonly groups = signal<PermissionGroup[]>([]);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly selectedId = signal<string | null>(null);
  protected readonly formTarget = signal<FormTarget | null>(null);
  protected readonly deleteTarget = signal<Role | null>(null);
  protected readonly deleting = signal(false);

  protected readonly canManage = computed(
    () => this.permissions.loaded() && this.permissions.can(PermissionNames.RolesManage),
  );

  protected readonly totalPermissions = computed(() =>
    this.groups().reduce((total, group) => total + group.permissions.length, 0),
  );

  protected readonly selected = computed(() => {
    const roles = this.roles();
    return roles.find((role) => role.id === this.selectedId()) ?? roles[0] ?? null;
  });

  protected readonly editTarget = computed(() => {
    const target = this.formTarget();
    return target?.mode === 'edit' ? target.role : null;
  });

  constructor() {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.error.set(null);

    forkJoin({
      roles: this.service.list(),
      groups: this.service.permissions(),
      publicRoles: this.auth.registrationRoles().pipe(catchError(() => of<RoleName[]>([]))),
    })
      .pipe(
        finalize(() => this.loading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: ({ roles, groups, publicRoles }) => {
          this.roles.set(roles);
          this.groups.set(groups);
          this.publicRoles.set(publicRoles);
        },
        error: (error) => this.error.set(getErrorMessage(error, this.translate)),
      });
  }

  protected isPublic(role: Role): boolean {
    const name = role.name.toLowerCase();
    return this.publicRoles().some((item) => item.toLowerCase() === name);
  }

  protected select(role: Role): void {
    this.selectedId.set(role.id);
  }

  protected openCreate(): void {
    this.formTarget.set({ mode: 'create' });
  }

  protected openEdit(role: Role): void {
    this.formTarget.set({ mode: 'edit', role });
  }

  protected closeForm(): void {
    this.formTarget.set(null);
  }

  protected onFormSaved(role: Role): void {
    const created = this.formTarget()?.mode === 'create';
    this.formTarget.set(null);
    this.selectedId.set(role.id);
    this.notifications.success(created ? 'toast.roleCreated' : 'toast.roleUpdated');
    this.refreshRoles();
  }

  protected onPermissionsSaved(role: Role): void {
    this.roles.update((roles) =>
      roles.map((item) =>
        item.id === role.id ? { ...item, permissions: role.permissions } : item,
      ),
    );
    this.refreshRoles();
  }

  protected openDelete(role: Role): void {
    this.deleteTarget.set(role);
  }

  protected closeDelete(): void {
    if (!this.deleting()) {
      this.deleteTarget.set(null);
    }
  }

  protected confirmDelete(): void {
    const role = this.deleteTarget();

    if (!role) {
      return;
    }

    this.deleting.set(true);

    this.service
      .remove(role.id)
      .pipe(
        finalize(() => {
          this.deleting.set(false);
          this.deleteTarget.set(null);
        }),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: () => {
          if (this.selectedId() === role.id) {
            this.selectedId.set(null);
          }

          this.notifications.success('toast.roleDeleted');
          this.refreshRoles();
        },
        error: (error) => this.notifications.fromError(error),
      });
  }

  private refreshRoles(): void {
    this.service
      .list()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (roles) => this.roles.set(roles),
        error: (error) => this.notifications.fromError(error),
      });
  }
}
