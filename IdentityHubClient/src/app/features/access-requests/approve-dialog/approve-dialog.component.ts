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
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslatePipe } from '@ngx-translate/core';
import { finalize } from 'rxjs';
import {
  ACCESS_REQUEST_MIN_HOURS,
  ACCESS_REQUEST_NOTE_MAX,
  AccessRequest,
} from '../../../core/models/access-request.models';
import { AccessRequestService } from '../../../core/services/access-request.service';
import { NotificationService } from '../../../core/services/notification.service';
import { hasErrorCode } from '../../../core/utils/api-error';
import { DialogFocusDirective } from '../../../shared/dialog-focus/dialog-focus.directive';

@Component({
  selector: 'app-approve-dialog',
  imports: [DialogFocusDirective, ReactiveFormsModule, TranslatePipe],
  templateUrl: './approve-dialog.component.html',
  styleUrl: './approve-dialog.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:keydown.escape)': 'cancel()' },
})
export class ApproveDialogComponent implements OnInit {
  readonly request = input.required<AccessRequest>();
  readonly approved = output<AccessRequest>();
  readonly closed = output<void>();

  private readonly service = inject(AccessRequestService);
  private readonly notifications = inject(NotificationService);
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly noteMax = ACCESS_REQUEST_NOTE_MAX;
  protected readonly saving = signal(false);

  protected readonly form = this.fb.group({
    hours: [
      ACCESS_REQUEST_MIN_HOURS,
      [Validators.required, Validators.min(ACCESS_REQUEST_MIN_HOURS)],
    ],
    note: ['', [Validators.maxLength(ACCESS_REQUEST_NOTE_MAX)]],
  });

  ngOnInit(): void {
    const requested = this.request().requestedHours;
    const hours = this.form.controls.hours;

    hours.setValidators([
      Validators.required,
      Validators.min(ACCESS_REQUEST_MIN_HOURS),
      Validators.max(requested),
    ]);
    hours.setValue(requested);
  }

  protected hasError(control: 'hours' | 'note'): boolean {
    const field = this.form.controls[control];
    return field.touched && field.invalid;
  }

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const value = this.form.getRawValue();

    this.saving.set(true);

    this.service
      .approve(this.request().id, Number(value.hours), value.note.trim() || null)
      .pipe(
        finalize(() => this.saving.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (result) => this.approved.emit(result),
        error: (error) =>
          hasErrorCode(error, 'privilege_escalation')
            ? this.notifications.error('accessRequests.approve.permanentOnly')
            : this.notifications.fromError(error),
      });
  }

  protected cancel(): void {
    if (!this.saving()) {
      this.closed.emit();
    }
  }
}
