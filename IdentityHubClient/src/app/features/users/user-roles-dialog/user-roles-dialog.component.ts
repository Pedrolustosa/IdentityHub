import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  OnInit,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { Observable, finalize, forkJoin } from 'rxjs';
import { Roles, isSystemRole } from '../../../core/models/auth.models';
import { Role } from '../../../core/models/role.models';
import { UserListItem } from '../../../core/models/user-admin.models';
import { NotificationService } from '../../../core/services/notification.service';
import { PermissionService } from '../../../core/services/permission.service';
import { RoleService } from '../../../core/services/role.service';
import { getErrorMessage } from '../../../core/utils/api-error';
import { UsersAdminService } from '../users-admin.service';
import { DialogFocusDirective } from '../../../shared/dialog-focus/dialog-focus.directive';

@Component({
  selector: 'app-user-roles-dialog',
  imports: [DialogFocusDirective, TranslatePipe],
  templateUrl: './user-roles-dialog.component.html',
  styleUrl: './user-roles-dialog.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:keydown.escape)': 'close()' },
})
export class UserRolesDialogComponent implements OnInit {
  private readonly service = inject(UsersAdminService);
  private readonly roleService = inject(RoleService);
  private readonly permissions = inject(PermissionService);
  private readonly translate = inject(TranslateService);
  private readonly notifications = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);

  readonly user = input.required<UserListItem>();
  readonly saved = output<void>();
  readonly closed = output<void>();

  protected readonly isSystemRole = isSystemRole;
  protected readonly roles = signal<Role[]>([]);
  protected readonly selected = signal<ReadonlySet<string>>(new Set());
  protected readonly loading = signal(true);
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);

  ngOnInit(): void {
    this.selected.set(new Set(this.user().roles));

    this.roleService
      .list()
      .pipe(
        finalize(() => this.loading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (roles) => this.roles.set(roles),
        error: (error) => this.error.set(getErrorMessage(error, this.translate)),
      });
  }

  protected isLocked(role: Role): boolean {
    if (role.name === Roles.Admin && !this.permissions.isAdmin()) {
      return true;
    }

    if (this.permissions.isAdmin() || this.user().roles.includes(role.name)) {
      return false;
    }

    return role.permissions.some((permission) => !this.permissions.can(permission));
  }

  protected lockReason(role: Role): string {
    if (role.name === Roles.Admin && !this.permissions.isAdmin()) {
      return 'users.rolesDialog.adminOnly';
    }

    return 'users.rolesDialog.notOwned';
  }

  protected toggle(role: string, checked: boolean): void {
    this.selected.update((current) => {
      const next = new Set(current);

      if (checked) {
        next.add(role);
      } else {
        next.delete(role);
      }

      return next;
    });
  }

  protected save(): void {
    const user = this.user();
    const selected = this.selected();
    const requests: Observable<void>[] = [
      ...[...selected]
        .filter((role) => !user.roles.includes(role))
        .map((role) => this.service.assignRole(user.id, role)),
      ...user.roles
        .filter((role) => !selected.has(role))
        .map((role) => this.service.removeRole(user.id, role)),
    ];

    if (requests.length === 0) {
      this.closed.emit();
      return;
    }

    this.saving.set(true);

    forkJoin(requests)
      .pipe(
        finalize(() => this.saving.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: () => this.saved.emit(),
        error: (error) => this.notifications.fromError(error),
      });
  }

  protected close(): void {
    if (!this.saving()) {
      this.closed.emit();
    }
  }
}
