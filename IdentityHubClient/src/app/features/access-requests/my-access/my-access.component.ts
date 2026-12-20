import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { finalize, forkJoin } from 'rxjs';
import {
  ACCESS_REQUEST_MIN_HOURS,
  ACCESS_REQUEST_REASON_MAX,
  ACCESS_REQUEST_REASON_MIN,
  AccessRequest,
  AccessRequestStatus,
  RequestableRole,
} from '../../../core/models/access-request.models';
import { AccessRequestService } from '../../../core/services/access-request.service';
import { LanguageService } from '../../../core/services/language.service';
import { NotificationService } from '../../../core/services/notification.service';
import { PermissionService } from '../../../core/services/permission.service';
import { getErrorMessage } from '../../../core/utils/api-error';
import { formatHours, formatRemaining, remainingSeconds } from '../../../core/utils/duration';
import { trimmedLength } from '../../../core/validators/form.validators';
import { ConfirmDialogComponent } from '../../../shared/confirm-dialog/confirm-dialog.component';

const HOUR_SUGGESTIONS = [1, 4, 8, 24] as const;

const STATUS_CLASSES: Record<AccessRequestStatus, string> = {
  Pending: 'bg-amber-50 dark:bg-amber-950/40 text-amber-800 dark:text-amber-300',
  Approved: 'bg-emerald-50 dark:bg-emerald-950/40 text-emerald-700 dark:text-emerald-300',
  Denied: 'bg-red-50 dark:bg-red-950/40 text-red-700 dark:text-red-300',
  Cancelled: 'bg-slate-100 dark:bg-slate-800 text-slate-600 dark:text-slate-400',
  Expired: 'bg-slate-100 dark:bg-slate-800 text-slate-600 dark:text-slate-400',
  Revoked: 'bg-red-50 dark:bg-red-950/40 text-red-700 dark:text-red-300',
};

@Component({
  selector: 'app-my-access',
  imports: [ReactiveFormsModule, TranslatePipe, ConfirmDialogComponent],
  templateUrl: './my-access.component.html',
  styleUrl: './my-access.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MyAccessComponent {
  private readonly service = inject(AccessRequestService);
  private readonly permissions = inject(PermissionService);
  private readonly notifications = inject(NotificationService);
  private readonly translate = inject(TranslateService);
  private readonly language = inject(LanguageService);
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly reasonMax = ACCESS_REQUEST_REASON_MAX;
  protected readonly reasonMin = ACCESS_REQUEST_REASON_MIN;

  protected readonly roles = signal<RequestableRole[]>([]);
  protected readonly requests = signal<AccessRequest[]>([]);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly submitting = signal(false);
  protected readonly cancelTarget = signal<AccessRequest | null>(null);
  protected readonly cancelling = signal(false);

  protected readonly form = this.fb.group({
    roleId: ['', [Validators.required]],
    hours: [
      ACCESS_REQUEST_MIN_HOURS,
      [Validators.required, Validators.min(ACCESS_REQUEST_MIN_HOURS)],
    ],
    reason: [
      '',
      [Validators.required, trimmedLength(ACCESS_REQUEST_REASON_MIN, ACCESS_REQUEST_REASON_MAX)],
    ],
  });

  private readonly roleId = toSignal(this.form.controls.roleId.valueChanges, { initialValue: '' });
  private readonly reason = toSignal(this.form.controls.reason.valueChanges, { initialValue: '' });

  protected readonly selectedRole = computed(
    () => this.roles().find((role) => role.id === this.roleId()) ?? null,
  );

  protected readonly hourSuggestions = computed(() => {
    const max = this.selectedRole()?.maxGrantHours ?? 0;
    return HOUR_SUGGESTIONS.filter((hours) => hours <= max);
  });

  protected readonly reasonLength = computed(() => this.reason().length);

  private readonly dateFormat = computed(
    () =>
      new Intl.DateTimeFormat(this.language.current() === 'pt' ? 'pt-BR' : 'en-US', {
        dateStyle: 'short',
        timeStyle: 'short',
      }),
  );

  protected readonly items = computed(() => {
    this.language.current();
    const now = this.permissions.now();

    return this.requests().map((request) => {
      const seconds = request.isActive ? remainingSeconds(request.grantExpiresAt, now) : 0;

      return {
        request,
        statusClass: STATUS_CLASSES[request.status],
        duration: formatHours(request.grantedHours ?? request.requestedHours, this.translate),
        createdAt: this.formatDate(request.createdAt),
        decidedAt: request.decidedAt ? this.formatDate(request.decidedAt) : null,
        expiresAt: request.grantExpiresAt ? this.formatDate(request.grantExpiresAt) : null,
        endedAt: request.endedAt ? this.formatDate(request.endedAt) : null,
        remaining: seconds > 0 ? formatRemaining(seconds, this.translate) : null,
      };
    });
  });

  constructor() {
    effect(() => {
      const role = this.selectedRole();

      untracked(() => {
        const hours = this.form.controls.hours;
        const max = role?.maxGrantHours ?? ACCESS_REQUEST_MIN_HOURS;

        hours.setValidators([
          Validators.required,
          Validators.min(ACCESS_REQUEST_MIN_HOURS),
          Validators.max(max),
        ]);

        if (hours.value > max) {
          hours.setValue(max);
        }

        hours.updateValueAndValidity();
      });
    });

    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.error.set(null);

    forkJoin({ roles: this.service.requestableRoles(), requests: this.service.mine() })
      .pipe(
        finalize(() => this.loading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: ({ roles, requests }) => {
          this.roles.set(roles);
          this.requests.set(requests);

          if (!roles.some((role) => role.id === this.form.controls.roleId.value)) {
            this.form.controls.roleId.setValue('');
          }
        },
        error: (error) => this.error.set(getErrorMessage(error, this.translate)),
      });
  }

  protected hasError(control: 'roleId' | 'hours' | 'reason'): boolean {
    const field = this.form.controls[control];
    return field.touched && field.invalid;
  }

  protected pickHours(hours: number): void {
    this.form.controls.hours.setValue(hours);
    this.form.controls.hours.markAsTouched();
  }

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const value = this.form.getRawValue();

    this.submitting.set(true);

    this.service
      .create({ roleId: value.roleId, hours: Number(value.hours), reason: value.reason.trim() })
      .pipe(
        finalize(() => this.submitting.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: () => {
          this.notifications.success('toast.accessRequested');
          this.form.reset({ roleId: '', hours: ACCESS_REQUEST_MIN_HOURS, reason: '' });
          this.load();
        },
        error: (error) => this.notifications.fromError(error),
      });
  }

  protected openCancel(request: AccessRequest): void {
    this.cancelTarget.set(request);
  }

  protected closeCancel(): void {
    if (!this.cancelling()) {
      this.cancelTarget.set(null);
    }
  }

  protected confirmCancel(): void {
    const request = this.cancelTarget();

    if (!request) {
      return;
    }

    this.cancelling.set(true);

    this.service
      .cancel(request.id)
      .pipe(
        finalize(() => {
          this.cancelling.set(false);
          this.cancelTarget.set(null);
        }),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: () => {
          this.notifications.success('toast.accessRequestCancelled');
          this.load();
        },
        error: (error) => this.notifications.fromError(error),
      });
  }

  private formatDate(value: string): string {
    return this.dateFormat().format(new Date(value));
  }
}
