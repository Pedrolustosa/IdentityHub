import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  input,
  linkedSignal,
  output,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TranslatePipe } from '@ngx-translate/core';
import { finalize } from 'rxjs';
import { Roles } from '../../../core/models/auth.models';
import { Permission, PermissionGroup, Role } from '../../../core/models/role.models';
import { PermissionService } from '../../../core/services/permission.service';
import { RoleService } from '../../../core/services/role.service';
import { NotificationService } from '../../../core/services/notification.service';
import { ConfirmDialogComponent } from '../../../shared/confirm-dialog/confirm-dialog.component';

@Component({
  selector: 'app-role-permissions',
  imports: [TranslatePipe, ConfirmDialogComponent],
  templateUrl: './role-permissions.component.html',
  styleUrl: './role-permissions.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RolePermissionsComponent {
  readonly role = input.required<Role>();
  readonly groups = input.required<PermissionGroup[]>();
  readonly canManage = input(false);
  readonly publicRole = input(false);
  readonly saved = output<Role>();

  private readonly roles = inject(RoleService);
  private readonly permissions = inject(PermissionService);
  private readonly notifications = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly selected = linkedSignal<ReadonlySet<Permission>>(
    () => new Set(this.role().permissions),
  );
  protected readonly saving = signal(false);
  protected readonly confirmOpen = signal(false);

  protected readonly isAdminRole = computed(() => this.role().name === Roles.Admin);
  protected readonly publicLocked = computed(
    () => this.publicRole() && !this.permissions.isAdmin(),
  );
  protected readonly readOnly = computed(
    () => this.isAdminRole() || !this.canManage() || this.publicLocked(),
  );

  protected readonly removedCount = computed(() => {
    const selected = this.selected();
    return this.role().permissions.filter((permission) => !selected.has(permission)).length;
  });

  protected readonly dirty = computed(() => {
    const selected = this.selected();
    const current = this.role().permissions;
    return (
      this.removedCount() > 0 || [...selected].some((permission) => !current.includes(permission))
    );
  });

  protected isChecked(permission: Permission): boolean {
    return this.isAdminRole() || this.selected().has(permission);
  }

  protected isGrantBlocked(permission: Permission): boolean {
    if (this.readOnly() || this.permissions.isAdmin()) {
      return false;
    }

    return !this.permissions.can(permission);
  }

  protected isPermissionDisabled(permission: Permission): boolean {
    return this.readOnly() || this.saving() || this.isGrantBlocked(permission);
  }

  protected groupState(group: PermissionGroup): 'all' | 'some' | 'none' {
    const count = group.permissions.filter((permission) => this.isChecked(permission)).length;
    return count === 0 ? 'none' : count === group.permissions.length ? 'all' : 'some';
  }

  protected toggle(permission: Permission, checked: boolean): void {
    if (this.isGrantBlocked(permission)) {
      return;
    }

    this.selected.update((current) => {
      const next = new Set(current);

      if (checked) {
        next.add(permission);
      } else {
        next.delete(permission);
      }

      return next;
    });
  }

  protected toggleGroup(group: PermissionGroup, checked: boolean): void {
    this.selected.update((current) => {
      const next = new Set(current);

      for (const permission of group.permissions) {
        if (this.isGrantBlocked(permission)) {
          continue;
        }

        if (checked) {
          next.add(permission);
        } else {
          next.delete(permission);
        }
      }

      return next;
    });
  }

  protected reset(): void {
    this.selected.set(new Set(this.role().permissions));
  }

  protected requestSave(): void {
    if (this.readOnly() || !this.dirty()) {
      return;
    }

    if (this.removedCount() > 0 && this.role().userCount > 0) {
      this.confirmOpen.set(true);
      return;
    }

    this.save();
  }

  protected save(): void {
    const role = this.role();
    const selected = this.selected();
    const permissions = this.groups()
      .flatMap((group) => group.permissions)
      .filter((permission) => selected.has(permission));

    this.saving.set(true);

    this.roles
      .setPermissions(role.id, permissions)
      .pipe(
        finalize(() => {
          this.saving.set(false);
          this.confirmOpen.set(false);
        }),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (result) => {
          this.notifications.success('toast.rolePermissionsSaved');
          this.saved.emit(result);
        },
        error: (error) => this.notifications.fromError(error),
      });
  }

  protected cancelConfirm(): void {
    if (!this.saving()) {
      this.confirmOpen.set(false);
    }
  }
}
