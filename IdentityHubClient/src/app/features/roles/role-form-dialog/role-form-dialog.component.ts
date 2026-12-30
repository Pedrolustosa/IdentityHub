import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  OnInit,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslatePipe } from '@ngx-translate/core';
import { finalize } from 'rxjs';
import {
  ACCESS_REQUEST_MAX_HOURS,
  ACCESS_REQUEST_MIN_HOURS,
} from '../../../core/models/access-request.models';
import { Role, RoleFormRequest } from '../../../core/models/role.models';
import { RoleService } from '../../../core/services/role.service';
import { NotificationService } from '../../../core/services/notification.service';
import { DialogFocusDirective } from '../../../shared/dialog-focus/dialog-focus.directive';

export const ROLE_NAME_PATTERN = /^[\p{L}\p{N}_-]+(?: [\p{L}\p{N}_-]+)*$/u;

@Component({
  selector: 'app-role-form-dialog',
  imports: [DialogFocusDirective, ReactiveFormsModule, TranslatePipe],
  templateUrl: './role-form-dialog.component.html',
  styleUrl: './role-form-dialog.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:keydown.escape)': 'cancel()' },
})
export class RoleFormDialogComponent implements OnInit {
  readonly role = input<Role | null>(null);
  readonly saved = output<Role>();
  readonly closed = output<void>();

  private readonly roles = inject(RoleService);
  private readonly notifications = inject(NotificationService);
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly saving = signal(false);
  protected readonly minHours = ACCESS_REQUEST_MIN_HOURS;
  protected readonly maxHours = ACCESS_REQUEST_MAX_HOURS;
  protected readonly isSystem = computed(() => this.role()?.isSystem ?? false);
  protected readonly canBeRequestable = computed(() => this.role()?.canBeRequestable ?? true);

  protected readonly form = this.fb.group({
    name: [
      '',
      [
        Validators.required,
        Validators.minLength(3),
        Validators.maxLength(50),
        Validators.pattern(ROLE_NAME_PATTERN),
      ],
    ],
    description: ['', [Validators.maxLength(200)]],
    isRequestable: [false],
    maxGrantHours: [
      ACCESS_REQUEST_MIN_HOURS,
      [
        Validators.required,
        Validators.min(ACCESS_REQUEST_MIN_HOURS),
        Validators.max(ACCESS_REQUEST_MAX_HOURS),
      ],
    ],
  });

  protected readonly requestable = toSignal(this.form.controls.isRequestable.valueChanges, {
    initialValue: false,
  });

  constructor() {
    this.form.controls.isRequestable.valueChanges
      .pipe(takeUntilDestroyed())
      .subscribe((value) => this.toggleMaxHours(value));
    this.toggleMaxHours(false);
  }

  ngOnInit(): void {
    const role = this.role();

    if (role) {
      this.form.setValue({
        name: role.name,
        description: role.description ?? '',
        isRequestable: role.isRequestable,
        maxGrantHours: role.maxGrantHours ?? ACCESS_REQUEST_MIN_HOURS,
      });

      if (role.isSystem) {
        this.form.controls.name.disable();
        this.form.controls.description.disable();
      }
    }

    if (!this.canBeRequestable()) {
      this.form.controls.isRequestable.disable();
    }
  }

  protected hasError(control: 'name' | 'description' | 'maxGrantHours', error: string): boolean {
    const field = this.form.controls[control];
    return field.touched && field.hasError(error);
  }

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const value = this.form.getRawValue();
    const request: RoleFormRequest = {
      name: value.name.trim(),
      description: value.description.trim() || null,
      isRequestable: value.isRequestable,
      maxGrantHours: value.isRequestable ? Number(value.maxGrantHours) : null,
    };
    const role = this.role();

    this.saving.set(true);

    (role ? this.roles.update(role.id, request) : this.roles.create(request))
      .pipe(
        finalize(() => this.saving.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (result) => this.saved.emit(result),
        error: (error) => this.notifications.fromError(error),
      });
  }

  private toggleMaxHours(enabled: boolean): void {
    const control = this.form.controls.maxGrantHours;

    if (enabled) {
      control.enable({ emitEvent: false });
    } else {
      control.disable({ emitEvent: false });
    }
  }

  protected cancel(): void {
    if (!this.saving()) {
      this.closed.emit();
    }
  }
}
