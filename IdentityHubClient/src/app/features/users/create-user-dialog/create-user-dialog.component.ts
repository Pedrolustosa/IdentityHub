import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  OnInit,
  computed,
  inject,
  output,
  signal,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslatePipe } from '@ngx-translate/core';
import { catchError, finalize, of } from 'rxjs';
import { Roles, isSystemRole } from '../../../core/models/auth.models';
import { PermissionNames, Role } from '../../../core/models/role.models';
import { UserListItem } from '../../../core/models/user-admin.models';
import { NotificationService } from '../../../core/services/notification.service';
import { PermissionService } from '../../../core/services/permission.service';
import { RoleService } from '../../../core/services/role.service';
import { matchFields, strongPassword } from '../../../core/validators/form.validators';
import { UsersAdminService } from '../users-admin.service';
import { DialogFocusDirective } from '../../../shared/dialog-focus/dialog-focus.directive';

interface PolicyRule {
  key: string;
  met: boolean;
}

const FALLBACK_ROLES: readonly string[] = [Roles.Admin, Roles.User];

@Component({
  selector: 'app-create-user-dialog',
  imports: [DialogFocusDirective, ReactiveFormsModule, TranslatePipe],
  templateUrl: './create-user-dialog.component.html',
  styleUrl: './create-user-dialog.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:keydown.escape)': 'close()' },
})
export class CreateUserDialogComponent implements OnInit {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly service = inject(UsersAdminService);
  private readonly roleService = inject(RoleService);
  private readonly permissions = inject(PermissionService);
  private readonly notifications = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);

  readonly created = output<UserListItem>();
  readonly closed = output<void>();

  protected readonly isSystemRole = isSystemRole;
  protected readonly roles = signal<Role[]>([]);
  protected readonly selected = signal<ReadonlySet<string>>(new Set([Roles.User]));
  protected readonly loading = signal(true);
  protected readonly saving = signal(false);
  protected readonly rolesTouched = signal(false);

  protected readonly form = this.fb.group(
    {
      fullName: ['', [Validators.required, Validators.maxLength(150)]],
      email: ['', [Validators.required, Validators.email, Validators.maxLength(256)]],
      phoneNumber: ['', [Validators.maxLength(30)]],
      password: ['', [Validators.required, Validators.minLength(8), strongPassword]],
      confirmPassword: ['', Validators.required],
    },
    { validators: [matchFields('password', 'confirmPassword')] },
  );

  private readonly password = toSignal(this.form.controls.password.valueChanges, {
    initialValue: '',
  });

  protected readonly policy = computed<PolicyRule[]>(() => {
    const value = this.password();

    return [
      { key: 'users.createDialog.policy.length', met: value.length >= 8 },
      { key: 'users.createDialog.policy.lowercase', met: /[a-z]/.test(value) },
      { key: 'users.createDialog.policy.uppercase', met: /[A-Z]/.test(value) },
      { key: 'users.createDialog.policy.digit', met: /\d/.test(value) },
    ];
  });

  ngOnInit(): void {
    if (!this.permissions.can(PermissionNames.RolesRead)) {
      this.roles.set(FALLBACK_ROLES.map(fallbackRole));
      this.loading.set(false);
      return;
    }

    this.roleService
      .list()
      .pipe(
        catchError(() => of(FALLBACK_ROLES.map(fallbackRole))),
        finalize(() => this.loading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((roles) => this.roles.set(roles));
  }

  protected isLocked(role: Role): boolean {
    if (role.name === Roles.Admin) {
      return !this.permissions.isAdmin();
    }

    if (this.permissions.isAdmin()) {
      return false;
    }

    return role.permissions.some((permission) => !this.permissions.can(permission));
  }

  protected lockReason(role: Role): string {
    return role.name === Roles.Admin ? 'users.rolesDialog.adminOnly' : 'users.rolesDialog.notOwned';
  }

  protected toggle(role: string, checked: boolean): void {
    this.rolesTouched.set(true);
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

  protected submit(): void {
    this.rolesTouched.set(true);

    if (this.form.invalid || this.selected().size === 0) {
      this.form.markAllAsTouched();
      return;
    }

    const { fullName, email, phoneNumber, password } = this.form.getRawValue();
    this.saving.set(true);

    this.service
      .create({
        fullName: fullName.trim(),
        email: email.trim(),
        phoneNumber: phoneNumber.trim() || null,
        password,
        roles: [...this.selected()],
      })
      .pipe(
        finalize(() => this.saving.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (user) => {
          this.form.reset();
          this.created.emit(user);
        },
        error: (error) => this.notifications.fromError(error),
      });
  }

  protected close(): void {
    if (this.saving()) {
      return;
    }

    this.form.reset();
    this.selected.set(new Set([Roles.User]));
    this.closed.emit();
  }
}

function fallbackRole(name: string): Role {
  return {
    id: name,
    name,
    description: null,
    isSystem: true,
    userCount: 0,
    permissions: [],
    isRequestable: false,
    maxGrantHours: null,
    canBeRequestable: false,
  };
}
