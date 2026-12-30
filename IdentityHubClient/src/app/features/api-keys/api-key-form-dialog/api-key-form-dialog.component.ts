import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  inject,
  output,
  signal,
} from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslatePipe } from '@ngx-translate/core';
import { finalize } from 'rxjs';
import { ApiKeyScope } from '../../../core/models/api-key.models';
import { ApiKeyService } from '../../../core/services/api-key.service';
import { NotificationService } from '../../../core/services/notification.service';
import { DialogFocusDirective } from '../../../shared/dialog-focus/dialog-focus.directive';

export const EXPIRATION_OPTIONS = ['30', '90', '365', 'never'] as const;

type ExpirationOption = (typeof EXPIRATION_OPTIONS)[number];

@Component({
  selector: 'app-api-key-form-dialog',
  imports: [DialogFocusDirective, ReactiveFormsModule, TranslatePipe],
  templateUrl: './api-key-form-dialog.component.html',
  styleUrl: './api-key-form-dialog.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ApiKeyFormDialogComponent {
  readonly created = output<void>();
  readonly closed = output<void>();

  private readonly apiKeys = inject(ApiKeyService);
  private readonly notifications = inject(NotificationService);
  private readonly fb = inject(NonNullableFormBuilder);

  protected readonly expirationOptions = EXPIRATION_OPTIONS;
  protected readonly scopes: ApiKeyScope[] = ['ReadOnly', 'FullAccess'];

  protected readonly saving = signal(false);
  protected readonly createdKey = signal<string | null>(null);

  protected readonly form = this.fb.group({
    name: ['', [Validators.required, Validators.minLength(3), Validators.maxLength(80)]],
    scope: this.fb.control<ApiKeyScope>('ReadOnly'),
    expiration: this.fb.control<ExpirationOption>('90'),
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => this.createdKey.set(null));
  }

  protected nameError(): string | null {
    const control = this.form.controls.name;

    if (!control.touched || control.valid) {
      return null;
    }

    if (control.hasError('required') || !control.value.trim()) {
      return 'apiKeys.form.errors.nameRequired';
    }

    return 'apiKeys.form.errors.nameLength';
  }

  protected submit(): void {
    const name = this.form.controls.name.value.trim();

    this.form.controls.name.setValue(name);
    this.form.markAllAsTouched();

    if (this.form.invalid || this.saving()) {
      return;
    }

    const { scope, expiration } = this.form.getRawValue();

    this.saving.set(true);

    this.apiKeys
      .create({ name, scope, expiresInDays: expiration === 'never' ? null : Number(expiration) })
      .pipe(finalize(() => this.saving.set(false)))
      .subscribe({
        next: (response) => {
          this.createdKey.set(response.key);
          this.created.emit();
        },
        error: (error) => this.notifications.fromError(error),
      });
  }

  protected cancel(): void {
    if (!this.saving() && this.createdKey() === null) {
      this.closed.emit();
    }
  }

  protected async copy(): Promise<void> {
    const key = this.createdKey();

    if (!key) {
      return;
    }

    try {
      await navigator.clipboard.writeText(key);
      this.notifications.success('toast.copied');
    } catch {
      this.notifications.error('toast.copyFailed');
    }
  }

  protected acknowledge(): void {
    this.createdKey.set(null);
    this.closed.emit();
  }
}
