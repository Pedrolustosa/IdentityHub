import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslatePipe } from '@ngx-translate/core';
import { finalize } from 'rxjs';
import {
  ACCESS_REQUEST_NOTE_MAX,
  ACCESS_REQUEST_NOTE_MIN,
  AccessRequest,
} from '../../../core/models/access-request.models';
import { AccessRequestService } from '../../../core/services/access-request.service';
import { NotificationService } from '../../../core/services/notification.service';
import { trimmedLength } from '../../../core/validators/form.validators';
import { DialogFocusDirective } from '../../../shared/dialog-focus/dialog-focus.directive';

@Component({
  selector: 'app-deny-dialog',
  imports: [DialogFocusDirective, ReactiveFormsModule, TranslatePipe],
  templateUrl: './deny-dialog.component.html',
  styleUrl: './deny-dialog.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:keydown.escape)': 'cancel()' },
})
export class DenyDialogComponent {
  readonly request = input.required<AccessRequest>();
  readonly denied = output<AccessRequest>();
  readonly closed = output<void>();

  private readonly service = inject(AccessRequestService);
  private readonly notifications = inject(NotificationService);
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly noteMin = ACCESS_REQUEST_NOTE_MIN;
  protected readonly noteMax = ACCESS_REQUEST_NOTE_MAX;
  protected readonly saving = signal(false);

  protected readonly form = this.fb.group({
    note: [
      '',
      [Validators.required, trimmedLength(ACCESS_REQUEST_NOTE_MIN, ACCESS_REQUEST_NOTE_MAX)],
    ],
  });

  protected hasError(): boolean {
    const field = this.form.controls.note;
    return field.touched && field.invalid;
  }

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.saving.set(true);

    this.service
      .deny(this.request().id, this.form.getRawValue().note.trim())
      .pipe(
        finalize(() => this.saving.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (result) => this.denied.emit(result),
        error: (error) => this.notifications.fromError(error),
      });
  }

  protected cancel(): void {
    if (!this.saving()) {
      this.closed.emit();
    }
  }
}
